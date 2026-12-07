//! Pipelines the host driver's compiler crashed on in an earlier run, left
//! out of later runs.
//!
//! The driver compiles a host pipeline inside our process, and a compiler that
//! crashes on one ends the run. AMD's (`amdxc64.dll`, Adrenalin 26.11.2, an RX
//! 9070 XT) did so on one compute shader (`f16876929fa64f9f`), twice at the
//! same address, each time minutes into play, when the title first dispatched
//! with it (2026-12-01). The warm-up guards the pipelines earlier runs used by
//! making them in processes of their own (`known`, `warm-bad.txt`); one met
//! for the first time is made here, by a worker or by the thread that wants it.
//!
//! So while a thread makes a host pipeline it notes which ([`making`]). An
//! exception that ends processes, raised on that thread meanwhile, appends the
//! pipeline's key to `crashed-pipelines.txt` beside the pipeline library before
//! the process goes. Later runs leave that pipeline out as `VICTORY_LEAVE_OUT`
//! does (its draws and dispatches are dropped and counted with those left
//! out), and the title runs on past the place. If the compile returns after
//! all (the driver handled its own exception), a second line takes the note
//! back.
//!
//! The file is text, a line per note: `crashed <key> <stage> <hash>, ...` or
//! `survived <key>`. Deleting a line (or the file) lets that pipeline be made
//! again, e.g. after a driver update. `VICTORY_CRASHED_PIPELINES=0`: no notes
//! are made and nothing is left out.
//!
//! The warm-up's own list of pipelines that ended or hung one of its
//! processes (`warm-bad.txt`, beside it) is left out the same way: what ended
//! a process of the warm-up ends the run when a draw asks for it here. On the
//! RX 9070 XT above it held 78 (70 compute pipelines, 8 of meshes or vertices
//! with pixels; `f16876929fa64f9f`'s among them, each an access violation),
//! and no translation switch tried (`VICTORY_RDNA_FLOAT=0`,
//! `VICTORY_SHADER_OPT`, the LDS, wave and loop switches) had the driver make
//! that one. 66 of the 70 compute pipelines were made without one clean-up
//! pass, the other 4 (`f16876929fa64f9f`'s too) with a view's size asked
//! through a handle of its own: the warm-up now tries such forms on a pipeline
//! that ended its process and, where one works, translates its shaders so
//! from then on (`variants`, `shader-variants.txt`) instead of listing it. The
//! warm-up never makes its listed ones again either: deleting the file after a
//! driver update has both try them.

use std::cell::{Cell, RefCell};
use std::collections::HashSet;
use std::fs::File;
use std::io::Write;
use std::path::PathBuf;
use std::sync::{Arc, OnceLock};

use windows_sys::Win32::Foundation::{
    EXCEPTION_ACCESS_VIOLATION, EXCEPTION_ILLEGAL_INSTRUCTION, EXCEPTION_IN_PAGE_ERROR,
    EXCEPTION_INT_DIVIDE_BY_ZERO, EXCEPTION_PRIV_INSTRUCTION,
};
use windows_sys::Win32::System::Diagnostics::Debug::{
    AddVectoredExceptionHandler, EXCEPTION_CONTINUE_SEARCH, EXCEPTION_POINTERS,
};

use super::Shader;

/// The notes' file name, beside the pipeline library.
const NAME: &str = "crashed-pipelines.txt";

/// The warm-up's list, beside it: a line per pipeline, its key first.
const WARM_BAD: &str = "warm-bad.txt";

/// What a compile may raise that ends the process when nobody handles it.
const ENDING: [i32; 5] = [
    EXCEPTION_ACCESS_VIOLATION,
    EXCEPTION_INT_DIVIDE_BY_ZERO,
    EXCEPTION_IN_PAGE_ERROR,
    EXCEPTION_ILLEGAL_INSTRUCTION,
    EXCEPTION_PRIV_INSTRUCTION,
];

fn on() -> bool {
    static ON: OnceLock<bool> = OnceLock::new();
    *ON.get_or_init(|| std::env::var_os("VICTORY_CRASHED_PIPELINES").is_none_or(|v| v != "0"))
}

/// The notes' file: one of its own for each form of the translations that
/// changes what the driver is given to compile (`variants::form`: hardware
/// ray tracing, the title's own structure builder, the test forms of another
/// card), so that a crash in one form does not leave a pipeline out of the
/// runs of another, where the driver makes it. Test runs of those forms
/// (2026-12-06) noted three pipelines in the usual file, and runs without
/// them left out one the driver makes there.
fn path() -> Option<PathBuf> {
    super::library::folder().map(|dir| dir.join(super::variants::written(NAME)))
}

/// The pipelines left out, by where they were found.
struct Left {
    /// Noted by a run whose compile crashed (`crashed-pipelines.txt`).
    noted: HashSet<String>,
    /// The warm-up's (`warm-bad.txt`), those not noted.
    warm_up: HashSet<String>,
}

/// The keys the notes and the warm-up's list leave out, read once the
/// library's folder is known.
fn crashed() -> Option<&'static Left> {
    static KEYS: OnceLock<Left> = OnceLock::new();
    if let Some(keys) = KEYS.get() {
        return Some(keys);
    }
    let path = path()?;
    Some(KEYS.get_or_init(|| {
        let noted = read(&std::fs::read_to_string(&path).unwrap_or_default());
        // (The usual list and, in a run of another form, that form's own.)
        let mut warm_up = match path.parent() {
            Some(dir) => read_warm_up(&super::variants::read_with_form(dir, WARM_BAD)),
            None => HashSet::new(),
        };
        warm_up.retain(|key| !noted.contains(key));
        if !noted.is_empty() || !warm_up.is_empty() {
            tracing::warn!(
                pipelines = noted.len() + warm_up.len(),
                noted = noted.len(),
                warm_up = warm_up.len(),
                file = %path.display(),
                "pipelines the host's compiler crashed on in earlier runs are left out \
                 (noted: by a run, warm_up: they ended or hung a process of the warm-up, warm-bad.txt; \
                 delete their lines to make them again; VICTORY_CRASHED_PIPELINES=0: all)"
            );
        }
        Left { noted, warm_up }
    }))
}

/// The keys of `text` (the warm-up's list): the first word of a line, 32
/// hex digits.
fn read_warm_up(text: &str) -> HashSet<String> {
    text.lines()
        .filter_map(|line| line.split_whitespace().next())
        .filter(|key| key.len() == 32 && key.bytes().all(|b| b.is_ascii_hexdigit()))
        .map(str::to_owned)
        .collect()
}

/// The keys `text` (the notes) leaves out: noted as crashed, not taken back.
fn read(text: &str) -> HashSet<String> {
    let mut keys = HashSet::new();
    for line in text.lines() {
        let mut words = line.split_whitespace();
        match (words.next(), words.next()) {
            (Some("crashed"), Some(key)) => {
                keys.insert(key.to_owned());
            }
            (Some("survived"), Some(key)) => {
                keys.remove(key);
            }
            _ => {}
        }
    }
    keys
}

/// The stages and hashes of `shaders`, as the notes and the log give them.
fn named(shaders: &[Arc<Shader>]) -> String {
    let names: Vec<String> = shaders.iter().map(|s| format!("{} {}", s.stage, s.hash)).collect();
    names.join(", ")
}

/// Why the pipeline `key` is left out, if the host's compiler crashed making
/// it in an earlier run or in the warm-up.
pub(super) fn left_out(key: &str, shaders: &[Arc<Shader>]) -> Option<&'static str> {
    if !on() {
        return None;
    }
    let left = crashed()?;
    if left.noted.contains(key) {
        tracing::warn!(
            key,
            shaders = %named(shaders),
            "a pipeline the host's compiler crashed on in an earlier run: left out"
        );
        return Some("the host's compiler crashed making it in an earlier run, left out");
    }
    if left.warm_up.contains(key) {
        tracing::warn!(
            key,
            shaders = %named(shaders),
            "a pipeline that ended or hung a process of the warm-up (warm-bad.txt): left out"
        );
        return Some("the host's compiler crashed or hung making it in the warm-up, left out");
    }
    None
}

/// The notes' file, opened to append before any compile it may have to tell
/// of: the exception handler writes to it without opening or allocating.
static NOTES: OnceLock<File> = OnceLock::new();

thread_local! {
    /// The pipeline this thread makes: its key and its line for the notes.
    static MAKING: RefCell<Option<(String, String)>> = const { RefCell::new(None) };
    /// Whether that line was written (an exception came meanwhile).
    static WRITTEN: Cell<bool> = const { Cell::new(false) };
}

/// While the returned guard lives, an exception that ends processes, raised
/// on this thread, notes the pipeline `key` (made of `shaders`) as one the
/// host's compiler crashed on.
pub(super) fn making(key: &str, shaders: &[Arc<Shader>]) -> Making {
    if !on() {
        return Making(false);
    }
    if NOTES.get().is_none() {
        let Some(path) = path() else { return Making(false) };
        match std::fs::OpenOptions::new().create(true).append(true).open(&path) {
            Ok(file) => {
                let _ = NOTES.set(file);
            }
            Err(e) => {
                tracing::warn!(
                    error = %e,
                    file = %path.display(),
                    "pipelines the host's compiler crashes on cannot be noted"
                );
                return Making(false);
            }
        }
    }
    install();
    let line = format!("crashed {key} {}\n", named(shaders));
    MAKING.with(|m| *m.borrow_mut() = Some((key.to_owned(), line)));
    WRITTEN.with(|w| w.set(false));
    Making(true)
}

/// Clears this thread's note when dropped (the compile returned), and takes
/// back a crash written meanwhile: the driver handled that exception itself.
pub(super) struct Making(bool);

impl Drop for Making {
    fn drop(&mut self) {
        if !self.0 {
            return;
        }
        let note = MAKING.with(|m| m.borrow_mut().take());
        if WRITTEN.with(|w| w.replace(false))
            && let Some((key, _)) = note
        {
            if let Some(mut file) = NOTES.get() {
                let _ = file.write_all(format!("survived {key}\n").as_bytes());
            }
            tracing::warn!(
                key,
                "an exception while the host's compiler made a pipeline was handled after all: not left out"
            );
        }
    }
}

/// Registers the handler, once. The write guards' handler goes first and
/// takes its own faults.
fn install() {
    static ONCE: std::sync::Once = std::sync::Once::new();
    // SAFETY: the handler only reads its own thread's note and writes it to
    // a file that is open already.
    ONCE.call_once(|| unsafe {
        AddVectoredExceptionHandler(0, Some(on_exception));
    });
}

/// For an exception that ends processes, writes the note of the pipeline
/// this thread makes, if it makes one; the exception goes on to the other
/// handlers (the crash report) either way.
unsafe extern "system" fn on_exception(info: *mut EXCEPTION_POINTERS) -> i32 {
    // SAFETY: the system passes the exception being dispatched.
    let code = unsafe { (*(*info).ExceptionRecord).ExceptionCode };
    if ENDING.contains(&code) {
        // `try_with`: not while the thread's locals go; `try_borrow`: not
        // while this thread sets its note.
        let _ = MAKING.try_with(|m| {
            let Ok(m) = m.try_borrow() else { return };
            let Some((_, line)) = m.as_ref() else { return };
            if WRITTEN.try_with(|w| w.replace(true)).unwrap_or(true) {
                return;
            }
            if let Some(mut file) = NOTES.get() {
                let _ = file.write_all(line.as_bytes());
            }
        });
    }
    EXCEPTION_CONTINUE_SEARCH
}

#[cfg(test)]
mod tests {
    #[test]
    fn a_crash_taken_back_is_not_left_out() {
        let keys = super::read(
            "crashed 0011 compute f16876929fa64f9f\n\
             crashed 2233 mesh 9e3584abcc819e6c, pixel b8df138593588098\n\
             survived 2233\n\
             a line of something else\n\
             crashed\n",
        );
        assert!(keys.contains("0011"));
        assert!(!keys.contains("2233"));
        assert_eq!(keys.len(), 1);
    }

    #[test]
    fn the_warm_ups_list_is_read() {
        let keys = super::read_warm_up(
            "0629334fc89d66f8cd24f4f5d4b88871 exit code: 0xc0000005\n\
             0268322ecc7f977ed645555820ff9c83 hung for 180 s\n\
             \n\
             not-a-key exit code: 1\n\
             0629334fc89d66f8 too short\n",
        );
        assert!(keys.contains("0629334fc89d66f8cd24f4f5d4b88871"));
        assert!(keys.contains("0268322ecc7f977ed645555820ff9c83"));
        assert_eq!(keys.len(), 2);
    }

    /// A child process makes a pipeline and faults meanwhile, reading address
    /// 8 as the driver's compiler did; after it ended, the note is in the file.
    #[test]
    fn a_fault_while_making_is_noted() {
        const KEY: &str = "00112233445566778899aabbccddeeff";
        const TEST: &str = "pipeline::crashed::tests::a_fault_while_making_is_noted";
        if let Some(dir) = std::env::var_os("VICTORY_CRASHED_CHILD") {
            use windows_sys::Win32::System::Diagnostics::Debug::{SEM_NOGPFAULTERRORBOX, SetErrorMode};
            // SAFETY: no Windows error box for the fault this process ends with.
            unsafe { SetErrorMode(SEM_NOGPFAULTERRORBOX) };
            super::super::library::use_pipeline_cache(dir.into());
            let _making = super::making(KEY, &[]);
            // SAFETY: none: the fault is the point, and ends the process.
            unsafe { std::ptr::read_volatile(std::ptr::without_provenance::<u8>(8)) };
            unreachable!("the read faults");
        }
        let dir = std::env::temp_dir().join(format!("victory-crashed-test-{}", std::process::id()));
        std::fs::create_dir_all(&dir).unwrap();
        let status = std::process::Command::new(std::env::current_exe().unwrap())
            .args(["--exact", TEST, "--test-threads=1", "--nocapture"])
            .env("VICTORY_CRASHED_CHILD", &dir)
            .stdout(std::process::Stdio::null())
            .stderr(std::process::Stdio::null())
            .status()
            .unwrap();
        let notes = std::fs::read_to_string(dir.join(super::NAME)).unwrap_or_default();
        let _ = std::fs::remove_dir_all(&dir);
        assert!(!status.success(), "the child faulted");
        assert!(super::read(&notes).contains(KEY), "noted: {notes:?}");
    }
}
