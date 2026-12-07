//! Diagnostics of the sizes the ray-tracing structure builders tell the
//! title ([`crate::hwrt`]): one line per distinct answer.
//!
//! The part of VIctory-MA's `dxr.rs` (GPL-3.0) that hardware ray tracing
//! calls. Its watch over the title's own builder's size answers is not here.

use std::collections::HashSet;
use std::sync::{LazyLock, Mutex};

/// The input shape's key of the inputs at `at`, as the size lines name it.
/// Not read here: always none (VIctory-MA parses the title's inputs for it).
pub(crate) fn shape_key(_at: u64) -> Option<u64> {
    None
}

/// One line per distinct size a builder told the title, by input shape.
/// `sizes` are the result, scratch and update-scratch sizes of a prebuild
/// answer, or a postbuild answer in its first word; `% 256` is the first
/// word's, as the title's allocations place what follows it.
pub(crate) fn note_answer(builder: &'static str, what: &'static str, key: Option<u64>, sizes: [u64; 3]) {
    type Seen = HashSet<(&'static str, &'static str, Option<u64>, [u64; 3])>;
    static SEEN: LazyLock<Mutex<Seen>> = LazyLock::new(Mutex::default);
    const MOST: usize = 8192;
    {
        let mut seen = SEEN.lock().unwrap_or_else(|e| e.into_inner());
        if seen.len() >= MOST || !seen.insert((builder, what, key, sizes)) {
            return;
        }
    }
    tracing::info!(
        builder,
        what,
        shape = format_args!("{:016x}", key.unwrap_or(0)),
        result = sizes[0],
        scratch = sizes[1],
        update_scratch = sizes[2],
        off_256 = sizes[0] % 256,
        "BVH size answer"
    );
}
