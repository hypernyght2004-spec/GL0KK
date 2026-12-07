//! Where the process's time goes: `VICTORY_PROFILE=<from>,<to>,<ms>,<file>`
//! samples the stacks of the busiest threads every `<ms>` milliseconds
//! between two times (seconds, as `VICTORY_STACKS`), and writes them counted
//! to `<file>` at the end (several of them, one after another, with `;`
//! between). A thread that waits is sampled like one that
//! runs: its top frame says which (`ntdll`'s system calls).
//!
//! The file: `thread <id> <start> <cpu ms> <samples> <name>`, then
//! `stack <thread> <phase> <count> <frame>;<frame>;...` (innermost first, as
//! `module+rva`), where the phase is what the caller's function says of the
//! frame at that moment.

use std::collections::HashMap;
use std::io::Write;
use std::time::{Duration, Instant};

use windows_sys::Win32::Foundation::{CloseHandle, FILETIME, HANDLE};
use windows_sys::Win32::System::Threading::{
    GetThreadTimes, OpenThread, THREAD_GET_CONTEXT, THREAD_QUERY_INFORMATION, THREAD_SUSPEND_RESUME,
};

use crate::crash::locate;
use crate::stacks::{frames_of, name_of, other_threads, start_of};

/// The threads sampled: those that ran most since they were last chosen.
const BUSIEST: usize = 28;
/// How often they are chosen anew.
const CHOOSE: Duration = Duration::from_secs(1);

/// What `VICTORY_PROFILE` says: from, to, every, the file.
fn asked(list: &str) -> Option<(Duration, Duration, Duration, String)> {
    let mut parts = list.splitn(4, ',');
    let mut seconds = || parts.next()?.trim().parse::<f64>().ok();
    let (from, to, ms) = (seconds()?, seconds()?, seconds()?);
    let of = |s: f64| Duration::try_from_secs_f64(s).ok();
    let file = parts.next()?.trim().to_string();
    Some((of(from)?, of(to)?, of(ms / 1000.0)?, file)).filter(|(a, b, ms, f)| a < b && !ms.is_zero() && !f.is_empty())
}

struct Thread {
    handle: HANDLE,
    start: String,
    name: String,
    /// Its processor time, 100 ns: at first, when last chosen, now.
    first: u64,
    last: u64,
    now: u64,
    samples: u64,
}

fn cpu(thread: HANDLE) -> u64 {
    // SAFETY: zeroed is a valid FILETIME, and the calls write them.
    let mut t: [FILETIME; 4] = unsafe { std::mem::zeroed() };
    let [a, b, c, d] = &mut t;
    // SAFETY: an open thread; the pointers are to the structures above.
    unsafe { GetThreadTimes(thread, a, b, c, d) };
    let of = |f: &FILETIME| u64::from(f.dwHighDateTime) << 32 | u64::from(f.dwLowDateTime);
    of(&t[2]) + of(&t[3])
}

/// Reads `VICTORY_PROFILE` and, if set, starts the thread that samples.
/// `phase` is asked at each round.
pub fn profile_on_schedule(phase: fn() -> u32) {
    let Ok(list) = std::env::var("VICTORY_PROFILE") else {
        return;
    };
    let start = Instant::now();
    let all: Vec<_> = list.split(';').filter_map(asked).collect();
    std::thread::spawn(move || {
        for one in all {
            profile(one, start, phase);
        }
    });
}

fn profile((from, to, every, file): (Duration, Duration, Duration, String), start: Instant, phase: fn() -> u32) {
    std::thread::sleep(from.saturating_sub(start.elapsed()));
    eprintln!("VIctory: the profile begins");
    let mut threads: HashMap<u32, Thread> = HashMap::new();
    let mut chosen: Vec<u32> = Vec::new();
    let mut counts: HashMap<(u32, u32, Vec<u64>), u64> = HashMap::new();
    let mut phases: HashMap<u32, u64> = HashMap::new();
    let mut choose_at = Instant::now();
    let mut rounds = 0u64;
    while start.elapsed() < to {
        let round = Instant::now();
        if round >= choose_at {
            choose_at = round + CHOOSE;
            choose(&mut threads, &mut chosen, BUSIEST);
        }
        let phase = phase();
        *phases.entry(phase).or_default() += 1;
        for id in &chosen {
            if let Some(t) = threads.get_mut(id) {
                let (frames, _) = frames_of(t.handle);
                t.samples += 1;
                if !frames.is_empty() {
                    *counts.entry((*id, phase, frames)).or_default() += 1;
                }
            }
        }
        rounds += 1;
        std::thread::sleep(every.saturating_sub(round.elapsed()));
    }
    choose(&mut threads, &mut chosen, BUSIEST);
    if let Err(e) = write(&file, &threads, &counts, &phases, rounds) {
        eprintln!("VIctory: the profile was not written: {e}");
    } else {
        eprintln!("VIctory: the profile is in {file}");
    }
}

/// The longest frame the long frames' profile keeps: longer ones are loading,
/// not hitches.
const SPIKE_LONGEST: Duration = Duration::from_secs(2);

/// Each thread's processor time when a long frame's sampling began.
type FirstCpu = Vec<(u32, u64)>;

/// A sample of the long frames' profile that took this long is kept as a
/// `slow <n> <thread> <ms into the frame> <ms> <stack>` line.
const SLOW_SAMPLE: Duration = Duration::from_millis(5);

/// Where the time goes in the title's long frames: `VICTORY_SPIKES=<ms>,<every
/// ms>,<file>` samples the stacks of all threads every `<every ms>` once a
/// frame has taken half of `<ms>`, keeps them when the frame took `<ms>` or
/// more (up to [`SPIKE_LONGEST`]), and writes `<file>` anew after each: the
/// format of `VICTORY_PROFILE`, the phase being the long frame's number and a
/// thread's processor time the one in the long frames, with lines `spike <n>
/// <at s> <frame ms> <sampled ms> <rounds>`, `cpu <n> <thread> <ms>` and
/// `slow ...` ([`SLOW_SAMPLE`]). `frames` counts the frames the title has begun.
pub fn spikes_on_schedule(frames: fn() -> u64) {
    let Ok(list) = std::env::var("VICTORY_SPIKES") else {
        return;
    };
    let parts: Vec<&str> = list.splitn(3, ',').map(str::trim).collect();
    let &[over, every, file] = parts.as_slice() else {
        return;
    };
    let ms = |s: &str| {
        let v = s.parse::<f64>().ok().filter(|v| *v > 0.0)?;
        Duration::try_from_secs_f64(v / 1000.0).ok()
    };
    let (Some(over), Some(every)) = (ms(over), ms(every)) else {
        return;
    };
    if file.is_empty() {
        return;
    }
    let file = file.to_string();
    std::thread::spawn(move || spikes(over, every, &file, frames));
}

fn spikes(over: Duration, every: Duration, file: &str, frames: fn() -> u64) {
    eprintln!("VIctory: frames of {} ms and longer are profiled", over.as_millis());
    let start = Instant::now();
    let poll = every.min(Duration::from_millis(2));
    let mut threads: HashMap<u32, Thread> = HashMap::new();
    let mut chosen: Vec<u32> = Vec::new();
    let mut counts: HashMap<(u32, u32, Vec<u64>), u64> = HashMap::new();
    let mut phases: HashMap<u32, u64> = HashMap::new();
    let mut lines: Vec<String> = Vec::new();
    let mut ran_in: HashMap<u32, u64> = HashMap::new();
    let mut taken: Vec<(u32, Vec<u64>)> = Vec::new();
    // The samples that took long ([`SLOW_SAMPLE`]): the thread, when (ms into the frame), how long, its stack.
    let mut slow: Vec<(u32, f64, f64, Vec<u64>)> = Vec::new();
    let (mut long, mut rounds_kept) = (0u32, 0u64);
    let (mut frame, mut began) = (frames(), Instant::now());
    // While a frame is long: since when it is sampled, its rounds, the
    // processor times then.
    let mut sampling: Option<(Instant, u64, FirstCpu)> = None;
    let mut next = Instant::now();
    loop {
        let now = Instant::now();
        let begun = frames();
        if begun != frame {
            let took = now - began;
            if let Some((since, rounds, first)) = sampling.take() {
                if took >= over && took <= SPIKE_LONGEST && rounds > 0 {
                    long += 1;
                    for (id, stack) in taken.drain(..) {
                        *counts.entry((id, long, stack)).or_default() += 1;
                    }
                    lines.push(format!(
                        "spike {long} {:.2} {:.1} {:.1} {rounds}",
                        (began - start).as_secs_f64(),
                        took.as_secs_f64() * 1000.0,
                        (now - since).as_secs_f64() * 1000.0
                    ));
                    for (id, at) in first {
                        if let Some(t) = threads.get(&id) {
                            let ran = cpu(t.handle).saturating_sub(at);
                            *ran_in.entry(id).or_default() += ran;
                            if ran >= 20_000 {
                                lines.push(format!("cpu {long} {id} {}", ran / 10_000));
                            }
                        }
                    }
                    for (id, at, ms, stack) in slow.drain(..) {
                        let names: Vec<String> = stack.iter().map(|f| locate(*f as usize)).collect();
                        lines.push(format!("slow {long} {id} {at:.1} {ms:.1} {}", names.join(";")));
                    }
                    phases.insert(long, rounds);
                    rounds_kept += rounds;
                    eprintln!("VIctory: a frame of {:.0} ms profiled ({long})", took.as_secs_f64() * 1000.0);
                    if let Err(e) = write_spikes(file, &threads, &counts, &phases, rounds_kept, &lines, &ran_in) {
                        eprintln!("VIctory: the long frames' profile was not written: {e}");
                    }
                }
                taken.clear();
                slow.clear();
            }
            frame = begun;
            began = now;
        } else if sampling.is_none() && now - began >= over / 2 && now - began < SPIKE_LONGEST {
            choose(&mut threads, &mut chosen, usize::MAX);
            let first: FirstCpu = chosen.iter().filter_map(|id| threads.get(id).map(|t| (*id, cpu(t.handle)))).collect();
            sampling = Some((now, 0, first));
            next = now;
        }
        if let Some((_, rounds, _)) = sampling.as_mut() {
            if now >= next && now - began < SPIKE_LONGEST {
                next = now + every;
                for id in &chosen {
                    if let Some(t) = threads.get_mut(id) {
                        let asked = Instant::now();
                        let (stack, _) = frames_of(t.handle);
                        // A thread whose stack took long to read was in the system where its context cannot
                        // be read (a lock of the system's taken or waited for): which, and where it came out.
                        let took = asked.elapsed();
                        if took >= SLOW_SAMPLE {
                            slow.push((*id, (asked - began).as_secs_f64() * 1000.0, took.as_secs_f64() * 1000.0, stack.clone()));
                        }
                        t.samples += 1;
                        if !stack.is_empty() {
                            taken.push((*id, stack));
                        }
                    }
                }
                *rounds += 1;
            }
        }
        std::thread::sleep(poll);
    }
}

/// [`write`] for the long frames' profile, whose threads stay open.
fn write_spikes(
    file: &str,
    threads: &HashMap<u32, Thread>,
    counts: &HashMap<(u32, u32, Vec<u64>), u64>,
    phases: &HashMap<u32, u64>,
    rounds: u64,
    lines: &[String],
    ran_in: &HashMap<u32, u64>,
) -> std::io::Result<()> {
    let mut out = std::io::BufWriter::new(std::fs::File::create(file)?);
    writeln!(out, "rounds {rounds}")?;
    for (phase, n) in phases {
        writeln!(out, "phase {phase} {n}")?;
    }
    for line in lines {
        writeln!(out, "{line}")?;
    }
    for (id, t) in threads {
        let ran = ran_in.get(id).copied().unwrap_or(0) / 10_000;
        writeln!(out, "thread {id} {} {ran} {} {}", t.start, t.samples, t.name)?;
    }
    let mut names: HashMap<u64, String> = HashMap::new();
    for ((id, phase, frames), n) in counts {
        write!(out, "stack {id} {phase} {n} ")?;
        for f in frames {
            let name = names.entry(*f).or_insert_with(|| locate(*f as usize));
            write!(out, "{name};")?;
        }
        writeln!(out)?;
    }
    out.flush()
}

/// Opens the threads that are new, and chooses the ones to sample.
fn choose(threads: &mut HashMap<u32, Thread>, chosen: &mut Vec<u32>, busiest: usize) {
    for id in other_threads() {
        threads.entry(id).or_insert_with(|| {
            // SAFETY: opens a thread of our own process; kept open for the
            // profile's life, so the id stays its own.
            let handle =
                unsafe { OpenThread(THREAD_SUSPEND_RESUME | THREAD_GET_CONTEXT | THREAD_QUERY_INFORMATION, 0, id) };
            let first = if handle.is_null() { 0 } else { cpu(handle) };
            Thread {
                handle,
                start: if handle.is_null() { String::new() } else { locate(start_of(handle)) },
                name: if handle.is_null() { String::new() } else { name_of(handle) },
                first,
                last: first,
                now: first,
                samples: 0,
            }
        });
    }
    let mut ran: Vec<(u64, u32)> = Vec::new();
    for (&id, t) in threads.iter_mut().filter(|(_, t)| !t.handle.is_null()) {
        t.now = cpu(t.handle);
        ran.push((t.now - t.last, id));
        t.last = t.now;
    }
    ran.sort_unstable_by(|a, b| b.cmp(a));
    *chosen = ran.into_iter().take(busiest).map(|(_, id)| id).collect();
}

fn write(
    file: &str,
    threads: &HashMap<u32, Thread>,
    counts: &HashMap<(u32, u32, Vec<u64>), u64>,
    phases: &HashMap<u32, u64>,
    rounds: u64,
) -> std::io::Result<()> {
    let mut out = std::io::BufWriter::new(std::fs::File::create(file)?);
    writeln!(out, "rounds {rounds}")?;
    for (phase, n) in phases {
        writeln!(out, "phase {phase} {n}")?;
    }
    let mut names: HashMap<u64, String> = HashMap::new();
    for (id, t) in threads {
        writeln!(out, "thread {id} {} {} {} {}", t.start, (t.now - t.first) / 10_000, t.samples, t.name)?;
        if !t.handle.is_null() {
            // SAFETY: opened by `choose`.
            unsafe { CloseHandle(t.handle) };
        }
    }
    for ((id, phase, frames), n) in counts {
        write!(out, "stack {id} {phase} {n} ")?;
        for f in frames {
            let name = names.entry(*f).or_insert_with(|| locate(*f as usize));
            write!(out, "{name};")?;
        }
        writeln!(out)?;
    }
    out.flush()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn what_is_asked_is_read_whole_or_not_at_all() {
        assert_eq!(
            asked("150, 160.5,5,D:\\a b,c.txt"),
            Some((
                Duration::from_secs(150),
                Duration::from_millis(160_500),
                Duration::from_millis(5),
                "D:\\a b,c.txt".to_string()
            ))
        );
        assert_eq!(asked("150,160,5"), None);
        assert_eq!(asked("160,150,5,x"), None);
        assert_eq!(asked("a,160,5,x"), None);
        assert_eq!(asked("-1,160,5,x"), None);
        assert_eq!(asked("1,160,0,x"), None);
    }
}
