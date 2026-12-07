//! AMD FSR on the host in place of the title's FidelityFX upscaling
//! (`VICTORY_FSR_PC=1`): FSR 4 where AMD's driver offers it for the card
//! (Radeon RX 9000; RX 7000 and RX 6000 with newer drivers), else the newest
//! FSR 3.1 (any card); `VICTORY_FSR_VERSION=3` keeps 3.1. From AMD's signed
//! DLLs of the FidelityFX SDK 2.x (MIT; never in this repository) in
//! `VICTORY_FIDELITYFX_DIR` or a `fidelityfx` folder beside our exe:
//! `amd_fidelityfx_loader_dx12.dll` and `amd_fidelityfx_upscaler_dx12.dll`.
//!
//! The title's upscale dispatch is taken where DLSS takes it
//! ([`super::upscale`]): on Series X the title's FidelityFX path is patched
//! in at `VICTORY_DLSS_MODE`'s scale (the app's `native_1440p`), the title's
//! own context is made at the sizes its shipping FSR4 accepts and never runs,
//! and ours, made at the sizes the title asked for, records the same
//! dispatch into the host list: the title's own jitter, motion-vector scale,
//! camera, exposure, reset and flags, and its resources' descriptions, on the
//! title textures' host copies (prepared as a compute shader's inputs would
//! be) in the states the description is told. The title made these values
//! for an FSR, so nothing is converted. FSR 3 frame generation then has an
//! upscaling to take its inputs from on Series X too.
//!
//! After VIctory AMD (`crates/victory-hle/src/modules/fidelityfx.rs`,
//! GPL-3.0), which serves the title's FidelityFX API with the PC DLL: the
//! provider choice (4 before the newest 3.1) and the creation chain (host
//! backend, version override) are taken from it.

use std::collections::HashMap;
use std::ffi::{CStr, c_char, c_void};
use std::path::Path;
use std::ptr::{null, null_mut};
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering::*};
use std::sync::{Mutex, OnceLock};

use windows::Win32::Graphics::Direct3D12::*;
use windows::core::Interface;

use super::{Library, OUTPUT, Upscale, plan};

const LOADER: &str = "amd_fidelityfx_loader_dx12.dll";
const UPSCALER: &str = "amd_fidelityfx_upscaler_dx12.dll";

// Return codes and description types (ffx_api.h, ffx_upscale.h, ffx_api_dx12.h).
const OK: u32 = 0;
const CREATE_BACKEND_DX12: u64 = 0x0000_0002;
const QUERY_GET_VERSIONS: u64 = 0x0000_0004;
const OVERRIDE_VERSION: u64 = 0x0000_0005;
const QUERY_GET_PROVIDER_VERSION: u64 = 0x0000_0006;
const CREATE_UPSCALE: u64 = 0x0001_0000;
const DISPATCH_UPSCALE: u64 = 0x0001_0001;

#[repr(C)]
#[derive(Clone, Copy, Debug)]
struct Header {
    kind: u64,
    next: *mut Header,
}

impl Header {
    fn new(kind: u64) -> Self {
        Header { kind, next: null_mut() }
    }
}

/// `ffxCreateContextDescUpscale`.
#[repr(C)]
#[derive(Clone, Copy, Debug)]
struct CreateUpscale {
    header: Header,
    flags: u32,
    max_render: [u32; 2],
    max_output: [u32; 2],
    message: usize,
}

/// `ffxCreateBackendDX12Desc`.
#[repr(C)]
struct Backend {
    header: Header,
    device: *mut c_void,
}

/// `ffxOverrideVersion`.
#[repr(C)]
struct OverrideVersion {
    header: Header,
    id: u64,
}

/// `ffxQueryDescGetVersions`.
#[repr(C)]
struct GetVersions {
    header: Header,
    create_kind: u64,
    device: *mut c_void,
    count: *mut u64,
    ids: *mut u64,
    names: *mut *const c_char,
}

/// `ffxQueryGetProviderVersion`.
#[repr(C)]
struct ProviderVersion {
    header: Header,
    id: u64,
    name: *const c_char,
}

/// `FfxApiResource`: the resource, its description (type, format, width,
/// height, depth, mips, flags, usage) and the state it is in.
#[repr(C)]
#[derive(Clone, Copy, Debug)]
struct Resource {
    resource: *mut c_void,
    description: [u32; 8],
    state: u32,
}

impl Resource {
    const NONE: Resource = Resource { resource: null_mut(), description: [0; 8], state: 0 };
}

/// `ffxDispatchDescUpscale` (laid out as `victory_hle`'s reading of the
/// title's).
#[repr(C)]
#[derive(Clone, Copy, Debug)]
struct DispatchUpscale {
    header: Header,
    list: *mut c_void,
    resources: [Resource; 7],
    jitter: [f32; 2],
    motion_scale: [f32; 2],
    render_size: [u32; 2],
    upscale_size: [u32; 2],
    enable_sharpening: u8,
    sharpness: f32,
    frame_time_delta: f32,
    pre_exposure: f32,
    reset: u8,
    camera_near: f32,
    camera_far: f32,
    camera_fov_angle_vertical: f32,
    view_space_to_meters_factor: f32,
    flags: u32,
}

const _: () = assert!(size_of::<CreateUpscale>() == 0x30);
const _: () = assert!(size_of::<Resource>() == 0x30);
const _: () = assert!(size_of::<DispatchUpscale>() == 0x1b0);

type Create = unsafe extern "C" fn(*mut *mut c_void, *mut Header, *const c_void) -> u32;
type Destroy = unsafe extern "C" fn(*mut *mut c_void, *const c_void) -> u32;
/// Query and dispatch.
type Call = unsafe extern "C" fn(*mut *mut c_void, *mut Header) -> u32;

struct Ffx {
    _loader: Library,
    _upscaler: Library,
    create: Create,
    destroy: Destroy,
    query: Call,
    dispatch: Call,
}

static FFX: OnceLock<Ffx> = OnceLock::new();
/// No provider for the card (asked at the device's making): we do not upscale.
static DEAD: AtomicBool = AtomicBool::new(false);
/// The provider asked for, and its name.
static PROVIDER: OnceLock<(u64, String)> = OnceLock::new();

/// One context of ours for one of the title's, with what its creation chain
/// points to (the API reads those until the context is destroyed).
struct Context {
    handle: *mut c_void,
    max_render: [u32; 2],
    max_output: [u32; 2],
    flags: u32,
    _chain: (Box<CreateUpscale>, Box<Backend>, Box<OverrideVersion>),
}

// SAFETY: FidelityFX contexts, used under the lock by one thread at a time.
unsafe impl Send for Context {}

static CONTEXTS: Mutex<Option<HashMap<usize, Context>>> = Mutex::new(None);

/// Dispatches recorded, and failed (since the start).
static RECORDED: AtomicU64 = AtomicU64::new(0);
static FAILED: AtomicU64 = AtomicU64::new(0);

/// `VICTORY_FSR_PC=1`.
pub(crate) fn asked_from_env() -> bool {
    std::env::var("VICTORY_FSR_PC").is_ok_and(|v| v.trim() == "1")
}

/// Loads AMD's DLLs from `dir` (signatures checked first); whether they are in.
pub(crate) fn init(dir: &Path) -> bool {
    match load(dir) {
        Ok(ffx) => {
            let _ = FFX.set(ffx);
            tracing::info!(folder = %dir.display(), "AMD FSR upscaling: AMD's FidelityFX DLLs loaded (signatures valid); the title's upscaling runs on them");
            true
        }
        Err(why) => {
            tracing::warn!(folder = %dir.display(), "AMD FSR upscaling (VICTORY_FSR_PC=1): {why}; it stays off");
            false
        }
    }
}

fn load(dir: &Path) -> Result<Ffx, String> {
    use windows_sys::Win32::System::LibraryLoader::{
        GetProcAddress, LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR, LOAD_LIBRARY_SEARCH_SYSTEM32, LoadLibraryExW,
    };
    let open = |name: &str| -> Result<Library, String> {
        let path = dir.join(name);
        if !path.is_file() {
            return Err(format!("{} is missing", path.display()));
        }
        super::verify_signature(&path)?;
        let file = super::wide(&path);
        // Its own folder and System32 only, never the current folder.
        // SAFETY: a NUL-terminated full path.
        let module = unsafe {
            LoadLibraryExW(file.as_ptr(), null_mut(), LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32)
        };
        if module.is_null() {
            return Err(format!("{name} did not load ({})", std::io::Error::last_os_error()));
        }
        Ok(Library(module))
    };
    // The effect first, by its full path: the loader then finds it in.
    let upscaler = open(UPSCALER)?;
    let loader = open(LOADER)?;
    let module = loader.0;
    let find = |name: &CStr| {
        // SAFETY: a loaded module and a NUL-terminated name.
        unsafe { GetProcAddress(module, name.as_ptr().cast()) }
            .map(|f| f as *const c_void)
            .ok_or_else(|| format!("{LOADER} has no {}", name.to_string_lossy()))
    };
    macro_rules! get {
        ($name:literal, $t:ty) => {
            // SAFETY: the export of that name has the header's signature.
            unsafe { std::mem::transmute::<*const c_void, $t>(find($name)?) }
        };
    }
    Ok(Ffx {
        create: get!(c"ffxCreateContext", Create),
        destroy: get!(c"ffxDestroyContext", Destroy),
        query: get!(c"ffxQuery", Call),
        dispatch: get!(c"ffxDispatch", Call),
        _loader: loader,
        _upscaler: upscaler,
    })
}

/// Whether the title's upscalings are ours to do: the DLLs are in and the
/// card has a provider (or the device is not made yet).
pub(crate) fn ready() -> bool {
    FFX.get().is_some() && !DEAD.load(Acquire)
}

/// The host device is made: the provider is chosen for it (said in the log).
pub(crate) fn device_made(device: &ID3D12Device) {
    let Some(ffx) = FFX.get() else { return };
    match select_version(ffx, device) {
        Ok((id, name)) => {
            tracing::info!(provider = %name, id = format_args!("{id:#x}"), "AMD FSR upscaling: provider chosen for this card");
            let _ = PROVIDER.set((id, name));
        }
        Err(why) => {
            DEAD.store(true, Release);
            tracing::error!("AMD FSR upscaling: {why}; the title's upscaling will not run (set VICTORY_FSR_PC=0)");
        }
    }
}

/// The versions the SDK offers for `device`, and the one to ask for.
fn select_version(ffx: &Ffx, device: &ID3D12Device) -> Result<(u64, String), String> {
    let mut count = 0u64;
    let mut query = GetVersions {
        header: Header::new(QUERY_GET_VERSIONS),
        create_kind: CREATE_UPSCALE,
        device: device.as_raw(),
        count: &mut count,
        ids: null_mut(),
        names: null_mut(),
    };
    // SAFETY: a version query naming the host device.
    let code = unsafe { (ffx.query)(null_mut(), &mut query.header) };
    if code != OK || count == 0 {
        return Err(format!("the SDK offers no upscaler for this card (code {code})"));
    }
    let mut names = vec![null::<c_char>(); count as usize];
    let mut ids = vec![0u64; names.len()];
    query.names = names.as_mut_ptr();
    query.ids = ids.as_mut_ptr();
    // SAFETY: as above, with room for `count` of each.
    let code = unsafe { (ffx.query)(null_mut(), &mut query.header) };
    if code != OK {
        return Err(format!("the upscalers' names could not be asked (code {code})"));
    }
    let offered: Vec<(u64, String)> = ids
        .into_iter()
        .zip(names)
        .take(count as usize)
        .filter(|(_, name)| !name.is_null())
        // SAFETY: NUL-terminated names the SDK keeps.
        .map(|(id, name)| (id, unsafe { CStr::from_ptr(name) }.to_string_lossy().into_owned()))
        .collect();
    let only_3 = std::env::var("VICTORY_FSR_VERSION").is_ok_and(|v| v.trim() == "3");
    tracing::info!(offered = ?offered.iter().map(|(_, n)| n.as_str()).collect::<Vec<_>>(), only_3, "AMD FSR upscaling: upscalers the SDK offers for this card");
    choose(offered, only_3)
}

/// A version name's numbers (`4.0.2` → [4, 0, 2]; a suffix after the last
/// number is passed over); `None` without a number first.
pub(super) fn numbers(name: &str) -> Option<Vec<u32>> {
    let mut out = Vec::new();
    for part in name.split('.') {
        let digits: String = part.chars().take_while(|c| c.is_ascii_digit()).collect();
        if digits.is_empty() {
            break;
        }
        out.push(digits.parse().ok()?);
        if digits.len() != part.len() {
            break;
        }
    }
    (!out.is_empty()).then_some(out)
}

/// The provider to ask for: the newest FSR 4 unless `only_3`, else the
/// newest 3.1 (it runs on any D3D12 card). With neither, what was offered.
fn choose(offered: Vec<(u64, String)>, only_3: bool) -> Result<(u64, String), String> {
    let newest = |major: u32, minor: Option<u32>| {
        offered
            .iter()
            .filter_map(|(id, name)| numbers(name).map(|n| (n, *id, name)))
            .filter(|(n, _, _)| n[0] == major && minor.is_none_or(|m| n.get(1) == Some(&m)))
            .max_by(|a, b| a.0.cmp(&b.0))
            .map(|(_, id, name)| (id, name.clone()))
    };
    (!only_3).then(|| newest(4, None)).flatten().or_else(|| newest(3, Some(1))).ok_or_else(|| {
        let names: Vec<&str> = offered.iter().map(|(_, n)| n.as_str()).collect();
        format!(
            "the SDK offers this card neither FSR 4 nor FSR 3.1 (offered: {})",
            if names.is_empty() { "nothing".into() } else { names.join(", ") }
        )
    })
}

/// A host resource state as the FidelityFX state that names it.
fn ffx_state(host: u32) -> u32 {
    match host {
        0x8 => 0x2,    // unordered access
        0x40 => 0x4,   // compute read
        0x80 => 0x8,   // pixel read
        0xc0 => 0xc,   // both
        0x800 => 0x10, // copy source
        0x400 => 0x20, // copy destination
        0x4 => 0x100,  // render target
        0x10 => 0x200, // depth write
        _ => 0x1,      // common
    }
}

/// Our context for the title's `title`, made (again) when there is none yet
/// or the upscaling `up` does not fit the one there is.
fn context<'a>(contexts: &'a mut HashMap<usize, Context>, ffx: &Ffx, up: &Upscale) -> Result<&'a mut Context, String> {
    let fits = |c: &Context| {
        c.flags == up.camera.flags
            && up.camera.render.iter().zip(c.max_render).all(|(&v, m)| v <= m)
            && up.camera.output.iter().zip(c.max_output).all(|(&v, m)| v <= m)
    };
    if contexts.get(&up.context).is_some_and(fits) {
        return Ok(contexts.get_mut(&up.context).unwrap());
    }
    if let Some(mut old) = contexts.remove(&up.context) {
        crate::external::finish_submitted();
        // SAFETY: our context; nothing that uses it is in flight.
        unsafe { (ffx.destroy)(&mut old.handle, null()) };
    }
    let (id, name) = PROVIDER.get().ok_or("no provider was chosen (the device is not made yet?)")?;
    let device = crate::host::host().map(|h| h.device.clone()).ok_or("there is no host device")?;
    let grow = |a: [u32; 2], b: [u32; 2]| [a[0].max(b[0]), a[1].max(b[1])];
    let max_render = grow(up.ffx.max_render, up.camera.render);
    let max_output = grow(up.ffx.max_output, up.camera.output);
    let mut desc = Box::new(CreateUpscale {
        header: Header::new(CREATE_UPSCALE),
        flags: up.camera.flags,
        max_render,
        max_output,
        message: 0,
    });
    let mut backend = Box::new(Backend { header: Header::new(CREATE_BACKEND_DX12), device: device.as_raw() });
    let mut version = Box::new(OverrideVersion { header: Header::new(OVERRIDE_VERSION), id: *id });
    backend.header.next = &raw mut version.header;
    desc.header.next = &raw mut backend.header;
    let mut handle = null_mut();
    // SAFETY: a creation chain that lives as long as the context (kept below).
    let code = unsafe { (ffx.create)(&mut handle, &mut desc.header, null()) };
    if code != OK || handle.is_null() {
        return Err(format!("{name} did not make a context (code {code}) for {max_render:?} to {max_output:?}"));
    }
    let mut made = ProviderVersion { header: Header::new(QUERY_GET_PROVIDER_VERSION), id: 0, name: null() };
    // SAFETY: a provider query on the context just made.
    let asked = unsafe { (ffx.query)(&mut handle, &mut made.header) };
    let made_name = (asked == OK && !made.name.is_null())
        // SAFETY: a NUL-terminated name the SDK keeps.
        .then(|| unsafe { CStr::from_ptr(made.name) }.to_string_lossy().into_owned())
        .unwrap_or_else(|| "?".into());
    tracing::info!(
        provider = %made_name,
        asked_for = %name,
        context = format_args!("{:#x}", up.context),
        ?max_render,
        ?max_output,
        flags = format_args!("{:#x}", up.camera.flags),
        "AMD FSR upscaling: context made for the title's"
    );
    contexts.insert(
        up.context,
        Context { handle, max_render, max_output, flags: up.camera.flags, _chain: (desc, backend, version) },
    );
    Ok(contexts.get_mut(&up.context).unwrap())
}

/// AMD's FSR in place of the title's upscaling, recorded into `host` (where
/// the title's list is now). Whether it recorded it.
pub(crate) fn evaluate(host: &crate::host::HostList, up: &Upscale, id: u64) -> bool {
    let fail = |why: &str| {
        let n = FAILED.fetch_add(1, Relaxed) + 1;
        if n <= 5 || n.is_multiple_of(500) {
            tracing::warn!(id, failed = n, "AMD FSR upscaling: not recorded: {why} (the output keeps what it had)");
        }
        false
    };
    let Some(ffx) = FFX.get() else { return fail("the DLLs are not in") };
    // The inputs as a compute shader's would be (aliased views, uploads of
    // title-written textures, depth twins), then in the states FSR is told.
    let mut textures = Vec::with_capacity(7);
    let mut resources = [Resource::NONE; 7];
    for (i, &(resource, state)) in up.resources.iter().enumerate() {
        if resource.is_null() {
            continue;
        }
        if i != OUTPUT && crate::external::prepare_input(host, resource).is_none() {
            return fail("an input could not be prepared");
        }
        let wanted = if i == OUTPUT { plan::output_state(state) } else { plan::input_state(state) };
        let Some((texture, legal)) = crate::external::host_texture(host, resource, wanted) else {
            return fail("a texture has no host copy");
        };
        if legal != wanted {
            return fail("a texture cannot be in the state FSR needs");
        }
        resources[i] = Resource { resource: texture.as_raw(), description: up.ffx.descriptions[i], state: ffx_state(wanted) };
        textures.push(texture);
    }
    let camera = up.camera;
    let mut dispatch = DispatchUpscale {
        header: Header::new(DISPATCH_UPSCALE),
        list: host.list.as_raw(),
        resources,
        jitter: camera.jitter,
        motion_scale: camera.motion_scale,
        render_size: camera.render,
        upscale_size: camera.output,
        enable_sharpening: u8::from(up.ffx.sharpening),
        sharpness: up.ffx.sharpness,
        frame_time_delta: up.frame_ms,
        pre_exposure: up.pre_exposure,
        reset: u8::from(camera.reset),
        camera_near: camera.near,
        camera_far: camera.far,
        camera_fov_angle_vertical: camera.fov_y,
        view_space_to_meters_factor: up.ffx.meters,
        flags: up.ffx.dispatch_flags,
    };
    let mut contexts = CONTEXTS.lock().unwrap_or_else(|e| e.into_inner());
    let contexts = contexts.get_or_insert_with(HashMap::new);
    let ours = match context(contexts, ffx, up) {
        Ok(ours) => ours,
        Err(why) => return fail(&why),
    };
    // SAFETY: an open command list, our context under the lock, and
    // textures that live through the call (the list holds them after it).
    let code = unsafe { (ffx.dispatch)(&mut ours.handle, &mut dispatch.header) };
    drop(textures);
    if code != OK {
        return fail(&format!("ffxDispatch answered {code}"));
    }
    crate::external::output_written(up.resources[OUTPUT].0);
    let n = RECORDED.fetch_add(1, Relaxed) + 1;
    if n == 1 || n.is_multiple_of(9000) {
        tracing::info!(
            recorded = n,
            failed = FAILED.load(Relaxed),
            render = ?camera.render,
            output = ?camera.output,
            jitter = ?camera.jitter,
            motion_vector_scale = ?camera.motion_scale,
            flags = format_args!("{:#x}", camera.flags),
            dispatch_flags = format_args!("{:#x}", up.ffx.dispatch_flags),
            exposure = !up.resources[super::EXPOSURE].0.is_null(),
            reactive = !up.resources[super::REACTIVE].0.is_null(),
            formats = ?up.ffx.descriptions.iter().map(|d| d[1]).collect::<Vec<_>>(),
            provider = PROVIDER.get().map_or("?", |p| p.1.as_str()),
            "AMD FSR upscaling recorded in place of the title's FidelityFX"
        );
    }
    true
}

/// The title's upscaler `context` is destroyed: ours for it goes, once the
/// work submitted so far has run.
pub(crate) fn destroyed(context: usize) {
    let Some(ffx) = FFX.get() else { return };
    let mut contexts = CONTEXTS.lock().unwrap_or_else(|e| e.into_inner());
    let Some(mut ours) = contexts.as_mut().and_then(|c| c.remove(&context)) else { return };
    crate::external::finish_submitted();
    // SAFETY: our context; nothing that uses it is in flight.
    let code = unsafe { (ffx.destroy)(&mut ours.handle, null()) };
    tracing::info!(code, context = format_args!("{context:#x}"), "AMD FSR upscaling: the title's upscaler was destroyed, ours with it");
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::mem::offset_of;

    #[test]
    fn descriptions_lay_out_as_the_sdk() {
        assert_eq!(offset_of!(CreateUpscale, flags), 0x10);
        assert_eq!(offset_of!(CreateUpscale, max_output), 0x1c);
        assert_eq!(offset_of!(CreateUpscale, message), 0x28);
        assert_eq!(offset_of!(Backend, device), 0x10);
        assert_eq!(offset_of!(OverrideVersion, id), 0x10);
        assert_eq!(offset_of!(GetVersions, create_kind), 0x10);
        assert_eq!(offset_of!(GetVersions, names), 0x30);
        assert_eq!(offset_of!(ProviderVersion, name), 0x18);
        assert_eq!(offset_of!(Resource, state), 0x28);
        assert_eq!(offset_of!(DispatchUpscale, list), 0x10);
        assert_eq!(offset_of!(DispatchUpscale, resources), 0x18);
        assert_eq!(offset_of!(DispatchUpscale, jitter), 0x168);
        assert_eq!(offset_of!(DispatchUpscale, render_size), 0x178);
        assert_eq!(offset_of!(DispatchUpscale, upscale_size), 0x180);
        assert_eq!(offset_of!(DispatchUpscale, enable_sharpening), 0x188);
        assert_eq!(offset_of!(DispatchUpscale, sharpness), 0x18c);
        assert_eq!(offset_of!(DispatchUpscale, frame_time_delta), 0x190);
        assert_eq!(offset_of!(DispatchUpscale, reset), 0x198);
        assert_eq!(offset_of!(DispatchUpscale, camera_near), 0x19c);
        assert_eq!(offset_of!(DispatchUpscale, view_space_to_meters_factor), 0x1a8);
        assert_eq!(offset_of!(DispatchUpscale, flags), 0x1ac);
    }

    fn offered(names: &[&str]) -> Vec<(u64, String)> {
        names.iter().zip(1..).map(|(name, id)| (id, name.to_string())).collect()
    }

    /// The newest FSR 4 where the SDK offers one, else the newest 3.1; with
    /// neither, what was offered is said.
    #[test]
    fn the_provider_is_the_newest_4_or_else_the_newest_3_1() {
        assert_eq!(choose(offered(&["3.1.5", "4.0.2", "2.3.4"]), false), Ok((2, "4.0.2".into())));
        assert_eq!(choose(offered(&["4.0.2", "4.1.2 (ML)", "3.1.5"]), false), Ok((2, "4.1.2 (ML)".into())));
        assert_eq!(choose(offered(&["4.0.2", "3.1.5", "3.1.4"]), true), Ok((2, "3.1.5".into())));
        assert_eq!(choose(offered(&["2.3.4", "3.1.4", "3.1.10"]), false), Ok((3, "3.1.10".into())));
        assert_eq!(choose(offered(&["3.10.0", "3.1.5"]), false), Ok((2, "3.1.5".into())));
        let none = choose(offered(&["2.3.4"]), false).unwrap_err();
        assert!(none.contains("2.3.4"), "{none}");
        assert!(choose(Vec::new(), false).unwrap_err().contains("nothing"));
        assert_eq!(numbers("4.1.2 (ML)"), Some(vec![4, 1, 2]));
        assert_eq!(numbers("3.1.5-beta"), Some(vec![3, 1, 5]));
        assert_eq!(numbers("FSR"), None);
    }

    /// The state FSR is told is the one the texture was moved to.
    #[test]
    fn states_name_what_the_textures_are_in() {
        for ffx in [0x2u32, 0x4, 0x8, 0xc, 0x100, 0x200] {
            assert_eq!(ffx_state(plan::host_state(ffx).unwrap()), ffx);
        }
        assert_eq!(ffx_state(plan::output_state(0x2)), 0x2);
        assert_eq!(ffx_state(plan::input_state(0xc)), 0xc);
        // Copy and common states are not an input's: shader read instead.
        assert_eq!(ffx_state(plan::input_state(0x10)), 0xc);
    }
}
