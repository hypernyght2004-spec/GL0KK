//! Shaders translated with other clean-up passes than the run's, because the
//! host driver's compiler crashes on their usual translation
//! (`shader-variants.txt`, beside the pipeline library).
//!
//! AMD's compiler (`amdxc64.dll`, Adrenalin 26.11.2, an RX 9070 XT) ended the
//! process on 70 of the title's compute programs, each with an access
//! violation reading address 8, though `dxil.dll` validates them all
//! (2026-12-01). Two kinds:
//!
//! - 66 large ones: leaving out calls anywhere in a large region had the
//!   driver make them, so it is the amount of code at once. Translated
//!   without the pass that gives one value one instruction
//!   (`VICTORY_SHADER_OPT` 63 without 4, i.e. 59), whose shared values live
//!   longer, they were made.
//! - 4 small ones, each reading a raw view at an address computed from that
//!   view's own size: with the size asked through a handle of its own
//!   (`bitcode::opt::SIZE_APART`, 63 with 128, i.e. 191) they were made.
//!
//! Neither changes what a program computes.
//!
//! The file is text, a line per shader: `<hash> opt=<passes>`, the 16 hex
//! digits the log names a shader by and the passes and forms as
//! `VICTORY_SHADER_OPT` takes them; `#` starts a comment, and of two lines for
//! a shader the later one counts. The warm-up adds the lines for a pipeline it finds the driver
//! makes so (`victory warm`, after one that ended its process alone).
//! Deleting a line (or the file) has the shader translated as usual again,
//! e.g. after a driver update. `VICTORY_SHADER_VARIANTS=0`: none.
//!
//! `VICTORY_SHADER_OPT_TRY=<passes>`: every shader is translated with those
//! instead of what the file says (the warm-up's tries).

use std::collections::HashMap;
use std::io::Write;
use std::path::{Path, PathBuf};
use std::sync::OnceLock;

/// The file's name, beside the pipeline library.
pub(crate) const FILE: &str = "shader-variants.txt";

static DIR: OnceLock<PathBuf> = OnceLock::new();

/// The file is in `dir` (the pipelines' folder) from now on.
pub(crate) fn use_folder(dir: PathBuf) {
    let _ = DIR.set(dir);
}

/// The form of the translations that changes what the driver is given to
/// compile, if not the usual: `hwrt` with hardware ray tracing
/// (`VICTORY_HW_RT=1`: the ray-tracing programs lifted or missing, their hit
/// shading made), `builder` with the title's own structure builder
/// (`VICTORY_BVH_BUILDER=1`: its hit shading made). What the driver crashed
/// on in such a form, and how it made it after all, is kept in files of that
/// form's own beside the usual ones (`shader-variants-<form>.txt`,
/// `warm-bad-<form>.txt`, `crashed-pipelines-<form>.txt`): a run of that form
/// reads the usual file and then its own (the later line counts), a run
/// without it the usual file alone. AMD's compiler crashed in a run of each
/// form on programs it makes as usually translated (2026-12-06).
pub(crate) fn form() -> Option<&'static str> {
    static FORM: OnceLock<Option<&'static str>> = OnceLock::new();
    *FORM.get_or_init(|| {
        if crate::hwrt::requested() {
            Some("hwrt")
        } else if std::env::var_os("VICTORY_BVH_BUILDER").is_some_and(|v| v == "1") {
            Some("builder")
        } else if std::env::var_os("VICTORY_HOST_AS").is_some() {
            // (the test forms of another card)
            Some("hostas")
        } else {
            None
        }
    })
}

/// `name` (`<stem>.txt`) as the form's own file: `<stem>-<form>.txt`.
pub(crate) fn of_form(name: &str, form: &str) -> String {
    match name.strip_suffix(".txt") {
        Some(stem) => format!("{stem}-{form}.txt"),
        None => format!("{name}-{form}"),
    }
}

/// The text of `dir`'s file `name`, followed by its form's own ([`form`]).
pub(crate) fn read_with_form(dir: &Path, name: &str) -> String {
    let mut text = std::fs::read_to_string(dir.join(name)).unwrap_or_default();
    if let Some(form) = form() {
        if !text.is_empty() && !text.ends_with('\n') {
            text.push('\n');
        }
        text.push_str(&std::fs::read_to_string(dir.join(of_form(name, form))).unwrap_or_default());
    }
    text
}

/// The file `name` notes go to: the form's own in a run of one ([`form`]).
pub(crate) fn written(name: &str) -> String {
    form().map_or_else(|| name.to_owned(), |form| of_form(name, form))
}

/// `VICTORY_SHADER_VARIANTS=0`: no shader is translated with other passes.
pub(crate) fn on() -> bool {
    static ON: OnceLock<bool> = OnceLock::new();
    *ON.get_or_init(|| std::env::var_os("VICTORY_SHADER_VARIANTS").is_none_or(|v| v != "0"))
}

/// `VICTORY_SHADER_OPT_TRY`'s passes.
fn tried() -> Option<u32> {
    static TRY: OnceLock<Option<u32>> = OnceLock::new();
    *TRY.get_or_init(|| {
        let passes = victory_shader::emit::parse_passes(&std::env::var("VICTORY_SHADER_OPT_TRY").ok()?)?;
        tracing::info!(passes, "VICTORY_SHADER_OPT_TRY: every shader translated with those clean-up passes");
        Some(passes)
    })
}

/// Each shader's passes as `text` (the file) gives them.
pub(crate) fn read(text: &str) -> HashMap<String, u32> {
    let mut out = HashMap::new();
    for line in text.lines() {
        let mut words = line.split('#').next().unwrap_or_default().split_whitespace();
        let (Some(hash), Some(opt)) = (words.next(), words.next()) else { continue };
        let Some(passes) = opt.strip_prefix("opt=").and_then(victory_shader::emit::parse_passes) else {
            continue;
        };
        if hash.len() == 16 && hash.bytes().all(|b| b.is_ascii_hexdigit()) {
            out.insert(hash.to_ascii_lowercase(), passes);
        }
    }
    out
}

/// The file's shaders, read once the folder is known.
fn table() -> Option<&'static HashMap<String, u32>> {
    static TABLE: OnceLock<HashMap<String, u32>> = OnceLock::new();
    if let Some(table) = TABLE.get() {
        return Some(table);
    }
    let dir = DIR.get()?;
    Some(TABLE.get_or_init(|| {
        let path = dir.join(FILE);
        let table = if on() { read(&read_with_form(dir, FILE)) } else { HashMap::new() };
        if !table.is_empty() {
            tracing::info!(
                shaders = table.len(),
                file = %path.display(),
                form = form().unwrap_or("usual"),
                "shaders translated with other clean-up passes, which the host's compiler makes \
                 (delete their lines to translate them as usual again; VICTORY_SHADER_VARIANTS=0: all)"
            );
        }
        table
    }))
}

/// The clean-up passes the shader of `container` is translated with in place
/// of the run's, if others.
pub(crate) fn passes(container: &[u8]) -> Option<u32> {
    let passes = match tried() {
        Some(passes) => passes,
        None => {
            let table = table().filter(|t| !t.is_empty())?;
            *table.get(&blake3::hash(container).to_hex()[..16])?
        }
    };
    (passes != victory_shader::emit::configured_shader_opt()).then_some(passes)
}

/// The passes `dir`'s file gives each shader (none when switched off).
pub(crate) fn of(dir: &Path) -> HashMap<String, u32> {
    if !on() {
        return HashMap::new();
    }
    read(&read_with_form(dir, FILE))
}

/// Notes in `dir`'s file (its form's own in a run of one, [`written`]) that
/// the shaders `hashes` are translated with `passes` from now on, with `why`
/// as a comment.
pub(crate) fn note(dir: &Path, hashes: &[String], passes: u32, why: &str) -> std::io::Result<()> {
    let mut text = String::new();
    for hash in hashes {
        text.push_str(&format!("{hash} opt={passes} # {why}\n"));
    }
    std::fs::OpenOptions::new()
        .create(true)
        .append(true)
        .open(dir.join(written(FILE)))?
        .write_all(text.as_bytes())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_file_is_read_line_by_line() {
        let table = read(
            "# the warm-up's\n\
             0268322ECC7F977E opt=59 # made alone, 2026-12-01\n\
             094eae8fb593e189 opt=0x2b\n\
             094eae8fb593e189 opt=33\n\
             short opt=59\n\
             d3a1d8a7d2b4e2f1 opt=fast\n\
             0629334fc89d66f8\n",
        );
        assert_eq!(table.len(), 2);
        assert_eq!(table["0268322ecc7f977e"], 59);
        assert_eq!(table["094eae8fb593e189"], 33, "the later line counts");
    }

    #[test]
    fn notes_are_read_back() {
        let dir = std::env::temp_dir().join(format!("victory-variants-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&dir);
        std::fs::create_dir_all(&dir).unwrap();
        note(&dir, &["0268322ecc7f977e".into(), "094eae8fb593e189".into()], 59, "made alone").unwrap();
        note(&dir, &["094eae8fb593e189".into()], 43, "made alone").unwrap();
        let table = read(&std::fs::read_to_string(dir.join(FILE)).unwrap());
        assert_eq!(table.len(), 2);
        assert_eq!((table["0268322ecc7f977e"], table["094eae8fb593e189"]), (59, 43));
        let _ = std::fs::remove_dir_all(&dir);
    }
}
