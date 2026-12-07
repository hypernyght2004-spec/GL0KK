//! Texture trouble the player sees, said as it happens: a warning in the log
//! every 5 seconds in which textures were late, missing, wrong or kept out
//! for want of room (asked for on 2026-12-02: "a message whenever a texture
//! is late or bugged, the trees' too"). Read from the counters the texture
//! pass keeps anyway; nothing is measured twice. GL0KK's report lists them
//! with their times (`monitor/Monitor.cs`).
//!
//! What is said (each only when it happened):
//! - slots shown late: a draw read the slot before its texture was on the
//!   card; meanwhile it showed the neutral texture (`neutral_shown`: a hole
//!   or a grey surface on screen) or the texture it had before
//!   (`other_shown`: an older, smaller or other texture);
//! - textures shown for the first time long after they were asked for;
//! - textures that changed in title memory without the title saying so,
//!   and were uploaded again (`changed_unannounced`: for a few frames the
//!   card showed their old bytes);
//! - textures waiting now, the oldest of them, and passes that found no
//!   room on the card (`no_room`: textures wait until some are let go).

use std::sync::atomic::{AtomicU64, Ordering::Relaxed};

/// The counters at the line before: slots shown late, the frames they
/// waited, slots that showed the neutral texture, slots that went on
/// showing another, textures that changed unannounced, passes without room.
static BEFORE: [AtomicU64; 6] = [const { AtomicU64::new(0) }; 6];

/// The 5-second spans with trouble since the start.
static SAID: AtomicU64 = AtomicU64::new(0);

/// A slot shown this many frames late or more is trouble (a sixth of a
/// second at 30 a second: seen); fewer is the upload's own time. Slots held
/// on the neutral texture for a frame or two are not trouble by themselves:
/// on a walk (2026-12-02, watch1) 100 to 350 of them a frame, every span,
/// the longest 3 frames; they are counted in the line (`neutral_shown`).
const LATE_FRAMES: u64 = 5;
/// A texture first shown this many frames or more after it was due is
/// trouble (a second: a texture that comes late); on the same walk the most
/// was 20. Counted from when it was due, not from the title's write of its
/// slot: a title writes slots of textures whose memory it maps much later
/// (the queue's oldest slot was then written up to 7,900 frames before:
/// the title's streaming, not ours).
const WAIT_FRAMES: u64 = 30;

/// The line for the last 5 seconds: `served` as the texture pass counted
/// them (first shown at the first look, the frames after they were due in
/// all and at most; after their memory was not there, the frames after
/// their write in all and at most), `draws` a frame lately (no line while
/// the title draws no world: loading screens).
pub(crate) fn line(served: &[u64; 6], draws: f64) {
    let late = crate::descriptor::host::late_counts();
    let now = [
        late[0],
        late[1],
        late[3],
        crate::descriptor::host::kept_shown(),
        crate::draw::HEAP_TEXTURES_RECHECKED[1].load(Relaxed),
        crate::draw::HEAP_TEXTURES_FULL.load(Relaxed),
    ];
    let d: [u64; 6] = std::array::from_fn(|i| now[i].saturating_sub(BEFORE[i].swap(now[i], Relaxed)));
    let late_most = crate::descriptor::host::LATE_MOST_LATELY.swap(0, Relaxed);
    let queue = crate::draw::HEAP_TEXTURES_QUEUE.each_ref().map(|n| n.load(Relaxed));
    let (due, away, oldest) = (queue[1], queue[2], queue[4]);
    if draws < 500.0 {
        return;
    }
    let [late_n, late_frames, neutral, kept, changed, no_room] = d;
    // At the first look, the frames a slot was due before the pass took it:
    // ours. After looks that found its memory not mapped: the frames since
    // the title wrote it, the title's own wait mostly.
    let (first_most, after_memory_most) = (served[2], served[5]);
    let trouble = (late_n > 0 && late_most >= LATE_FRAMES) || changed > 0 || no_room > 0 || first_most >= WAIT_FRAMES;
    if !trouble {
        return;
    }
    let n = SAID.fetch_add(1, Relaxed) + 1;
    tracing::warn!(
        late = late_n,
        late_frames_avg = format_args!("{:.1}", late_frames as f64 / late_n.max(1) as f64),
        late_frames_most = late_most,
        neutral_shown = neutral,
        other_shown = kept,
        first_shown = served[0] + served[3],
        first_frames_most = first_most,
        after_memory_frames_most = after_memory_most,
        changed_unannounced = changed,
        waiting = due,
        waiting_for_memory = away,
        waiting_oldest_frames = oldest,
        no_room = no_room,
        spans = n,
        "texture trouble in the last 5 s"
    );
}
