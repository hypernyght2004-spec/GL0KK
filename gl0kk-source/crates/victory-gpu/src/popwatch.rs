//! Diagnostics: textures that pop. `VICTORY_POP_WATCH=<from>-<to>[,<from>-<to>..]`
//! (seconds since the start): every presented frame in those times is read
//! back, made small on a thread of its own and compared with its neighbours,
//! block by block. Counted and logged:
//! - blips: blocks that one frame shows otherwise than the frames before and
//!   after it, which agree (a texture black, grey or another one for a frame);
//! - steps: blocks that change from one frame to the next and stay so, while
//!   most of the picture does not move;
//! - lone blocks: blocks found in neither neighbour, wherever the camera may
//!   have moved them, while the neighbours' blocks there are found in each
//!   other (a blip while the camera moves).
//!
//! `VICTORY_POP_FOLDER=<folder>`: the three pictures around a frame with
//! blips (at most 200 times) are saved there, 640 wide; with
//! `VICTORY_POP_ALL=1` every frame's is (diagnostics builds).
//!
//! `VICTORY_POP_WATCH=on` (every build, GL0KK's flicker watch): the whole
//! run, a few frames a second ([`RUN`] in a row of every
//! `VICTORY_POP_EVERY`, 30 unless given), on a thread of low priority; every
//! 5 seconds in which something blinked or popped, a warning ("picture
//! flicker in the last 5 s") says how much and where on the screen (top,
//! middle, bottom third), how the blinked blocks looked in their frame
//! against the frames around it (lighter, darker, as light, grey:
//! [`looked`]) and how many were found only while the camera moved. No
//! picture is kept.

use std::collections::VecDeque;
#[cfg(feature = "diagnostics")]
use std::path::PathBuf;
use std::sync::atomic::{AtomicU64, Ordering::Relaxed};
use std::sync::{Mutex, OnceLock, mpsc};

use windows::Win32::Graphics::Direct3D12::*;

/// A small picture: so many pixels wide and high.
const WIDE: usize = 640;
const HIGH: usize = 360;
/// Pixels per side of a block.
const BLOCK: usize = 16;
/// A block changed: so much in the mean of its pixels' largest channel change.
const CHANGED: f32 = 10.0;
/// A block stayed.
const STAYED: f32 = 4.0;

/// `10-20,30-40` as seconds.
fn parse(text: &str) -> Vec<(f64, f64)> {
    text.split(',')
        .filter_map(|part| {
            let (from, to) = part.trim().split_once('-')?;
            Some((from.trim().parse().ok()?, to.trim().parse().ok()?))
        })
        .collect()
}

fn asked() -> &'static [(f64, f64)] {
    static ASKED: OnceLock<Vec<(f64, f64)>> = OnceLock::new();
    ASKED.get_or_init(|| std::env::var("VICTORY_POP_WATCH").map(|v| parse(&v)).unwrap_or_default())
}

/// Frames watched in a row in sampling mode ([`sampling`]): three of them
/// are judged (each needs the one before and after it, and the one before
/// that for what moved).
const RUN: u64 = 6;

/// `VICTORY_POP_WATCH=on` (or `1`): the whole run, [`RUN`] frames in a row
/// of every `VICTORY_POP_EVERY` (30 unless given, at least `RUN`); `None`
/// otherwise.
fn sampling() -> Option<u64> {
    static EVERY: OnceLock<Option<u64>> = OnceLock::new();
    *EVERY.get_or_init(|| {
        let on = std::env::var("VICTORY_POP_WATCH").is_ok_and(|v| matches!(v.trim(), "on" | "1"));
        on.then(|| {
            std::env::var("VICTORY_POP_EVERY").ok().and_then(|v| v.trim().parse::<u64>().ok()).unwrap_or(30).max(RUN)
        })
    })
}

/// Whether frame `frame` is watched.
pub(crate) fn on(frame: u64) -> bool {
    if let Some(every) = sampling() {
        return frame % every < RUN;
    }
    let asked = asked();
    if asked.is_empty() {
        return false;
    }
    let now = crate::host::now_ms() as f64 / 1e3;
    asked.iter().any(|&(from, to)| now >= from && now < to)
}

/// Records a copy of `texture` (in the copy-source state) into a new
/// read-back buffer, and the buffer's footprint.
fn read_back(
    device: &ID3D12Device,
    list: &ID3D12GraphicsCommandList,
    texture: &ID3D12Resource,
) -> Option<(ID3D12Resource, D3D12_PLACED_SUBRESOURCE_FOOTPRINT)> {
    use windows::Win32::Graphics::Dxgi::Common::DXGI_SAMPLE_DESC;
    let mut footprint = D3D12_PLACED_SUBRESOURCE_FOOTPRINT::default();
    let mut total = 0;
    // SAFETY: a live texture; outputs for one subresource.
    unsafe {
        let desc = texture.GetDesc();
        device.GetCopyableFootprints(&desc, 0, 1, 0, Some(&mut footprint), None, None, Some(&mut total));
    }
    let heap = D3D12_HEAP_PROPERTIES { Type: D3D12_HEAP_TYPE_READBACK, ..Default::default() };
    let desc = D3D12_RESOURCE_DESC {
        Dimension: D3D12_RESOURCE_DIMENSION_BUFFER,
        Width: total,
        Height: 1,
        DepthOrArraySize: 1,
        MipLevels: 1,
        SampleDesc: DXGI_SAMPLE_DESC { Count: 1, Quality: 0 },
        Layout: D3D12_TEXTURE_LAYOUT_ROW_MAJOR,
        ..Default::default()
    };
    let mut buffer: Option<ID3D12Resource> = None;
    // SAFETY: plain creation; an open list; locations naming live resources.
    unsafe {
        device
            .CreateCommittedResource(&heap, D3D12_HEAP_FLAG_NONE, &desc, D3D12_RESOURCE_STATE_COPY_DEST, None, &mut buffer)
            .ok()?;
        let buffer = buffer?;
        let to = D3D12_TEXTURE_COPY_LOCATION {
            pResource: std::mem::transmute_copy(&buffer),
            Type: D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT,
            Anonymous: D3D12_TEXTURE_COPY_LOCATION_0 { PlacedFootprint: footprint },
        };
        let from = D3D12_TEXTURE_COPY_LOCATION {
            pResource: std::mem::transmute_copy(texture),
            Type: D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX,
            Anonymous: D3D12_TEXTURE_COPY_LOCATION_0 { SubresourceIndex: 0 },
        };
        list.CopyTextureRegion(&to, 0, 0, 0, &from, None);
        Some((buffer, footprint))
    }
}

/// A frame on its way back.
pub(crate) struct Taken {
    buffer: ID3D12Resource,
    footprint: D3D12_PLACED_SUBRESOURCE_FOOTPRINT,
}

struct Job {
    frame: u64,
    taken: Taken,
    /// The submission that copies it.
    flown: u64,
    ms: u64,
    causes: [u64; 4],
    phase: usize,
}

/// Read-back buffers not in use.
static FREE: Mutex<Vec<Taken>> = Mutex::new(Vec::new());
/// How far a block is looked for in a neighbour's picture, in pixels of half
/// the small picture's size, and the side of a block there.
const REACH: i32 = 14;
const HALF_BLOCK: usize = BLOCK / 2;

/// A small picture at half its size, as brightness and two colour differences.
fn half(rgb: &[u8]) -> Vec<[i16; 3]> {
    let (w, h) = (WIDE / 2, HIGH / 2);
    let mut out = Vec::with_capacity(w * h);
    for y in 0..h {
        for x in 0..w {
            let mut s = [0i16; 3];
            for (dx, dy) in [(0, 0), (1, 0), (0, 1), (1, 1)] {
                let at = ((y * 2 + dy) * WIDE + x * 2 + dx) * 3;
                for (s, v) in s.iter_mut().zip(&rgb[at..at + 3]) {
                    *s += i16::from(*v);
                }
            }
            out.push(s.map(|s| s / 4));
        }
    }
    out
}

/// Per block of `a`: how much it differs from the place in `b` that is most
/// like it, as [`differ`] says it.
fn moved(a: &[[i16; 3]], b: &[[i16; 3]]) -> Vec<f32> {
    let (w, h) = (WIDE / 2, HIGH / 2);
    let (across, down) = (WIDE / BLOCK, HIGH / BLOCK);
    let mut out = vec![f32::MAX; across * down];
    for (n, best) in out.iter_mut().enumerate() {
        let (bx, by) = (n % across * HALF_BLOCK, n / across * HALF_BLOCK);
        let mut least = u32::MAX;
        for dy in -REACH..=REACH {
            let y0 = by as i32 + dy;
            if y0 < 0 || y0 as usize + HALF_BLOCK > h {
                continue;
            }
            for dx in -REACH..=REACH {
                let x0 = bx as i32 + dx;
                if x0 < 0 || x0 as usize + HALF_BLOCK > w {
                    continue;
                }
                let mut sum = 0u32;
                for row in 0..HALF_BLOCK {
                    let ra = &a[(by + row) * w + bx..][..HALF_BLOCK];
                    let rb = &b[(y0 as usize + row) * w + x0 as usize..][..HALF_BLOCK];
                    sum += ra
                        .iter()
                        .zip(rb)
                        .map(|(p, q)| (0..3).map(|i| p[i].abs_diff(q[i])).max().unwrap_or(0) as u32)
                        .sum::<u32>();
                    if sum >= least {
                        break;
                    }
                }
                least = least.min(sum);
            }
        }
        *best = least as f32 / (HALF_BLOCK * HALF_BLOCK) as f32;
    }
    out
}

/// Blocks of `now` found in neither neighbour, where `before` is found in
/// `after`.
fn lone(before: &[[i16; 3]], now: &[[i16; 3]], after: &[[i16; 3]]) -> Vec<usize> {
    let (one, two) = (moved(now, before), moved(now, after));
    let both = moved(before, after);
    // A cut on either side is none.
    if one.iter().filter(|&&d| d > CHANGED).count() * 4 > one.len()
        || two.iter().filter(|&&d| d > CHANGED).count() * 4 > two.len()
    {
        return Vec::new();
    }
    (0..one.len()).filter(|&n| one[n] > CHANGED && two[n] > CHANGED && both[n] < CHANGED / 2.0).collect()
}

/// Frames on their way.
static WAITING: AtomicU64 = AtomicU64::new(0);

/// Records the read-back of `texture` (in the copy-source state), the
/// picture of frame `frame`.
pub(crate) fn take(
    device: &ID3D12Device,
    list: &ID3D12GraphicsCommandList,
    texture: &ID3D12Resource,
    frame: u64,
) -> Option<Taken> {
    if !on(frame) || WAITING.load(Relaxed) > 8 {
        return None;
    }
    let free = FREE.lock().unwrap_or_else(|e| e.into_inner()).pop();
    // (A buffer of another picture size is let go: the output's size changed.)
    // SAFETY: plain queries of live resources.
    let fits = |t: &Taken| unsafe {
        let desc = texture.GetDesc();
        (t.footprint.Footprint.Width, t.footprint.Footprint.Height, t.footprint.Footprint.Format)
            == (desc.Width as u32, desc.Height, desc.Format)
    };
    let Some(taken) = free.filter(fits) else {
        let (buffer, footprint) = read_back(device, list, texture)?;
        return Some(Taken { buffer, footprint });
    };
    let to = D3D12_TEXTURE_COPY_LOCATION {
        // SAFETY: a borrowed pointer the location never releases.
        pResource: unsafe { std::mem::transmute_copy(&taken.buffer) },
        Type: D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT,
        Anonymous: D3D12_TEXTURE_COPY_LOCATION_0 { PlacedFootprint: taken.footprint },
    };
    let from = D3D12_TEXTURE_COPY_LOCATION {
        // SAFETY: as above.
        pResource: unsafe { std::mem::transmute_copy(texture) },
        Type: D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX,
        Anonymous: D3D12_TEXTURE_COPY_LOCATION_0 { SubresourceIndex: 0 },
    };
    // SAFETY: an open list, live resources.
    unsafe { list.CopyTextureRegion(&to, 0, 0, 0, &from, None) };
    Some(taken)
}

/// The list with `taken` went to the card as submission `flown` (0: it has
/// run). `frame`: the frame it shows.
pub(crate) fn sent(taken: Taken, flown: u64, frame: u64) {
    static THREAD: OnceLock<Option<mpsc::Sender<Job>>> = OnceLock::new();
    let Some(to) = THREAD.get_or_init(|| {
        let (to, from) = mpsc::channel::<Job>();
        std::thread::Builder::new()
            .name("pop watch".into())
            .spawn(move || {
                // Below the title's threads and ours: it may fall behind
                // (frames are then left out, `WAITING`), they may not.
                // SAFETY: a plain call on this thread.
                unsafe {
                    use windows_sys::Win32::System::Threading::{GetCurrentThread, SetThreadPriority, THREAD_PRIORITY_LOWEST};
                    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_LOWEST);
                }
                watch(&from)
            })
            .ok()
            .map(|_| to)
    }) else {
        return;
    };
    WAITING.fetch_add(1, Relaxed);
    #[cfg(feature = "diagnostics")]
    let phase = usize::from(crate::ab::pick("VICTORY_KEEP_SHOWN").unwrap_or(false))
        + 2 * usize::from(crate::ab::pick("VICTORY_UPLOAD_AHEAD").unwrap_or(false));
    #[cfg(not(feature = "diagnostics"))]
    let phase = 0;
    let job = Job { frame, taken, flown, ms: crate::host::now_ms(), causes: crate::descriptor::host::pop_causes(), phase };
    let _ = to.send(job);
}

/// What was seen of the frames so far.
#[derive(Default)]
#[cfg_attr(not(feature = "diagnostics"), allow(dead_code))]
struct Seen {
    frames: u64,
    blips: u64,
    blip_frames: u64,
    steps: u64,
    still: u64,
    lone: u64,
    lone_frames: u64,
}

struct Picture {
    frame: u64,
    ms: u64,
    causes: [u64; 4],
    phase: usize,
    rgb: Vec<u8>,
    half: Vec<[i16; 3]>,
    /// Its green pixels and mean colour ([`green_pixels`]).
    greens: Greens,
    /// Per block: how much it differs from the frame before.
    changed: Vec<f32>,
    saved: bool,
}

/// Per block, the mean of the pixels' largest channel change.
fn differ(a: &[u8], b: &[u8]) -> Vec<f32> {
    let (across, down) = (WIDE / BLOCK, HIGH / BLOCK);
    let mut out = vec![0.0; across * down];
    for (n, sum) in out.iter_mut().enumerate() {
        let (bx, by) = (n % across * BLOCK, n / across * BLOCK);
        let mut total = 0u32;
        for y in by..by + BLOCK {
            let at = (y * WIDE + bx) * 3;
            let (ra, rb) = (&a[at..at + BLOCK * 3], &b[at..at + BLOCK * 3]);
            total += ra
                .chunks_exact(3)
                .zip(rb.chunks_exact(3))
                .map(|(p, q)| p.iter().zip(q).map(|(x, y)| u32::from(x.abs_diff(*y))).max().unwrap_or(0))
                .sum::<u32>();
        }
        *sum = total as f32 / (BLOCK * BLOCK) as f32;
    }
    out
}

/// The blips of `now` between `before` and `after`, and its steps (the frame
/// before `before` had `quiet` changes): numbers of blocks. `None` for the
/// steps if the picture moves.
#[cfg_attr(not(test), allow(dead_code))]
fn judge(before: &[u8], now: &[u8], after: &[u8], quiet: &[f32]) -> (usize, Option<usize>) {
    let (blips, steps) = judge_at(before, now, after, quiet);
    (blips.len(), steps)
}

/// [`judge`], with the blocks that blipped.
fn judge_at(before: &[u8], now: &[u8], after: &[u8], quiet: &[f32]) -> (Vec<usize>, Option<usize>) {
    let (one, two, across) = (differ(before, now), differ(now, after), differ(before, after));
    let blips = (0..one.len())
        .filter(|&n| one[n] > CHANGED && two[n] > CHANGED && across[n] < STAYED && across[n] * 3.0 < one[n])
        .collect();
    let still = one.iter().filter(|&&d| d < 3.0).count() * 10 >= one.len() * 7;
    let steps = still.then(|| {
        (0..one.len()).filter(|&n| one[n] > CHANGED && two[n] < STAYED && quiet.get(n).is_some_and(|&d| d < STAYED)).count()
    });
    (blips, steps)
}

/// Blocks by the third of the picture they are in: top, middle, bottom.
fn thirds(blocks: &[usize]) -> [u64; 3] {
    let (across, down) = (WIDE / BLOCK, HIGH / BLOCK);
    let mut out = [0u64; 3];
    for &n in blocks {
        out[((n / across) * 3 / down).min(2)] += 1;
    }
    out
}

/// The mean colour of block `n` of a small picture.
fn mean(rgb: &[u8], n: usize) -> [f32; 3] {
    let across = WIDE / BLOCK;
    let (bx, by) = (n % across * BLOCK, n / across * BLOCK);
    let mut sum = [0u32; 3];
    for y in by..by + BLOCK {
        let at = (y * WIDE + bx) * 3;
        for p in rgb[at..at + BLOCK * 3].chunks_exact(3) {
            for (s, v) in sum.iter_mut().zip(p) {
                *s += u32::from(*v);
            }
        }
    }
    sum.map(|s| s as f32 / (BLOCK * BLOCK) as f32)
}

/// How a block that blinked looked in its frame against the frames around it,
/// from the three mean colours: lighter or darker (`1`, `-1`; `0`: as light
/// as they are: other colours, or lighter and darker pixels alike), and
/// whether it was grey where they are coloured (a texture's gray stand-in on
/// leaves, say). Lighter is also an object gone before the sky for a frame;
/// darker, something dark there for a frame (a shadow, an object).
fn looked(before: [f32; 3], now: [f32; 3], after: [f32; 3]) -> (i8, bool) {
    let luma = |c: [f32; 3]| (2.0 * c[0] + 5.0 * c[1] + c[2]) / 8.0;
    let chroma = |c: [f32; 3]| c[0].max(c[1]).max(c[2]) - c[0].min(c[1]).min(c[2]);
    // The colour against the brightest channel.
    let saturation = |c: [f32; 3]| chroma(c) / c[0].max(c[1]).max(c[2]).max(1.0);
    let around = (luma(before) + luma(after)) / 2.0;
    let light = if luma(now) > around + 4.0 {
        1
    } else if luma(now) < around - 4.0 {
        -1
    } else {
        0
    };
    let coloured = chroma(before).min(chroma(after)) >= 12.0 && saturation(before).min(saturation(after)) >= 0.25;
    (light, coloured && saturation(now) < 0.12)
}

/// Whether a block's mean colour is the green of leaves and grass: green
/// above red and clearly above blue, by a few steps at least.
fn greenish(c: [f32; 3]) -> bool {
    c[1] >= c[0] * 1.05 && c[1] >= c[2] * 1.15 && c[1] - c[0].min(c[2]) >= 6.0
}

/// Whether a block that blinked was green in the frames around it and not in
/// its frame (leaves or grass gone for a frame), or the other way round
/// (green there for a frame): `(gone, came)`.
fn green_blinked(before: [f32; 3], now: [f32; 3], after: [f32; 3]) -> (bool, bool) {
    let around = greenish(before) && greenish(after);
    let neither = !greenish(before) && !greenish(after);
    (around && !greenish(now), neither && greenish(now))
}

/// What [`green_pixels`] counts of a small picture.
#[derive(Clone, Copy, Default)]
struct Greens {
    /// Pixels in the green of leaves and grass ([`greenish`], pixel by
    /// pixel). Leaves or grass gone for a frame lower it in that frame
    /// against the frames before and after, however small the pieces are: a
    /// block of 16x16 sees only what covers much of it. Dark leaves lie near
    /// its limits, so a picture a little darker or greyer lowers it too.
    green: u32,
    /// Pixels whose green is at least 38 % of their colour (red, green and
    /// blue summing to 24 or more): leaves however light the picture is, so
    /// a dip here is leaves gone, not a darker picture.
    hue: u32,
    /// The picture's mean red, green and blue, in tenths.
    mean: [u32; 3],
    /// Pixels green by hue (as [`Greens::hue`]) in each of 4x4 parts of the
    /// picture, rows of four from the top: one tree or patch of grass gone
    /// for a frame shows in its part, where the whole picture hardly moves.
    parts: [u32; 16],
}

fn green_pixels(rgb: &[u8]) -> Greens {
    let mut g = Greens::default();
    let mut sum = [0u64; 3];
    for (i, p) in rgb.chunks_exact(3).enumerate() {
        let (r, gr, b) = (u32::from(p[0]), u32::from(p[1]), u32::from(p[2]));
        sum[0] += u64::from(r);
        sum[1] += u64::from(gr);
        sum[2] += u64::from(b);
        if greenish([f32::from(p[0]), f32::from(p[1]), f32::from(p[2])]) {
            g.green += 1;
        }
        let all = r + gr + b;
        if all >= 24 && gr * 1000 >= 380 * all {
            g.hue += 1;
            let (x, y) = (i % WIDE, i / WIDE);
            g.parts[(y * 4 / HIGH).min(3) * 4 + (x * 4 / WIDE).min(3)] += 1;
        }
    }
    let n = (rgb.len() / 3).max(1) as u64;
    g.mean = sum.map(|s| (s * 10 / n) as u32);
    g
}

/// Logs one frame's green line: its green pixels, and how many of them were
/// gone for that frame (below the fewer of the frames around it) or there for
/// that frame only (above the more); the same by hue (leaves however light),
/// the mean colour (a dip in green with none by hue and a darker mean is the
/// whole picture darker for a frame, not leaves gone); and the part of the
/// picture ([`Greens::parts`]) that lost the most green by hue for that frame
/// alone, in thousandths of what the frames around it had there (they agree
/// within a tenth, 400 pixels at least): one tree or patch of grass gone.
fn green_line(before: &Picture, now: &Picture, after: &Picture) {
    let (gb, gn, ga) = (before.greens, now.greens, after.greens);
    let dip = gb.green.min(ga.green).saturating_sub(gn.green);
    let rise = gn.green.saturating_sub(gb.green.max(ga.green));
    let hue_dip = gb.hue.min(ga.hue).saturating_sub(gn.hue);
    let hue_rise = gn.hue.saturating_sub(gb.hue.max(ga.hue));
    let mut part = (0u32, 0usize, 0u32);
    for k in 0..16 {
        let (b, n, a) = (gb.parts[k], gn.parts[k], ga.parts[k]);
        let low = b.min(a);
        if low >= 400 && b.abs_diff(a) * 10 <= b.max(a) && n < low {
            let lost = (low - n) * 1000 / low;
            if lost > part.0 {
                part = (lost, k, low - n);
            }
        }
    }
    tracing::info!(
        "pop watch green: frame {} at {:.2} s: {} green pixels, dip {dip}, rise {rise}; by hue {}, dip {hue_dip}, rise {hue_rise}; mean rgb {}/{}/{}; part {} lost {} of 1000 ({} pixels)",
        now.frame,
        now.ms as f64 / 1e3,
        gn.green,
        gn.hue,
        gn.mean[0],
        gn.mean[1],
        gn.mean[2],
        part.1,
        part.0,
        part.2
    );
}

/// `VICTORY_POP_GREEN=1`: the watch counts green pixels only ([`green_line`]
/// for each frame, in both modes) and leaves out the blocks, the moved
/// blocks and the warnings: a few milliseconds a frame instead of tens, so it
/// keeps up with the frames (the full watch looked at about one in three:
/// a frame alone counts only with both its neighbours looked at too).
fn green_only() -> bool {
    static ON: OnceLock<bool> = OnceLock::new();
    *ON.get_or_init(|| {
        let on = std::env::var_os("VICTORY_POP_GREEN").is_some_and(|v| v == "1");
        if on {
            tracing::info!("the picture watch counts green pixels only, every frame it is given (VICTORY_POP_GREEN=1)");
        }
        on
    })
}

/// The kinds of blinked blocks counted ([`looked`]): lighter, darker, grey,
/// as light as before.
const LIGHTER: usize = 0;
const DARKER: usize = 1;
const GREYER: usize = 2;
const SAME_LIGHT: usize = 3;

/// What the flicker warning says of the last 5 seconds ([`watch`]), and the
/// slots given the gray stand-in (`neutral`) in the frames up to each frame
/// looked at, summed over the frames with blinking and the others: whether
/// blinking goes with the stand-in. The blinked blocks by how they looked
/// ([`looked`]: all of them, and those in the top third), and those found
/// only while the camera moved (`lone`, [`lone`]).
#[derive(Default)]
struct Lately {
    frames: u64,
    blink_frames: u64,
    blinks: u64,
    where_: [u64; 3],
    popped: u64,
    neutral_blinking: u64,
    neutral_other: u64,
    kinds: [u64; 4],
    top_kinds: [u64; 4],
    lone: u64,
}

/// `width * height` 8-bit RGBA (or BGRA) pixels made small.
fn small(rows: &[u8], width: usize, height: usize, pitch: usize, bgra: bool) -> Vec<u8> {
    let mut out = Vec::with_capacity(WIDE * HIGH * 3);
    for y in 0..HIGH {
        for x in 0..WIDE {
            let mut sum = [0u32; 3];
            for sy in 0..3 {
                for sx in 0..3 {
                    let px = ((x * 3 + sx) * 2 + 1) * width / (WIDE * 6);
                    let py = ((y * 3 + sy) * 2 + 1) * height / (HIGH * 6);
                    let p = &rows[py.min(height - 1) * pitch + px.min(width - 1) * 4..][..3];
                    for (s, v) in sum.iter_mut().zip(p) {
                        *s += u32::from(*v);
                    }
                }
            }
            let c = sum.map(|s| (s / 9) as u8);
            out.extend(if bgra { [c[2], c[1], c[0]] } else { c });
        }
    }
    out
}

#[cfg(feature = "diagnostics")]
fn folder() -> Option<&'static PathBuf> {
    static FOLDER: OnceLock<Option<PathBuf>> = OnceLock::new();
    FOLDER
        .get_or_init(|| {
            let folder = PathBuf::from(std::env::var_os("VICTORY_POP_FOLDER")?);
            std::fs::create_dir_all(&folder).ok()?;
            Some(folder)
        })
        .as_ref()
}

/// Saves `p` to `VICTORY_POP_FOLDER` (diagnostics builds; nothing is kept
/// otherwise).
fn save(p: &mut Picture) {
    if p.saved {
        return;
    }
    p.saved = true;
    #[cfg(feature = "diagnostics")]
    if let Some(folder) = folder() {
        let png = crate::capture::png(WIDE as u32, HIGH as u32, &p.rgb);
        let _ = std::fs::write(folder.join(format!("{:07}-f{}.png", p.ms, p.frame)), png);
    }
}

fn watch(from: &mpsc::Receiver<Job>) {
    let all = std::env::var_os("VICTORY_POP_ALL").is_some_and(|v| v == "1");
    let mut last: VecDeque<Picture> = VecDeque::new();
    let mut seen: [Seen; 4] = Default::default();
    let mut lately = Lately::default();
    let mut told = crate::host::now_ms();
    let mut sets = 0;
    while let Ok(job) = from.recv() {
        while crate::host::submissions().1 < job.flown {
            std::thread::sleep(std::time::Duration::from_millis(1));
        }
        let f = job.taken.footprint.Footprint;
        let (rgba, bgra) = (matches!(f.Format.0, 27..=29), matches!(f.Format.0, 87 | 90 | 91));
        let mut data = std::ptr::null_mut();
        // SAFETY: the copy has run; the mapping spans the footprint's rows.
        let rgb = unsafe {
            if !(rgba || bgra) || job.taken.buffer.Map(0, None, Some(&mut data)).is_err() {
                WAITING.fetch_sub(1, Relaxed);
                continue;
            }
            let rows = std::slice::from_raw_parts(data.cast::<u8>(), f.RowPitch as usize * f.Height as usize);
            let rgb = small(rows, f.Width as usize, f.Height as usize, f.RowPitch as usize, bgra);
            job.taken.buffer.Unmap(0, None);
            rgb
        };
        FREE.lock().unwrap_or_else(|e| e.into_inner()).push(job.taken);
        WAITING.fetch_sub(1, Relaxed);
        // Frames that follow each other only.
        if last.back().is_some_and(|p| p.frame + 1 != job.frame) {
            last.clear();
        }
        let (frame, ms, causes, phase) = (job.frame, job.ms, job.causes, job.phase);
        let greens = green_pixels(&rgb);
        // Green only (`VICTORY_POP_GREEN`): no blocks, no picture kept.
        if green_only() {
            let picture = Picture { frame, ms, causes, phase, rgb: Vec::new(), half: Vec::new(), greens, changed: Vec::new(), saved: false };
            last.push_back(picture);
            if last.len() > 3 {
                last.pop_front();
            }
            if let [before, now, after] = last.make_contiguous() {
                green_line(before, now, after);
            }
            continue;
        }
        let changed = last.back().map(|p| differ(&p.rgb, &rgb)).unwrap_or_default();
        let half = half(&rgb);
        last.push_back(Picture { frame, ms, causes, phase, rgb, half, greens, changed, saved: false });
        if all && let Some(p) = last.back_mut() {
            save(p);
        }
        if last.len() > 4 {
            last.pop_front();
        }
        if let [first, before, now, after] = last.make_contiguous() {
            let (blipped, steps) = judge_at(&before.rgb, &now.rgb, &after.rgb, &before.changed);
            let blips = blipped.len();
            let side = &mut seen[now.phase];
            side.frames += 1;
            side.blips += blips as u64;
            side.blip_frames += u64::from(blips > 0);
            side.still += u64::from(steps.is_some());
            side.steps += steps.unwrap_or(0) as u64;
            let lone = lone(&before.half, &now.half, &after.half);
            side.lone += lone.len() as u64;
            side.lone_frames += u64::from(!lone.is_empty());
            // (A lone block alone is often the camera's edge: two or more.)
            let lone_counts = lone.len() > 1;
            lately.frames += 1;
            lately.popped += steps.unwrap_or(0) as u64;
            // Slots given the gray stand-in since the picture before the one before.
            let neutral = now.causes[2].saturating_sub(first.causes[2]);
            if blips > 0 || lone_counts {
                lately.neutral_blinking += neutral;
            } else {
                lately.neutral_other += neutral;
            }
            // Blinked blocks that were leaves or grass gone for a frame, and
            // green there for a frame ([`green_blinked`]).
            let mut green = [0usize; 2];
            if blips > 0 || lone_counts {
                lately.blink_frames += 1;
                let mut at = blipped.clone();
                if lone_counts {
                    at.extend(lone.iter().copied().filter(|n| !blipped.contains(n)));
                }
                lately.blinks += at.len() as u64;
                for (sum, n) in lately.where_.iter_mut().zip(thirds(&at)) {
                    *sum += n;
                }
                lately.lone += (at.len() - blipped.len()) as u64;
                for &n in &at {
                    let (b, m, a) = (mean(&before.rgb, n), mean(&now.rgb, n), mean(&after.rgb, n));
                    let (gone, came) = green_blinked(b, m, a);
                    green[0] += usize::from(gone);
                    green[1] += usize::from(came);
                    let (light, grey) = looked(b, m, a);
                    let top = thirds(&[n])[0] > 0;
                    let mut count = |kind: usize| {
                        lately.kinds[kind] += 1;
                        if top {
                            lately.top_kinds[kind] += 1;
                        }
                    };
                    count(match light {
                        1 => LIGHTER,
                        -1 => DARKER,
                        _ => SAME_LIGHT,
                    });
                    if grey {
                        count(GREYER);
                    }
                }
            }
            // Each frame of the watched times: its green pixels, and how many
            // of them were gone for that frame (below the fewer of the frames
            // around it) or there for that frame only (above the more).
            // The same by hue (leaves however light), and the mean colour: a
            // dip in green with none by hue and a darker mean is the whole
            // picture darker for a frame, not leaves gone.
            if sampling().is_none() {
                green_line(before, now, after);
            }
            if sampling().is_none() && (blips > 0 || lone_counts || steps.is_some_and(|s| s > 0)) {
                let since: Vec<u64> = now.causes.iter().zip(&first.causes).map(|(a, b)| a.saturating_sub(*b)).collect();
                tracing::info!(
                    "pop watch: frame {} at {:.2} s: {blips} blips, {steps:?} steps, lone blocks {lone:?}; in the two frames before it [made null for another texture, kept, neutral, stale] {since:?}; green blocks gone {}, came {}",
                    now.frame,
                    now.ms as f64 / 1e3,
                    green[0],
                    green[1]
                );
            }
            if (blips > 0 || lone_counts || steps.is_some_and(|s| s > 2)) && sets < 200 {
                sets += 1;
                save(before);
                save(now);
                save(after);
            }
        }
        if crate::host::now_ms().saturating_sub(told) > 5000 {
            told = crate::host::now_ms();
            // What the player may have seen: blocks of the picture that were
            // otherwise for one frame (blinked), or changed and stayed while
            // the picture stood still (popped in), where on the screen.
            let l = std::mem::take(&mut lately);
            if l.blinks + l.popped > 0 {
                tracing::warn!(
                    frames_looked_at = l.frames,
                    blink_frames = l.blink_frames,
                    blinks = l.blinks,
                    top = l.where_[0],
                    middle = l.where_[1],
                    bottom = l.where_[2],
                    popped = l.popped,
                    neutral_per_blinking_frame = format_args!("{:.0}", l.neutral_blinking as f64 / l.blink_frames.max(1) as f64),
                    neutral_per_other_frame =
                        format_args!("{:.0}", l.neutral_other as f64 / l.frames.saturating_sub(l.blink_frames).max(1) as f64),
                    lighter = l.kinds[LIGHTER],
                    darker = l.kinds[DARKER],
                    same_light = l.kinds[SAME_LIGHT],
                    greyer = l.kinds[GREYER],
                    top_lighter = l.top_kinds[LIGHTER],
                    top_darker = l.top_kinds[DARKER],
                    top_greyer = l.top_kinds[GREYER],
                    while_moving = l.lone,
                    "picture flicker in the last 5 s"
                );
            }
            #[cfg(feature = "diagnostics")]
            for (n, s) in seen.iter().enumerate().filter(|(_, s)| s.frames > 0) {
                tracing::info!(
                    "pop watch, since the start, A/B VICTORY_KEEP_SHOWN {} VICTORY_UPLOAD_AHEAD {}: {} frames, blips in {} of them ({} blocks of 16x16), {} frames whose picture stood still with {} blocks stepped, lone blocks in {} frames ({} blocks)",
                    n & 1,
                    n >> 1,
                    s.frames,
                    s.blip_frames,
                    s.blips,
                    s.still,
                    s.steps,
                    s.lone_frames,
                    s.lone
                );
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn picture(color: u8) -> Vec<u8> {
        vec![color; WIDE * HIGH * 3]
    }

    fn patch(p: &mut [u8], bx: usize, by: usize, color: u8) {
        for y in by * BLOCK..(by + 1) * BLOCK {
            let at = (y * WIDE + bx * BLOCK) * 3;
            p[at..at + BLOCK * 3].fill(color);
        }
    }

    #[test]
    fn one_frame_otherwise_is_a_blip_and_a_lasting_change_a_step() {
        let (a, mut b) = (picture(100), picture(100));
        patch(&mut b, 3, 4, 0);
        let quiet = vec![0.0; (WIDE / BLOCK) * (HIGH / BLOCK)];
        assert_eq!(judge(&a, &b, &a, &quiet), (1, Some(0)));
        assert_eq!(judge(&a, &b, &b, &quiet), (0, Some(1)));
        assert_eq!(judge(&a, &a, &a, &quiet), (0, Some(0)));
        // All of it changes: a cut, no step.
        assert_eq!(judge(&a, &picture(0), &picture(0), &quiet), (0, None));
        // What moved just before is no step either.
        assert_eq!(judge(&a, &b, &b, &vec![9.0; quiet.len()]), (0, Some(0)));
    }

    #[test]
    fn a_block_one_frame_alone_shows_is_found_while_the_camera_moves() {
        // A picture of noise, moved by 6 pixels a frame.
        let at = |shift: usize| -> Vec<u8> {
            (0..HIGH)
                .flat_map(|y| (0..WIDE).map(move |x| ((x + shift) / 8 * 37 + y / 8 * 91) as u8))
                .flat_map(|v| [v, v.wrapping_mul(3), 255 - v])
                .collect()
        };
        let (a, mut b, c) = (at(0), at(8), at(16));
        assert!(lone(&half(&a), &half(&b), &half(&c)).is_empty());
        patch(&mut b, 20, 10, 128);
        assert_eq!(lone(&half(&a), &half(&b), &half(&c)), vec![10 * (WIDE / BLOCK) + 20]);
    }

    #[test]
    fn a_blinked_block_is_told_lighter_darker_or_grey() {
        let green = [60.0, 120.0, 40.0];
        // The sky where leaves were: lighter, and blue is no grey.
        assert_eq!(looked(green, [170.0, 200.0, 240.0], green), (1, false));
        // The same green darker (a shadow): darker, its colour kept.
        assert_eq!(looked(green, [20.0, 40.0, 15.0], green), (-1, false));
        // Grey as light as the leaves: grey only.
        assert_eq!(looked(green, [95.0, 95.0, 95.0], green), (0, true));
        // Other colours, as light: neither.
        assert_eq!(looked(green, [120.0, 100.0, 40.0], green), (0, false));
        // Between grey blocks no block is greyer.
        assert_eq!(looked([90.0; 3], [140.0; 3], [90.0; 3]), (1, false));
        // A block's mean colour.
        let mut p = picture(100);
        patch(&mut p, 2, 1, 200);
        let n = WIDE / BLOCK + 2;
        assert_eq!((mean(&p, n), mean(&p, n + 1)), ([200.0; 3], [100.0; 3]));
    }

    #[test]
    fn times_are_read_and_pictures_made_small() {
        assert_eq!(parse("10-20, 30.5-40"), vec![(10.0, 20.0), (30.5, 40.0)]);
        assert!(parse("x").is_empty());
        let rows: Vec<u8> = [1u8, 2, 3, 255].repeat(1280 * 720);
        let out = small(&rows, 1280, 720, 1280 * 4, true);
        assert_eq!((out.len(), &out[..3]), (WIDE * HIGH * 3, &[3u8, 2, 1][..]));
    }
}
