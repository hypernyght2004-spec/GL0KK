//! Overrides of shared Windows APIs whose console meaning differs.
//!
//! Only the differences live here; everything else passes through to the
//! host (see `HostPolicy`).
#![allow(non_snake_case)]
// Title code calls these through its import table, passing pointers the real
// API would trust.
#![allow(clippy::not_unsafe_ptr_arg_deref)]

use std::ffi::{CStr, c_char, c_void};

use crate::{HleModule, HostPolicy, hle_export, registry, runtime};

/// `GetModuleHandleW(NULL)` must return the title's image, not our exe;
/// title images and our console modules are found by name.
pub extern "system" fn GetModuleHandleW(name: *const u16) -> *mut c_void {
    if name.is_null() {
        return runtime::main_image().unwrap_or(0) as *mut c_void;
    }
    find_module(&wide(name), false).unwrap_or_else(|| host::get_module_handle_w(name))
}

/// See [`GetModuleHandleW`].
pub extern "system" fn GetModuleHandleA(name: *const u8) -> *mut c_void {
    if name.is_null() {
        return runtime::main_image().unwrap_or(0) as *mut c_void;
    }
    find_module(&narrow(name), false).unwrap_or_else(|| host::get_module_handle_a(name))
}

/// A NUL-terminated string from the title.
fn narrow(text: *const u8) -> String {
    // SAFETY: the title passes a NUL-terminated string.
    unsafe { CStr::from_ptr(text.cast()) }
        .to_string_lossy()
        .into_owned()
}

/// See [`narrow`].
fn wide(text: *const u16) -> String {
    // SAFETY: the title passes a NUL-terminated string.
    unsafe {
        let len = (0..).take_while(|&i| *text.add(i) != 0).count();
        String::from_utf16_lossy(std::slice::from_raw_parts(text, len))
    }
}

/// A title image's path is its original file, not our cache copy;
/// `NULL` means the title's exe.
pub extern "system" fn GetModuleFileNameW(module: *mut c_void, out: *mut u16, size: u32) -> u32 {
    let Some(path) = title_path(module) else {
        return host::get_module_file_name_w(module, out, size);
    };
    let wide: Vec<u16> = path.encode_utf16().collect();
    copy_truncated(&wide, title_buffer(out, size))
}

/// See [`GetModuleFileNameW`].
pub extern "system" fn GetModuleFileNameA(module: *mut c_void, out: *mut u8, size: u32) -> u32 {
    let Some(path) = title_path(module) else {
        return host::get_module_file_name_a(module, out, size);
    };
    copy_truncated(path.as_bytes(), title_buffer(out, size))
}

/// The title's buffer of `size` elements; none for a null pointer (a slice
/// may not start at null, even an empty one, so `(NULL, 0)` would be
/// undefined behaviour).
fn title_buffer<'a, T>(out: *mut T, size: u32) -> &'a mut [T] {
    if out.is_null() {
        return &mut [];
    }
    // SAFETY: the title passes a buffer of `size` elements.
    unsafe { std::slice::from_raw_parts_mut(out, size as usize) }
}

fn title_path(module: *mut c_void) -> Option<String> {
    let base = if module.is_null() {
        runtime::main_image()?
    } else {
        module as usize
    };
    Some(runtime::image_path(base)?.to_string_lossy().into_owned())
}

/// `GetModuleFileName`'s contract: copy with a NUL; if it does not fit,
/// truncate to the buffer, report `ERROR_INSUFFICIENT_BUFFER` and return
/// the buffer size.
fn copy_truncated<T: Copy + Default>(text: &[T], out: &mut [T]) -> u32 {
    let Some(room) = out.len().checked_sub(1) else {
        host::set_last_error(ERROR_INSUFFICIENT_BUFFER);
        return 0;
    };
    let n = text.len().min(room);
    out[..n].copy_from_slice(&text[..n]);
    out[n] = T::default();
    if n < text.len() {
        host::set_last_error(ERROR_INSUFFICIENT_BUFFER);
        return out.len() as u32;
    }
    n as u32
}

const ERROR_INSUFFICIENT_BUFFER: u32 = 122;

/// Console-only DLLs we implement load as a pseudo handle (titles load
/// `xgameruntime.dll` this way), the title's DLLs as the images we map
/// (on first use if nothing imports them); anything else loads on the host.
pub extern "system" fn LoadLibraryExA(
    name: *const u8,
    file: *mut c_void,
    flags: u32,
) -> *mut c_void {
    if !name.is_null()
        && let Some(handle) = find_module(&narrow(name), runs_code(flags))
    {
        return handle;
    }
    host::load_library_ex_a(name, file, flags)
}

/// See [`LoadLibraryExA`].
pub extern "system" fn LoadLibraryExW(
    name: *const u16,
    file: *mut c_void,
    flags: u32,
) -> *mut c_void {
    if !name.is_null()
        && let Some(handle) = find_module(&wide(name), runs_code(flags))
    {
        return handle;
    }
    host::load_library_ex_w(name, file, flags)
}

/// False for loads as data or resources (`DONT_RESOLVE_DLL_REFERENCES`,
/// `LOAD_LIBRARY_AS_DATAFILE(_EXCLUSIVE)`, `AS_IMAGE_RESOURCE`): those run
/// no code, so a title DLL we have not mapped can go to the host.
fn runs_code(flags: u32) -> bool {
    flags & (0x1 | 0x2 | 0x20 | 0x40) == 0
}

pub extern "system" fn LoadLibraryA(name: *const u8) -> *mut c_void {
    LoadLibraryExA(name, std::ptr::null_mut(), 0)
}

pub extern "system" fn LoadLibraryW(name: *const u16) -> *mut c_void {
    LoadLibraryExW(name, std::ptr::null_mut(), 0)
}

/// Looks up our implementations behind a pseudo handle; real modules go to
/// the host.
pub extern "system" fn GetProcAddress(module: *mut c_void, name: *const u8) -> *mut c_void {
    // `NULL` is the process's exe, which for the title is its own image.
    let module = if module.is_null() {
        runtime::main_image().unwrap_or(0) as *mut c_void
    } else {
        module
    };
    let Some(m) = registry().iter().find(|m| handle(m) == module) else {
        return host_override(module, name).unwrap_or_else(|| host::get_proc_address(module, name));
    };
    // Values below 0x10000 are ordinals; we export by name only.
    if (name as usize) < 0x1_0000 {
        tracing::warn!(
            module = m.name,
            ordinal = name as usize,
            "GetProcAddress by ordinal"
        );
        return std::ptr::null_mut();
    }
    // SAFETY: not an ordinal, so the title passes a NUL-terminated name.
    let name = unsafe { CStr::from_ptr(name.cast()) }.to_string_lossy();
    match m.exports.iter().find(|e| e.name == name) {
        Some(e) => e.address as *mut c_void,
        None => {
            tracing::warn!(module = m.name, %name, "GetProcAddress: not implemented");
            std::ptr::null_mut()
        }
    }
}

/// What a host module's `name` (or ordinal) is bound to at import binding
/// when we override it: a title that looks a function up by name must not
/// get past our overrides (the network guard, path rewriting).
fn host_override(module: *mut c_void, name: *const u8) -> Option<*mut c_void> {
    if module.is_null() || runtime::image_path(module as usize).is_some() {
        return None;
    }
    let symbol = if (name as usize) < 0x1_0000 {
        format!("#{}", name as usize)
    } else {
        narrow(name)
    };
    let mut path = [0u16; 260];
    let len = host::get_module_file_name_w(module, path.as_mut_ptr(), path.len() as u32) as usize;
    let path = String::from_utf16_lossy(&path[..len.min(path.len())]);
    let file = path.rsplit('\\').next()?;
    crate::registry::lookup(file, &symbol).map(|address| address as *mut c_void)
}

/// Our pseudo modules and the title's images stay loaded: `LoadLibrary`
/// took no reference on them, so the host's count must not drop.
pub extern "system" fn FreeLibrary(module: *mut c_void) -> i32 {
    if registry().iter().any(|m| handle(m) == module)
        || runtime::image_path(module as usize).is_some()
    {
        return 1;
    }
    host::free_library(module)
}

/// Title images hear of thread starts and ends from us, not from the
/// Windows loader (`victory_loader::disable_thread_calls`).
pub extern "system" fn DisableThreadLibraryCalls(module: *mut c_void) -> i32 {
    host::disable_thread_library_calls(module)
}

/// Title debug output goes to our log (no debugger needs to be attached).
pub extern "system" fn OutputDebugStringA(text: *const u8) {
    if !text.is_null() {
        let text = narrow(text);
        host::note_title_output(text.trim());
        tracing::info!(target: "title", "{}", text.trim_end());
    }
}

/// See [`OutputDebugStringA`].
pub extern "system" fn OutputDebugStringW(text: *const u16) {
    if !text.is_null() {
        let text = wide(text);
        host::note_title_output(text.trim());
        tracing::info!(target: "title", "{}", text.trim_end());
    }
}

/// The CRT's `exit`, through which the title's entry point returns: logs
/// the code and the caller, then exits on the host.
pub extern "C" fn exit(code: i32) -> ! {
    tracing::warn!(code, from = %host::callers(), "title exits");
    host::exit(code)
}

/// The CRT's `abort` (also reached from `terminate`): logged like [`exit`].
pub extern "C" fn abort() -> ! {
    tracing::error!(from = %host::callers(), "title aborts");
    host::abort()
}

/// The CRT's `terminate` and the STL's invalid-argument exit: logged, then
/// the host's `abort`.
pub extern "C" fn terminate() -> ! {
    tracing::error!(from = %host::callers(), "title calls terminate");
    host::abort()
}

/// See [`terminate`].
pub extern "C" fn _invalid_parameter_noinfo_noreturn() -> ! {
    tracing::error!(from = %host::callers(), "title passed an invalid parameter");
    host::abort()
}

/// The title's unhandled-exception filter. Ours stands in front of it and
/// reports the crash first; the title still gets its own back.
static TITLE_FILTER: std::sync::atomic::AtomicUsize = std::sync::atomic::AtomicUsize::new(0);

pub extern "system" fn SetUnhandledExceptionFilter(filter: usize) -> usize {
    host::set_unhandled_exception_filter(report_unhandled);
    TITLE_FILTER.swap(filter, std::sync::atomic::Ordering::AcqRel)
}

extern "system" fn report_unhandled(info: *const c_void) -> i32 {
    host::report_unhandled(info);
    match TITLE_FILTER.load(std::sync::atomic::Ordering::Acquire) {
        0 => 0, // EXCEPTION_CONTINUE_SEARCH
        filter => {
            type Filter = extern "system" fn(*const c_void) -> i32;
            // SAFETY: the title registered this filter.
            let filter: Filter = unsafe { std::mem::transmute(filter) };
            filter(info)
        }
    }
}

/// See [`exit`]; only the current process is logged.
pub extern "system" fn TerminateProcess(process: *mut c_void, code: u32) -> i32 {
    if process as isize == -1 {
        tracing::warn!(code, from = %host::callers(), "title terminates the process");
    }
    host::terminate_process(process, code)
}

/// The pseudo handle of one of our modules: its address, never a real image.
fn handle(m: &HleModule) -> *mut c_void {
    m as *const HleModule as *mut c_void
}

/// The title's images and our console modules by name; `None` leaves the
/// name to the host, which only DLLs `HostPolicy` passes through get (as at
/// import binding); others fail. With `load`, a title DLL not mapped yet is
/// mapped now.
fn find_module(path: &str, load: bool) -> Option<*mut c_void> {
    let file = path.rsplit(['\\', '/']).next().unwrap_or(path);
    // As the Windows loader does, a name without extension means a DLL.
    let file = if file.contains('.') {
        file.to_owned()
    } else {
        format!("{file}.dll")
    };
    // Loads go through the title DLL loader first: it waits for a DLL that
    // another thread is still initialising, as the Windows loader lock does.
    if load {
        match runtime::load_title_dll(&file) {
            Ok(Some(base)) => return Some(base as *mut c_void),
            Ok(None) => {}
            // Not the host: it would load the unpatched DLL from the title's folder.
            Err(error) => {
                tracing::error!(dll = file, %error, "mapping a title DLL failed");
                host::set_last_error(ERROR_MOD_NOT_FOUND);
                return Some(std::ptr::null_mut());
            }
        }
    }
    if let Some(base) = runtime::image_named(&file) {
        return Some(base as *mut c_void);
    }
    // DLLs the host has too are real host modules, whatever `--strict` says.
    let host_dll = HostPolicy::default().allows(&file);
    if !host_dll && let Some(m) = registry().iter().find(|m| m.serves(&file)) {
        if load {
            tracing::info!(dll = file, "loaded as a pseudo module");
        }
        return Some(handle(m));
    }
    if host_dll {
        return None;
    }
    // Any other host DLL (wininet, urlmon, ...) is beyond what we guard, and
    // the console does not have it.
    refuse(&file);
    host::set_last_error(ERROR_MOD_NOT_FOUND);
    Some(std::ptr::null_mut())
}

/// Logs a DLL name the title is refused, once.
fn refuse(file: &str) {
    static REFUSED: std::sync::Mutex<Vec<String>> = std::sync::Mutex::new(Vec::new());
    let file = file.to_ascii_lowercase();
    let mut refused = REFUSED.lock().unwrap_or_else(|e| e.into_inner());
    if !refused.contains(&file) {
        tracing::warn!(dll = file, "a host DLL outside the host policy: refused");
        refused.push(file);
    }
}

const ERROR_MOD_NOT_FOUND: u32 = 126;

/// The title's argument list: the program, then what was given after `--`.
/// The host's own would be ours (`victory run <exe> ...`), and the title
/// looks at fixed places in it (`-skipToIIS` only as the first argument).
struct TitleArgv {
    count: std::cell::UnsafeCell<i32>,
    list: std::cell::UnsafeCell<*mut *mut c_char>,
}

// SAFETY: never written here after it was made; the title's C runtime start
// reads it once, on one thread.
unsafe impl Send for TitleArgv {}
// SAFETY: as above.
unsafe impl Sync for TitleArgv {}

/// Kept for the whole run: the title holds on to the pointers.
fn title_argv(program: &str, args: &[String]) -> TitleArgv {
    let list: Vec<*mut c_char> = std::iter::once(program)
        .chain(args.iter().map(String::as_str))
        .filter_map(|a| std::ffi::CString::new(a).ok())
        .map(std::ffi::CString::into_raw)
        .collect();
    let count = list.len() as i32;
    // `argv[argc]` is null.
    let list: Box<[*mut c_char]> = list.into_iter().chain(Some(std::ptr::null_mut())).collect();
    TitleArgv {
        count: count.into(),
        list: Box::leak(list).as_mut_ptr().into(),
    }
}

fn argv() -> &'static TitleArgv {
    static ARGV: std::sync::OnceLock<TitleArgv> = std::sync::OnceLock::new();
    ARGV.get_or_init(|| {
        // The program's name stays what the host says (as it was before).
        let program = std::env::args_os().next().unwrap_or_default();
        let args = runtime::title_args();
        tracing::info!(?args, "the title's arguments");
        title_argv(&program.to_string_lossy(), args)
    })
}

/// See [`TitleArgv`].
pub extern "C" fn __p___argc() -> *mut i32 {
    argv().count.get()
}

/// See [`TitleArgv`].
pub extern "C" fn __p___argv() -> *mut *mut *mut c_char {
    argv().list.get()
}

/// The title's thread priorities, but for the lowest two, which become
/// "below normal". Six of the title's threads run at "idle", the streaming
/// pager's among them; on the console they have what the rest of the title
/// leaves of its cores. A PC's processors are also wanted by other programs
/// and by our own workers (sixteen when pipelines are made): with every
/// one of them busy such a thread ran once in four seconds or so, when the
/// host's scheduler took pity, and the loading that waits for it with it
/// (run stream-3: loads seen to be done 1.1 s late on average, 4.8 s at
/// worst). `VICTORY_TITLE_PRIORITIES=0`: as the title sets them.
fn title_priority(asked: i32) -> i32 {
    const IDLE: i32 = -15;
    const LOWEST: i32 = -2;
    const BELOW_NORMAL: i32 = -1;
    match asked {
        IDLE..=LOWEST => BELOW_NORMAL,
        other => other,
    }
}

/// `VICTORY_TITLE_PRIORITY_MAX=n` (-1 to 2; not set: 0, normal; `off`: as
/// the title asks): every title thread held at priority `n` at most, but for
/// "time critical" (the title's audio thread), which is kept. City walk, RX
/// 9070 XT and Ryzen 7 7800X3D, 2026-12-05, two runs each: the submitting
/// thread 17.0 instead of 21.4 ms a frame, the listing threads 18 % less time
/// a call, about 2 fps more at the same draws. Some of the title's threads ask for "highest" (2;
/// the asks are logged once per value) and wait for objects very often (in
/// the city walk, 2026-12-05, about 30,000 waits a second over all title
/// threads, nearly all with a timeout other than 0: [`waited`]); each time one wakes
/// above our listing threads (normal) and the submitting thread (above
/// normal) it can take the processor of one a frame waits for.
/// Ported from Darner (`DARNER_TITLE_PRIORITY_MAX`,
/// crates/darner-hle/src/modules/kernel.rs, GPL-3.0-or-later), where with
/// `n = 0` a fixed bench went from 52.6 to 48.1 ms a frame.
fn priority_max() -> Option<i32> {
    static MAX: std::sync::OnceLock<Option<i32>> = std::sync::OnceLock::new();
    *MAX.get_or_init(|| {
        let max = match std::env::var("VICTORY_TITLE_PRIORITY_MAX").as_deref().map(str::trim) {
            Ok("off") => None,
            Ok(v) => Some(v.parse::<i32>().map_or(0, |n| n.clamp(-1, 2))),
            Err(_) => Some(0),
        };
        match max {
            Some(n) => tracing::info!(
                n,
                "the title's thread priorities are capped (VICTORY_TITLE_PRIORITY_MAX; off: not), time critical kept"
            ),
            None => tracing::info!("the title's thread priorities as it asks (VICTORY_TITLE_PRIORITY_MAX=off)"),
        }
        max
    })
}

/// `given` held at `max` at most, "time critical" kept ([`priority_max`]).
fn held_at(given: i32, max: Option<i32>) -> i32 {
    const TIME_CRITICAL: i32 = 15;
    match max {
        Some(max) if given != TIME_CRITICAL => given.min(max),
        _ => given,
    }
}

/// [`title_priority`], then [`held_at`] the cap of [`priority_max`]. Each
/// priority the title asks for is logged once, with what it was given.
pub extern "system" fn SetThreadPriority(thread: *mut c_void, priority: i32) -> i32 {
    static AS_SET: std::sync::OnceLock<bool> = std::sync::OnceLock::new();
    static ASKED: std::sync::Mutex<Vec<i32>> = std::sync::Mutex::new(Vec::new());
    let as_set = *AS_SET.get_or_init(|| std::env::var_os("VICTORY_TITLE_PRIORITIES").is_some_and(|v| v == "0"));
    let given = held_at(if as_set { priority } else { title_priority(priority) }, priority_max());
    {
        let mut asked = ASKED.lock().unwrap_or_else(|e| e.into_inner());
        if !asked.contains(&priority) {
            asked.push(priority);
            tracing::info!(asked = priority, given, "a title thread asks for this priority (logged once per value)");
        }
    }
    // SAFETY: the title passes a thread handle.
    unsafe { windows_sys::Win32::System::Threading::SetThreadPriority(thread, given) }
}

/// `VICTORY_TITLE_POLL_YIELD=1`: a poll of the title's (a wait for one object
/// with a timeout of 0) that finds the object not signalled is followed by
/// `SwitchToThread`, which gives the processor to a thread ready on it, if
/// there is one. In a profile of the city walk (2026-12-05) 77-92 % of the
/// samples of the title's busiest threads lay in the system's wait for one
/// object, nearly all from one place in the title; the counts of [`waited`]
/// then showed about 30,000 waits a second with a timeout other than 0 and
/// only about 40 polls, so there is little for this to give away. Not set: the waits are
/// only counted.
fn poll_yield() -> bool {
    static ON: std::sync::OnceLock<bool> = std::sync::OnceLock::new();
    *ON.get_or_init(|| {
        let on = std::env::var_os("VICTORY_TITLE_POLL_YIELD").is_some_and(|v| v == "1");
        if on {
            tracing::info!("a poll of the title's that finds nothing gives the processor away (VICTORY_TITLE_POLL_YIELD=1)");
        }
        on
    })
}

/// The title's waits for one object since the start: polls (a timeout of 0),
/// of them those that found nothing, other waits, and yields after polls
/// ([`poll_yield`]).
static WAITS: [std::sync::atomic::AtomicU64; 4] = [const { std::sync::atomic::AtomicU64::new(0) }; 4];

/// Counts a wait for one object of the title's that came back with `result`
/// after asking for `ms`; under [`poll_yield`] a poll that found nothing
/// gives the processor away. Every 65,536th of either kind, [`report`].
fn waited(ms: u32, result: u32) {
    use std::sync::atomic::Ordering::Relaxed;
    const WAIT_TIMEOUT: u32 = 258;
    let n = if ms == 0 {
        if result == WAIT_TIMEOUT {
            WAITS[1].fetch_add(1, Relaxed);
            if poll_yield() {
                WAITS[3].fetch_add(1, Relaxed);
                // SAFETY: a plain call on this thread.
                unsafe { windows_sys::Win32::System::Threading::SwitchToThread() };
            }
        }
        WAITS[0].fetch_add(1, Relaxed)
    } else {
        WAITS[2].fetch_add(1, Relaxed)
    };
    if (n & 0xffff) == 0 {
        report();
    }
}

/// At most every 5 s, the title's waits for one object a second since the
/// last report ([`waited`]).
fn report() {
    use std::sync::atomic::Ordering::Relaxed;
    static LAST: std::sync::Mutex<Option<(std::time::Instant, [u64; 4])>> = std::sync::Mutex::new(None);
    let Ok(mut last) = LAST.try_lock() else {
        return;
    };
    let now = std::time::Instant::now();
    let counts: [u64; 4] = std::array::from_fn(|i| WAITS[i].load(Relaxed));
    if let Some((at, before)) = *last {
        let secs = now.duration_since(at).as_secs_f64();
        if secs < 5.0 {
            return;
        }
        let rate = |i: usize| counts[i].saturating_sub(before[i]) as f64 / secs;
        tracing::info!(
            "the title's waits for one object a second: {:.0} polls (a timeout of 0), {:.0} of them found nothing, {:.0} other waits, {:.0} yields after polls (VICTORY_TITLE_POLL_YIELD)",
            rate(0),
            rate(1),
            rate(2),
            rate(3)
        );
        let [card, own] = [0, 1].map(|kind| LONG[kind].each_ref().map(|n| n.swap(0, Relaxed)));
        LONG_SAID.store(0, Relaxed);
        tracing::info!(
            "the title's waits for one object of 30 ms or more in the last {secs:.1} s: {} for an event a fence of its sets (the card, or what we send it), {:.0} ms in all, the longest {:.0} ms; {} for other objects of its own, {:.0} ms, the longest {:.0} ms",
            card[0],
            card[1] as f64 / 1000.0,
            card[2] as f64 / 1000.0,
            own[0],
            own[1] as f64 / 1000.0,
            own[2] as f64 / 1000.0
        );
    }
    *last = Some((now, counts));
}

/// The title's waits for one object of 30 ms or more since the last
/// [`report`] ([`long_wait`]): for an event a fence of the title's sets (0)
/// and for any other object (1), each times, microseconds and the longest.
static LONG: [[std::sync::atomic::AtomicU64; 3]; 2] = [const { [const { std::sync::atomic::AtomicU64::new(0) }; 3] }; 2];
/// Lines said of single waits since the last report ([`long_wait`]).
static LONG_SAID: std::sync::atomic::AtomicU64 = std::sync::atomic::AtomicU64::new(0);

/// A wait of the title's for `handle` that took `took`: from 30 ms on
/// counted by what it was for ([`LONG`]): a fence's event (the title waits
/// for the card, or for what we send it) or an object of its own (its other
/// threads, its own work); from 150 ms on said too, at most 16 lines
/// between two reports.
fn long_wait(handle: usize, took: std::time::Duration) {
    use std::sync::atomic::Ordering::Relaxed;
    let us = took.as_micros() as u64;
    if us < 30_000 {
        return;
    }
    let card = victory_gpu::fence::title_fence_event(handle);
    let kind = usize::from(!card);
    LONG[kind][0].fetch_add(1, Relaxed);
    LONG[kind][1].fetch_add(us, Relaxed);
    LONG[kind][2].fetch_max(us, Relaxed);
    if us >= 150_000 && LONG_SAID.fetch_add(1, Relaxed) < 16 {
        // SAFETY: a plain query.
        let thread = unsafe { windows_sys::Win32::System::Threading::GetCurrentThreadId() };
        tracing::info!(
            ms = us / 1000,
            handle = format_args!("{handle:#x}"),
            thread,
            for_a_fence = card,
            "a long wait of the title's for one object"
        );
    }
}

/// The system's own, then [`waited`]; the wait's last error is kept for
/// the title.
pub extern "system" fn WaitForSingleObjectEx(handle: *mut c_void, ms: u32, alertable: i32) -> u32 {
    use windows_sys::Win32::Foundation::{GetLastError, SetLastError};
    let started = (ms != 0).then(std::time::Instant::now);
    // SAFETY: the title passes its handle.
    let result = unsafe { windows_sys::Win32::System::Threading::WaitForSingleObjectEx(handle, ms, alertable) };
    // SAFETY: plain calls on this thread.
    let error = unsafe { GetLastError() };
    waited(ms, result);
    if let Some(started) = started {
        long_wait(handle as usize, started.elapsed());
    }
    // SAFETY: as above.
    unsafe { SetLastError(error) };
    result
}

/// As [`WaitForSingleObjectEx`], not alertable.
pub extern "system" fn WaitForSingleObject(handle: *mut c_void, ms: u32) -> u32 {
    use windows_sys::Win32::Foundation::{GetLastError, SetLastError};
    let started = (ms != 0).then(std::time::Instant::now);
    // SAFETY: the title passes its handle.
    let result = unsafe { windows_sys::Win32::System::Threading::WaitForSingleObject(handle, ms) };
    // SAFETY: plain calls on this thread.
    let error = unsafe { GetLastError() };
    waited(ms, result);
    if let Some(started) = started {
        long_wait(handle as usize, started.elapsed());
    }
    // SAFETY: as above.
    unsafe { SetLastError(error) };
    result
}

/// How the title's thread affinities are applied (`VICTORY_TITLE_AFFINITY`):
/// `free` (not set) not at all, the title's threads left to the host's
/// scheduler; `keep` as asked, as before 2026-12-05; `spread` the title's
/// processor `i` taken as the `i`-th core's first logical processor, then the
/// cores' second ones. City walk, RX 9070 XT and Ryzen 7 7800X3D, 2026-12-05,
/// two runs each: `free` and `spread` about 1 ms a frame faster than `keep`
/// at the same draws (within the runs' spread).
///
/// The title pins its threads by processor number as on the console's eight
/// cores: its busiest workers to 0-7, one "time critical" thread to 13 alone
/// (found by Darner, `DARNER_TITLE_AFFINITY`,
/// crates/darner-hle/src/modules/kernel.rs, GPL-3.0-or-later, whose players
/// run `free`). Where a core has two logical processors (SMT), 0-7 are four
/// cores: the busiest workers share them two by two, while the other four
/// cores are left to the rest.
#[derive(Clone, Copy, PartialEq, Eq, Debug)]
enum TitleAffinity {
    Keep,
    Free,
    Spread,
}

fn title_affinity() -> TitleAffinity {
    static MODE: std::sync::OnceLock<TitleAffinity> = std::sync::OnceLock::new();
    *MODE.get_or_init(|| {
        let mode = match std::env::var("VICTORY_TITLE_AFFINITY").ok().as_deref().map(str::trim) {
            Some("keep") => TitleAffinity::Keep,
            Some("spread") => TitleAffinity::Spread,
            _ => TitleAffinity::Free,
        };
        tracing::info!(?mode, "how the title's thread affinities are applied (VICTORY_TITLE_AFFINITY: keep, free, spread)");
        mode
    })
}

/// Group 0's logical processors for [`TitleAffinity::Spread`]: the first of
/// each core in the cores' order, then the second of each, and so on. `None`
/// if the system's processor sets could not be read.
fn spread_order() -> Option<&'static [u8]> {
    static ORDER: std::sync::OnceLock<Option<Vec<u8>>> = std::sync::OnceLock::new();
    ORDER
        .get_or_init(|| {
            use windows_sys::Win32::System::SystemInformation::{GetSystemCpuSetInformation, SYSTEM_CPU_SET_INFORMATION};
            use windows_sys::Win32::System::Threading::GetCurrentProcess;
            let mut bytes = 0u32;
            // SAFETY: a size query, then the call into a buffer of that size.
            unsafe { GetSystemCpuSetInformation(std::ptr::null_mut(), 0, &mut bytes, GetCurrentProcess(), 0) };
            let mut buffer = vec![0u64; (bytes as usize).div_ceil(8).max(1)];
            // SAFETY: as above; the buffer holds `bytes` bytes, aligned for the records.
            let ok = unsafe {
                GetSystemCpuSetInformation(buffer.as_mut_ptr().cast(), bytes, &mut bytes, GetCurrentProcess(), 0)
            };
            if ok == 0 {
                return None;
            }
            // (core, logical processor) of each set of group 0.
            let mut sets: Vec<(u8, u8)> = Vec::new();
            let mut at = 0usize;
            while at + size_of::<SYSTEM_CPU_SET_INFORMATION>() <= bytes as usize {
                // SAFETY: a record inside the buffer; each says its own size.
                let info = unsafe { &*(buffer.as_ptr().cast::<u8>().add(at).cast::<SYSTEM_CPU_SET_INFORMATION>()) };
                if info.Size == 0 {
                    break;
                }
                // SAFETY: the record's type is CpuSet (the only one there is).
                let set = unsafe { &info.Anonymous.CpuSet };
                if set.Group == 0 {
                    sets.push((set.CoreIndex, set.LogicalProcessorIndex));
                }
                at += info.Size as usize;
            }
            if sets.is_empty() {
                return None;
            }
            sets.sort_unstable();
            // (rank within its core, core, logical processor)
            let mut ranked: Vec<(u32, u8, u8)> = Vec::with_capacity(sets.len());
            let mut last = None;
            let mut rank = 0u32;
            for &(core, processor) in &sets {
                if last == Some(core) {
                    rank += 1;
                } else {
                    rank = 0;
                    last = Some(core);
                }
                ranked.push((rank, core, processor));
            }
            ranked.sort_unstable();
            let order: Vec<u8> = ranked.into_iter().map(|(_, _, processor)| processor).collect();
            tracing::info!(?order, "the title's processor numbers as spread over the cores (VICTORY_TITLE_AFFINITY=spread)");
            Some(order)
        })
        .as_deref()
}

/// The title's processor mask with its processor `i` taken as `order[i]`;
/// bits past `order` stay as they are.
fn remap_mask(mask: usize, order: &[u8]) -> usize {
    (0..usize::BITS as usize).filter(|&i| mask & (1 << i) != 0).fold(0, |out, i| {
        let to = order.get(i).map_or(i, |&p| usize::from(p));
        if to < usize::BITS as usize { out | 1 << to } else { out }
    })
}

/// [`title_affinity`]. Each mask the title asks for is logged once, with what
/// it was given.
pub extern "system" fn SetThreadGroupAffinity(
    thread: *mut c_void,
    affinity: *const windows_sys::Win32::System::SystemInformation::GROUP_AFFINITY,
    previous: *mut windows_sys::Win32::System::SystemInformation::GROUP_AFFINITY,
) -> i32 {
    use windows_sys::Win32::System::Threading::{GetThreadGroupAffinity, SetThreadGroupAffinity as host_set};
    if affinity.is_null() {
        // SAFETY: the title's arguments, as given.
        return unsafe { host_set(thread, affinity, previous) };
    }
    // SAFETY: the title passes an affinity to read.
    let mut asked = unsafe { *affinity };
    let given = match title_affinity() {
        TitleAffinity::Keep => Some(asked.Mask),
        TitleAffinity::Free => None,
        TitleAffinity::Spread if asked.Group == 0 => {
            Some(spread_order().map_or(asked.Mask, |order| remap_mask(asked.Mask, order)))
        }
        TitleAffinity::Spread => Some(asked.Mask),
    };
    {
        static SAID: std::sync::Mutex<Vec<(u16, usize)>> = std::sync::Mutex::new(Vec::new());
        let mut said = SAID.lock().unwrap_or_else(|e| e.into_inner());
        if said.len() < 64 && !said.contains(&(asked.Group, asked.Mask)) {
            said.push((asked.Group, asked.Mask));
            let wanted = format!("{:#x}", asked.Mask);
            let shown = given.map_or_else(|| "nothing".to_string(), |m| format!("{m:#x}"));
            tracing::info!(
                group = asked.Group,
                asked = %wanted,
                given = %shown,
                "a title thread asks for these processors (logged once per mask)"
            );
        }
    }
    let Some(mask) = given else {
        // As if it were done: the thread keeps what it has, and the title is
        // told what that was.
        if !previous.is_null() {
            // SAFETY: the title's thread handle and its out pointer.
            return unsafe { GetThreadGroupAffinity(thread, previous) };
        }
        return 1;
    };
    if mask != 0 {
        asked.Mask = mask;
    }
    // SAFETY: the title's thread handle and out pointer, our copy of its affinity.
    unsafe { host_set(thread, &asked, previous) }
}

pub(crate) fn module() -> HleModule {
    HleModule {
        name: "kernel",
        dlls: &[
            "kernel32.dll",
            "kernelbase.dll",
            "api-ms-win-core-libraryloader-*",
            "api-ms-win-core-processthreads-*",
            "api-ms-win-core-debug-*",
            "api-ms-win-core-errorhandling-*",
            "api-ms-win-crt-runtime-*",
            // For the two waits below only; the rest of the set is the host's.
            "api-ms-win-core-synch-*",
            // For `SetThreadGroupAffinity` only.
            "api-ms-win-core-processtopology-*",
        ],
        exports: vec![
            hle_export!(__p___argc),
            hle_export!(__p___argv),
            hle_export!(GetModuleHandleW),
            hle_export!(GetModuleHandleA),
            hle_export!(GetModuleFileNameW),
            hle_export!(GetModuleFileNameA),
            hle_export!(LoadLibraryExA),
            hle_export!(LoadLibraryExW),
            hle_export!(LoadLibraryA),
            hle_export!(LoadLibraryW),
            hle_export!(GetProcAddress),
            hle_export!(FreeLibrary),
            hle_export!(DisableThreadLibraryCalls),
            hle_export!(OutputDebugStringA),
            hle_export!(OutputDebugStringW),
            hle_export!(exit),
            hle_export!(abort),
            hle_export!(terminate),
            hle_export!(_invalid_parameter_noinfo_noreturn),
            hle_export!(TerminateProcess),
            hle_export!(SetUnhandledExceptionFilter),
            hle_export!(SetThreadPriority),
            hle_export!(WaitForSingleObjectEx),
            hle_export!(WaitForSingleObject),
            hle_export!(SetThreadGroupAffinity),
        ],
    }
}

/// The return addresses above the caller, as `module+rva`, for logs.
#[cfg(feature = "diagnostics")]
pub(crate) fn callers() -> String {
    host::callers()
}

#[cfg(windows)]
mod host {
    use std::ffi::c_void;

    use windows_sys::Win32::Foundation::{FreeLibrary, SetLastError};
    use windows_sys::Win32::System::Diagnostics::Debug::RtlCaptureStackBackTrace;
    use windows_sys::Win32::System::LibraryLoader::{
        DisableThreadLibraryCalls, GetModuleFileNameA, GetModuleFileNameW, GetModuleHandleA,
        GetModuleHandleW, GetProcAddress, LoadLibraryExA, LoadLibraryExW,
    };
    use windows_sys::Win32::System::Threading::TerminateProcess;

    unsafe extern "C" {
        #[link_name = "exit"]
        fn crt_exit(code: i32) -> !;
        #[link_name = "abort"]
        fn crt_abort() -> !;
    }

    // SAFETY (every function): forwarding the title's own arguments to the
    // host API of the same name.

    pub(super) fn get_module_handle_w(name: *const u16) -> *mut c_void {
        // SAFETY: see above.
        unsafe { GetModuleHandleW(name) }
    }

    pub(super) fn get_module_handle_a(name: *const u8) -> *mut c_void {
        // SAFETY: see above.
        unsafe { GetModuleHandleA(name) }
    }

    pub(super) fn get_module_file_name_w(module: *mut c_void, out: *mut u16, size: u32) -> u32 {
        // SAFETY: see above.
        unsafe { GetModuleFileNameW(module, out, size) }
    }

    pub(super) fn get_module_file_name_a(module: *mut c_void, out: *mut u8, size: u32) -> u32 {
        // SAFETY: see above.
        unsafe { GetModuleFileNameA(module, out, size) }
    }

    pub(super) fn set_last_error(code: u32) {
        // SAFETY: see above.
        unsafe { SetLastError(code) }
    }

    pub(super) fn load_library_ex_a(name: *const u8, file: *mut c_void, flags: u32) -> *mut c_void {
        // SAFETY: see above.
        unsafe { LoadLibraryExA(name, file, flags) }
    }

    pub(super) fn load_library_ex_w(
        name: *const u16,
        file: *mut c_void,
        flags: u32,
    ) -> *mut c_void {
        // SAFETY: see above.
        unsafe { LoadLibraryExW(name, file, flags) }
    }

    pub(super) fn get_proc_address(module: *mut c_void, name: *const u8) -> *mut c_void {
        // SAFETY: see above.
        unsafe { GetProcAddress(module, name) }.map_or(std::ptr::null_mut(), |f| f as *mut c_void)
    }

    pub(super) fn free_library(module: *mut c_void) -> i32 {
        // SAFETY: see above.
        unsafe { FreeLibrary(module) }
    }

    pub(super) fn disable_thread_library_calls(module: *mut c_void) -> i32 {
        match victory_loader::disable_thread_calls(module as usize) {
            Some(done) => i32::from(done),
            // SAFETY: see above.
            None => unsafe { DisableThreadLibraryCalls(module) },
        }
    }

    pub(super) fn exit(code: i32) -> ! {
        // SAFETY: see above.
        unsafe { crt_exit(code) }
    }

    pub(super) fn abort() -> ! {
        // SAFETY: see above.
        unsafe { crt_abort() }
    }

    pub(super) fn terminate_process(process: *mut c_void, code: u32) -> i32 {
        // SAFETY: see above.
        unsafe { TerminateProcess(process, code) }
    }

    pub(super) fn set_unhandled_exception_filter(filter: extern "system" fn(*const c_void) -> i32) {
        // SAFETY: our filter takes the exception pointers as an opaque pointer.
        unsafe {
            windows_sys::Win32::System::Diagnostics::Debug::SetUnhandledExceptionFilter(
                std::mem::transmute::<
                    extern "system" fn(*const c_void) -> i32,
                    windows_sys::Win32::System::Diagnostics::Debug::LPTOP_LEVEL_EXCEPTION_FILTER,
                >(filter),
            )
        };
    }

    pub(super) fn report_unhandled(info: *const c_void) {
        // SAFETY: the system's exception pointers, passed to the filter.
        unsafe { victory_loader::report_unhandled(info.cast()) };
    }

    pub(super) fn note_title_output(line: &str) {
        victory_loader::note_title_output(line);
    }

    /// Our caller's callers, as `module+rva`.
    pub(super) fn callers() -> String {
        let mut frames = [std::ptr::null_mut(); 12];
        // SAFETY: fills at most `frames.len()` return addresses.
        let n = unsafe {
            RtlCaptureStackBackTrace(
                2,
                frames.len() as u32,
                frames.as_mut_ptr(),
                std::ptr::null_mut(),
            )
        };
        let names: Vec<_> = frames[..usize::from(n)]
            .iter()
            .map(|&f| victory_loader::locate(f as usize))
            .collect();
        names.join(" < ")
    }
}

#[cfg(not(windows))]
mod host {
    use std::ffi::c_void;

    pub(super) fn get_module_handle_w(_: *const u16) -> *mut c_void {
        std::ptr::null_mut()
    }

    pub(super) fn get_module_handle_a(_: *const u8) -> *mut c_void {
        std::ptr::null_mut()
    }

    pub(super) fn load_library_ex_a(_: *const u8, _: *mut c_void, _: u32) -> *mut c_void {
        std::ptr::null_mut()
    }

    pub(super) fn get_module_file_name_w(_: *mut c_void, _: *mut u16, _: u32) -> u32 {
        0
    }

    pub(super) fn get_module_file_name_a(_: *mut c_void, _: *mut u8, _: u32) -> u32 {
        0
    }

    pub(super) fn set_last_error(_: u32) {}

    pub(super) fn load_library_ex_w(_: *const u16, _: *mut c_void, _: u32) -> *mut c_void {
        std::ptr::null_mut()
    }

    pub(super) fn get_proc_address(_: *mut c_void, _: *const u8) -> *mut c_void {
        std::ptr::null_mut()
    }

    pub(super) fn free_library(_: *mut c_void) -> i32 {
        0
    }

    pub(super) fn disable_thread_library_calls(_: *mut c_void) -> i32 {
        0
    }

    pub(super) fn exit(code: i32) -> ! {
        std::process::exit(code)
    }

    pub(super) fn abort() -> ! {
        std::process::abort()
    }

    pub(super) fn terminate_process(_: *mut c_void, code: u32) -> i32 {
        std::process::exit(code as i32)
    }

    pub(super) fn set_unhandled_exception_filter(_: extern "system" fn(*const c_void) -> i32) {}

    pub(super) fn report_unhandled(_: *const c_void) {}

    pub(super) fn note_title_output(_: &str) {}

    pub(super) fn callers() -> String {
        String::new()
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The title's idle and lowest threads run below normal; the others as
    /// it sets them.
    #[test]
    fn no_title_thread_waits_for_idle_processors() {
        let given: Vec<i32> = [-15, -2, -1, 0, 1, 2, 15].into_iter().map(title_priority).collect();
        assert_eq!(given, [-1, -1, -1, 0, 1, 2, 15]);
        use windows_sys::Win32::System::Threading::{GetCurrentThread, GetThreadPriority};
        std::thread::spawn(|| {
            // SAFETY: plain calls on this thread.
            let thread = unsafe { GetCurrentThread() };
            assert_eq!(SetThreadPriority(thread, -15), 1);
            // SAFETY: as above.
            assert_eq!(unsafe { GetThreadPriority(thread) }, -1);
        })
        .join()
        .unwrap();
    }

    /// `VICTORY_TITLE_PRIORITY_MAX`: highest and above normal held at the
    /// cap, time critical kept, the rest unchanged; off, nothing changes.
    #[test]
    fn the_priority_cap_holds_all_but_time_critical() {
        let asks = [-15, -2, -1, 0, 1, 2, 15];
        let held = |max| -> Vec<i32> { asks.iter().map(|&p| held_at(title_priority(p), max)).collect() };
        assert_eq!(held(None), [-1, -1, -1, 0, 1, 2, 15]);
        assert_eq!(held(Some(0)), [-1, -1, -1, 0, 0, 0, 15]);
        assert_eq!(held(Some(1)), [-1, -1, -1, 0, 1, 1, 15]);
        assert_eq!(held(Some(-1)), [-1, -1, -1, -1, -1, -1, 15]);
    }

    /// `VICTORY_TITLE_AFFINITY=spread`: the title's processor `i` becomes the
    /// `i`-th of the order; bits past the order stay as they are.
    #[test]
    fn the_title_processors_are_taken_in_order() {
        let order = [0u8, 2, 4, 6, 1, 3, 5, 7];
        assert_eq!(remap_mask(0b1, &order), 0b1);
        assert_eq!(remap_mask(0b10, &order), 0b100);
        assert_eq!(remap_mask(0b1111, &order), 0b101_0101);
        assert_eq!(remap_mask(1 << 9, &order), 1 << 9);
    }

    #[test]
    fn title_images_report_their_original_path() {
        let base = 0x7000_0000_0000;
        runtime::set_image_path(base, std::path::Path::new(r"C:\title\game.exe"));
        let module = base as *mut c_void;
        let mut buf = [0xFFFFu16; 32];
        let n = GetModuleFileNameW(module, buf.as_mut_ptr(), buf.len() as u32);
        assert_eq!(
            String::from_utf16_lossy(&buf[..n as usize]),
            r"C:\title\game.exe"
        );
        assert_eq!(buf[n as usize], 0);

        // Too small: truncated, NUL-terminated, the buffer size returned.
        let mut small = [0u8; 4];
        assert_eq!(GetModuleFileNameA(module, small.as_mut_ptr(), 4), 4);
        assert_eq!(&small, &[b'C', b':', b'\\', 0]);
    }

    /// The title's arguments come right after the program, and the list ends
    /// in a null pointer; without any there is only the program.
    #[test]
    fn the_title_gets_its_own_arguments() {
        let read = |made: &TitleArgv| {
            // SAFETY: made above, kept for the whole run.
            unsafe {
                let (count, list) = (*made.count.get() as usize, *made.list.get());
                assert!((*list.add(count)).is_null());
                (0..count)
                    .map(|i| CStr::from_ptr(*list.add(i)).to_str().unwrap().to_owned())
                    .collect::<Vec<_>>()
            }
        };
        let some = title_argv("victory.exe", &["-skipToIIS".into(), "-x=1".into()]);
        assert_eq!(read(&some), ["victory.exe", "-skipToIIS", "-x=1"]);
        assert_eq!(read(&title_argv("victory.exe", &[])), ["victory.exe"]);
        // What the title is given: the same list every time.
        assert_eq!(__p___argc(), __p___argc());
        // SAFETY: as above.
        unsafe { assert_eq!((*__p___argc(), (**__p___argv()).is_null()), (1, false)) };
    }

    fn w(text: &str) -> Vec<u16> {
        text.encode_utf16().chain(Some(0)).collect()
    }

    #[cfg(windows)]
    #[test]
    fn host_lookups_by_name_get_our_overrides() {
        let kernel32 = GetModuleHandleW(w("kernel32.dll").as_ptr());
        assert!(!kernel32.is_null());
        let ours = crate::registry::lookup("kernel32.dll", "CreateFileW").unwrap();
        assert_eq!(
            GetProcAddress(kernel32, c"CreateFileW".as_ptr().cast()) as usize,
            ours
        );
        // A plain name stays the host's.
        let host = host::get_proc_address(kernel32, c"GetTickCount".as_ptr().cast());
        assert!(!host.is_null());
        assert_eq!(
            GetProcAddress(kernel32, c"GetTickCount".as_ptr().cast()),
            host
        );
        // Host DLLs outside the host policy do not exist for the title.
        assert!(LoadLibraryW(w("wininet.dll").as_ptr()).is_null());
        assert!(LoadLibraryA(c"C:\\Windows\\System32\\urlmon".as_ptr().cast()).is_null());
        assert!(GetModuleHandleW(w("WININET.DLL").as_ptr()).is_null());
        assert_eq!(
            // SAFETY: reads this thread's last error.
            unsafe { windows_sys::Win32::Foundation::GetLastError() },
            ERROR_MOD_NOT_FOUND
        );
        assert!(!LoadLibraryW(w("kernel32").as_ptr()).is_null());
        // By ordinal too (ws2_32 #4 is `connect`).
        let ws2 = LoadLibraryW(w("ws2_32.dll").as_ptr());
        assert_eq!(
            GetProcAddress(ws2, 4 as *const u8) as usize,
            crate::registry::lookup("ws2_32.dll", "connect").unwrap()
        );
    }

    #[test]
    fn title_dlls_and_pseudo_modules_are_found_by_name() {
        let base = 0x7100_0000_0000usize;
        runtime::set_image_path(base, std::path::Path::new(r"C:\title\Mapped.dll"));
        runtime::set_title_dll_loader(Box::new(|file| match file {
            "late.dll" => Ok(Some(0x7200_0000_0000)),
            "broken.dll" => Err("bad image".into()),
            _ => Ok(None),
        }));
        let mapped = base as *mut c_void;
        assert_eq!(GetModuleHandleW(w("MAPPED").as_ptr()), mapped);
        assert_eq!(GetModuleHandleA(c"sub\\mapped.dll".as_ptr().cast()), mapped);
        assert_eq!(LoadLibraryW(w("mapped.dll").as_ptr()), mapped);
        assert_eq!(FreeLibrary(mapped), 1, "title images stay loaded");

        // Not mapped yet: `LoadLibrary` maps it, `GetModuleHandle` does not.
        assert!(GetModuleHandleW(w("late.dll").as_ptr()).is_null());
        assert_eq!(
            LoadLibraryA(c"late".as_ptr().cast()) as usize,
            0x7200_0000_0000
        );
        assert!(LoadLibraryA(c"broken.dll".as_ptr().cast()).is_null());
        // As data it runs no code, so the host loads it (and finds nothing).
        let data = LoadLibraryExW(w("late.dll").as_ptr(), std::ptr::null_mut(), 0x2);
        assert_ne!(data as usize, 0x7200_0000_0000);

        let runtime = LoadLibraryA(c"xgameruntime.dll".as_ptr().cast());
        assert!(!runtime.is_null());
        assert_eq!(GetModuleHandleW(w("XGameRuntime.dll").as_ptr()), runtime);
    }

    /// No buffer: nothing written, the error says it was too small.
    #[test]
    fn a_title_image_name_into_no_buffer() {
        let base = 0x7300_0000_0000;
        runtime::set_image_path(base, std::path::Path::new(r"C:\title\game.exe"));
        let module = base as *mut c_void;
        assert_eq!(GetModuleFileNameW(module, std::ptr::null_mut(), 0), 0);
        assert_eq!(GetModuleFileNameA(module, std::ptr::null_mut(), 0), 0);
        #[cfg(windows)]
        {
            // SAFETY: reads this thread's last error.
            let last = unsafe { windows_sys::Win32::Foundation::GetLastError() };
            assert_eq!(last, ERROR_INSUFFICIENT_BUFFER);
        }
    }
}
