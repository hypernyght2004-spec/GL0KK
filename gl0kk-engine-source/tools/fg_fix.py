#!/usr/bin/env python3
# fg_fix.py <checkout>: GL0KK's fix for the engine's FSR frame generation on Radeon RX 9000 (2026-12-06), applied
# after brand.py to a fresh checkout. There the FidelityFX loader's own pick is the driver's ML generator (4.0.x),
# which refuses the engine's context descriptions with ERROR_PARAMETER ("the context could not be made
# (FidelityFX 6)"); the fix then asks for AMD's own FSR 3 generator by name (the newest 3.x that AMD's DLL lists
# when asked without a device), as GL0KK's former renderer did (crates/victory-gpu/src/streamline/fsr.rs).
# Tested on an RX 9070 XT: "generator=3.1.6 result=0", frame generation 2x on. Each rule must match exactly once.
# 2026-12-07: the AMD pre-release v1.2.3-amd.1 (652b2482) makes the context in a closure of its own, with a version
# pin (GL0KK_FSR_FG_VERSION) and its headers' version 4.0.2: the same fallback there (variant B) through that closure;
# the older code (the NVIDIA build's v1.2.3, the AMD build's v1.2.1) keeps variant A. Exactly one must match.
import os, sys
ROOT = sys.argv[1]
def sub(path, old, new):
    full = os.path.join(ROOT, path)
    with open(full, encoding='utf-8', newline='') as f: s = f.read()
    nl = '\r\n' if '\r\n' in s else '\n'
    old, new = old.replace('\n', nl), new.replace('\n', nl)
    if s.count(old) != 1:
        sys.exit('fg_fix: %s: anchor found %d times, expected 1' % (path, s.count(old)))
    with open(full, 'w', encoding='utf-8', newline='') as f: f.write(s.replace(old, new))

def sub_any(path, variants):
    # the one of `variants` ((old, new), ...) whose anchor is in the file exactly once; none or more than one: stop
    full = os.path.join(ROOT, path)
    with open(full, encoding='utf-8', newline='') as f: s = f.read()
    nl = '\r\n' if '\r\n' in s else '\n'
    found = [(i, o.replace('\n', nl), n.replace('\n', nl)) for i, (o, n) in enumerate(variants) if s.count(o.replace('\n', nl)) == 1]
    if len(found) != 1:
        sys.exit('fg_fix: %s: %d of %d variants found once, expected exactly 1' % (path, len(found), len(variants)))
    i, old, new = found[0]
    with open(full, 'w', encoding='utf-8', newline='') as f: f.write(s.replace(old, new))
    print('fg_fix: %s: variant %s' % (path, 'AB'[i]))

VARIANT_A = ('''        let mut handle: ffx::Context = std::ptr::null_mut();
        // SAFETY: a chain of descriptions that live until the call returns;
        // no allocation callbacks.
        let result = unsafe { (api.create)(&mut handle, &mut desc.header, std::ptr::null()) };
        if result != OK || handle.is_null() {
            return Err(format!("the context could not be made (FidelityFX {result})"));
        }
''', '''        let mut handle: ffx::Context = std::ptr::null_mut();
        // SAFETY: a chain of descriptions that live until the call returns;
        // no allocation callbacks.
        let mut result = unsafe { (api.create)(&mut handle, &mut desc.header, std::ptr::null()) };
        // GL0KK (2026-12-06): on an RX 9000 the loader's own pick is the
        // driver's ML generator (4.0.x), which refuses these descriptions
        // with ERROR_PARAMETER; AMD's own FSR 3 generator (the newest 3.x of
        // AMD's DLL, listed without a device) is then asked for by name.
        if (result != OK || handle.is_null()) && library == ffx::Library::Amd {
            let builtin = ffx::versions_without_device(library, ffx::CREATE_FRAMEGENERATION)
                .into_iter()
                .find(|(_, name)| name.starts_with("3."));
            if let Some((id, name)) = builtin {
                let mut provider = ffx::OverrideVersion {
                    header: Header { kind: ffx::OVERRIDE_VERSION, next: &mut version.header },
                    version_id: id,
                };
                desc.header.next = &mut provider.header;
                handle = std::ptr::null_mut();
                // SAFETY: as above, the provider's choice first in the chain.
                result = unsafe { (api.create)(&mut handle, &mut desc.header, std::ptr::null()) };
                tracing::info!(
                    generator = %name,
                    result,
                    "FSR frame generation: the loader's pick refused the context; AMD's own FSR 3 generator asked for by name"
                );
            }
        }
        if result != OK || handle.is_null() {
            return Err(format!("the context could not be made (FidelityFX {result})"));
        }
''')

VARIANT_B = ('''        if pinned.is_some() && (result != OK || handle.is_null()) {
            // The pin refused: the runtime's own pick, as without the switch.
            tracing::warn!(result, "FSR frame generation: the pinned version was refused; made with the newest instead");
            (result, handle) = create(None)?;
        }
        if result != OK || handle.is_null() {
            return Err(format!("the context could not be made (FidelityFX {result})"));
        }
''', '''        if pinned.is_some() && (result != OK || handle.is_null()) {
            // The pin refused: the runtime's own pick, as without the switch.
            tracing::warn!(result, "FSR frame generation: the pinned version was refused; made with the newest instead");
            (result, handle) = create(None)?;
        }
        // GL0KK (2026-12-06; 2026-12-07 for this creation with a pin): on an
        // RX 9000 the runtime's own pick can be the driver's ML generator
        // (4.0.x), which refuses these descriptions with ERROR_PARAMETER when
        // AMD's DLLs are older than the headers; AMD's own FSR 3 generator
        // (the newest 3.x of AMD's DLL, listed without a device) is then
        // asked for by its id.
        if (result != OK || handle.is_null()) && matches!(library, ffx::Library::Amd) {
            let builtin = ffx::versions_without_device(library, ffx::CREATE_FRAMEGENERATION)
                .into_iter()
                .find(|(_, name)| name.starts_with("3."));
            if let Some((id, name)) = builtin {
                (result, handle) = create(Some(id))?;
                tracing::info!(
                    generator = %name,
                    result,
                    "FSR frame generation: the runtime's pick refused the context; AMD's own FSR 3 generator asked for by its id"
                );
            }
        }
        if result != OK || handle.is_null() {
            return Err(format!("the context could not be made (FidelityFX {result})"));
        }
''')

sub_any('crates/larp-gpu/src/fsrfg.rs', [VARIANT_A, VARIANT_B])

sub('crates/larp-gpu/src/ffx.rs', '''fn load(library: Library) -> Result<String, String> {
''', '''/// The versions the runtime offers for an effect asked without a device:
/// its own providers only (a driver's, such as an RX 9000's ML frame
/// generation, are listed with a device alone). GL0KK (2026-12-06).
pub fn versions_without_device(library: Library, create_desc_type: u64) -> Vec<(u64, String)> {
    let Some(api) = api(library) else { return Vec::new() };
    let mut count = 0u64;
    let mut q = GetVersions {
        header: Header::new(QUERY_GET_VERSIONS),
        create_desc_type,
        device: std::ptr::null_mut(),
        count: &mut count,
        ids: std::ptr::null_mut(),
        names: std::ptr::null_mut(),
    };
    // SAFETY: the runtime's query with no context; it writes the count.
    if unsafe { (api.query)(std::ptr::null_mut(), &mut q.header) } != OK || count == 0 {
        return Vec::new();
    }
    let mut ids = vec![0u64; count as usize];
    let mut names = vec![std::ptr::null::<u8>(); count as usize];
    q.ids = ids.as_mut_ptr();
    q.names = names.as_mut_ptr();
    // SAFETY: arrays of `count` entries, as the first call said.
    if unsafe { (api.query)(std::ptr::null_mut(), &mut q.header) } != OK {
        return Vec::new();
    }
    ids.iter()
        .zip(&names)
        .take(count as usize)
        .map(|(&id, &name)| {
            let text = if name.is_null() {
                String::from("?")
            } else {
                // SAFETY: a terminated string the runtime keeps.
                unsafe { std::ffi::CStr::from_ptr(name.cast()) }.to_string_lossy().into_owned()
            };
            (id, text)
        })
        .collect()
}

fn load(library: Library) -> Result<String, String> {
''')
# AMD's effect DLLs (upscaler, frame generation) loaded first by their full paths from the loader's folder: the
# loader looks for them by name (the executable's folder first), so without this it finds none ("upscaler versions
# none") unless they lie beside the executable. With it one shared fidelityfx folder serves both engine builds.
sub('crates/larp-gpu/src/ffx.rs', '''    let w = wide(&path);
    // SAFETY: a terminated path. The altered search finds the effect
    // libraries the loader loads from its own folder.
''', '''    // GL0KK (2026-12-06): AMD's effect DLLs beside the loader, loaded first by
    // their full paths: the loader looks for them by name (the executable's
    // folder first) and then finds them already loaded.
    if library == Library::Amd {
        if let Some(dir) = std::path::Path::new(&path).parent() {
            for name in ["amd_fidelityfx_upscaler_dx12.dll", "amd_fidelityfx_framegeneration_dx12.dll"] {
                let dll = dir.join(name);
                if dll.is_file() {
                    let wd = wide(&dll.display().to_string());
                    // SAFETY: a terminated path; a module that stays loaded.
                    unsafe { LoadLibraryExW(wd.as_ptr(), std::ptr::null_mut(), LOAD_WITH_ALTERED_SEARCH_PATH) };
                }
            }
        }
    }
    let w = wide(&path);
    // SAFETY: a terminated path. The altered search finds the effect
    // libraries the loader loads from its own folder.
''')

# The NVIDIA flavour's source (upstream main) lacks the provider override the AMD flavour has: add it there.
full = os.path.join(ROOT, 'crates/larp-gpu/src/ffx.rs')
with open(full, encoding='utf-8', newline='') as f: s = f.read()
nl = '\r\n' if '\r\n' in s else '\n'
extra = ''
if 'pub const OVERRIDE_VERSION' not in s:
    extra += '/// `ffxOverrideVersion` (`ffx_api.h`): a provider asked for by its id. GL0KK (2026-12-06).' + nl
    extra += 'pub const OVERRIDE_VERSION: u64 = 5;' + nl + nl
if 'pub struct OverrideVersion' not in s:
    extra += '/// `ffxOverrideVersion`: forces a specific FidelityFX provider version ID. GL0KK (2026-12-06).' + nl
    extra += '#[repr(C)]' + nl + 'pub struct OverrideVersion {' + nl + '    pub header: Header,' + nl
    extra += '    pub version_id: u64,' + nl + '}' + nl + nl
if extra:
    anchor = '/// The versions the runtime offers for an effect asked without a device:'
    if s.count(anchor) != 1:
        sys.exit('fg_fix: ffx.rs: no place for the override')
    s = s.replace(anchor, extra + anchor)
    with open(full, 'w', encoding='utf-8', newline='') as f: f.write(s)
    print('fg_fix: the provider override added to ffx.rs')
print('fg_fix: applied')
