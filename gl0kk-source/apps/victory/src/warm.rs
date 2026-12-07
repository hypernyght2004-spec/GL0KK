//! `victory warm`: host pipelines made ahead of a run (`known_pipelines`), in
//! processes of their own: a compiler that crashes or hangs costs one pipeline.
//!
//! A pipeline whose process the compiler ends, made alone, is made once more
//! with each of [`TRIES`] in place of the run's clean-up passes and forms.
//! The first the compiler makes is noted for its shaders
//! (`shader-variants.txt`): the runs and later warm-ups translate them so.
//! Only a pipeline none of them makes is listed in `warm-bad.txt` and left out
//! of runs.

use std::collections::{HashMap, HashSet};
use std::io::{BufRead, BufReader, Write};
use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};
use std::sync::Mutex;
use std::sync::atomic::{AtomicBool, AtomicUsize, Ordering};
use std::time::{Duration, Instant};

use anyhow::{Context, Result};
use victory_hle::known_pipelines as known;

/// Pipelines a process makes before another takes its place: the compiler's
/// and the translations' memory goes with it.
const AT_ONCE: usize = 40;
/// A pipeline that takes longer is taken for one the compiler hangs on.
const LONGEST: Duration = Duration::from_secs(180);

/// As the runs count one that takes long.
const SLOW_MS: f64 = 1000.0;

/// Clean-up passes and forms (`VICTORY_SHADER_OPT`'s bits) a pipeline is
/// tried with, in this order, once its process ended with the run's: without
/// the pass that gives one value one instruction (AMD's compiler made 66 of
/// 70 compute pipelines it crashed on so, 2026-12-01); the usual passes with a
/// raw view's size asked through a handle of its own (128: it made the other
/// 4 so); both; without the pass that reads a place once within a block too;
/// dead code and first lanes alone.
const TRIES: [u32; 5] = [59, 191, 187, 43, 33];

fn folder() -> Result<PathBuf> {
    let cfg = victory_core::Config::load()?;
    Ok(cfg.cache_subdir("shaders")?.with_file_name("pipelines"))
}

pub fn run(jobs: Option<usize>, limit: Option<usize>, again: bool, used: bool, these: Option<String>) -> Result<()> {
    let dir = folder()?;
    if let Some(these) = these {
        return make(&dir, &these);
    }
    let began = Instant::now();
    victory_hle::known_pipelines::use_translations(dir.with_file_name("shaders"));
    let fingerprint = known::fingerprint();
    let done_file = dir.join("warm-done.txt");
    // (A warm-up of another form of the translations, e.g. hardware ray
    // tracing, keeps what ended its processes in that form's own list.)
    let bad_file = known::warm_bad_file(&dir);
    if let Some(form) = known::form() {
        println!("translations of the form {form}: its own lists of variants and of pipelines left out");
    }
    let keys = known::keys(&dir);
    let shaders = known::shaders(&dir);
    // The shaders translated with other passes; the warm-up adds to them.
    let variants = Mutex::new(known::variants(&dir));
    let listed = std::fs::read_to_string(&done_file).unwrap_or_default();
    // (Those made under this fingerprint, with the passes they were made with.)
    let mut done: HashSet<(&str, &str)> = HashSet::new();
    for line in listed.lines() {
        if let Some((of, key)) = line.split_once(' ')
            && of.starts_with(fingerprint.as_str())
        {
            done.insert((of, key));
        }
    }
    let made_under =
        |n: usize, tried: Option<u32>| under(&fingerprint, shaders.get(n).map(Vec::as_slice), &lock(&variants), tried);
    let bad = known::warm_bad(&dir);
    let bad: HashSet<&str> = bad.lines().filter_map(|l| l.split(' ').next()).collect();
    let early = std::fs::read_to_string(dir.join("early-pipelines.txt")).unwrap_or_default();
    let early: HashSet<&str> = early.lines().collect();
    // Those earlier runs drew with first, the others in no order (by key).
    let mut all: Vec<usize> = (0..keys.len())
        .filter(|&n| {
            let key = keys[n].as_str();
            (again || !done.contains(&(made_under(n, None).as_str(), key)))
                && !bad.contains(key)
                && (!used || early.contains(key))
        })
        .collect();
    all.sort_by_key(|&n| (!early.contains(keys[n].as_str()), &keys[n]));
    all.truncate(limit.unwrap_or(usize::MAX));
    let cores = std::thread::available_parallelism().map_or(4, |n| n.get());
    let jobs = jobs.unwrap_or(cores * 2 / 3).max(1);
    println!(
        "{} pipelines known, {} made before ({fingerprint}), {} bad; {} to make, {jobs} processes",
        keys.len(),
        done.len(),
        bad.len(),
        all.len()
    );
    let chunks: Vec<&[usize]> = all.chunks(AT_ONCE).collect();
    let next = AtomicUsize::new(0);
    // Times, without a host pipeline, crashed with every try, made with other passes.
    let state = Mutex::new((Vec::<f64>::new(), 0usize, 0usize, 0usize));
    let done_out = Mutex::new(std::fs::OpenOptions::new().create(true).append(true).open(&done_file)?);
    // (Read back by the runs: these are made beside the others, not before.)
    let slow_out = Mutex::new(std::fs::OpenOptions::new().create(true).append(true).open(known::slow_file(&dir))?);
    let bad_out = Mutex::new(std::fs::OpenOptions::new().create(true).append(true).open(&bad_file)?);
    std::thread::scope(|s| {
        for _ in 0..jobs.min(chunks.len()) {
            s.spawn(|| {
                // What a pipeline made tells (`tried`: with those passes for all its shaders).
                let made_one = |n: usize, ms: f64, there: bool, tried: Option<u32>| {
                    if ms >= SLOW_MS {
                        let _ = writeln!(lock(&slow_out), "\n{} {ms:.0}", keys[n]);
                    }
                    let mut state = lock(&state);
                    state.0.push(ms);
                    state.1 += usize::from(!there);
                    let count = state.0.len();
                    if count.is_multiple_of(1000) {
                        println!("{count} of {}, {:.0} s", all.len(), began.elapsed().as_secs_f64());
                    }
                    drop(state);
                    let _ = writeln!(lock(&done_out), "{} {}", made_under(n, tried), keys[n]);
                };
                while let Some(&chunk) = chunks.get(next.fetch_add(1, Ordering::Relaxed)) {
                    let mut rest = chunk;
                    while !rest.is_empty() {
                        let (made, ended) = child(rest, None, |n, ms, there| made_one(n, ms, there, None));
                        rest = &rest[made.min(rest.len())..];
                        match (ended, rest.split_first()) {
                            (Some(why), Some((&n, after))) => {
                                // The one it was at, made again alone: a driver that goes on
                                // compiling beside the call can end the process at a later
                                // pipeline than the one it crashed on (AMD's put three graphics
                                // pipelines on the list that way, each made alone at once,
                                // 2026-12-01), and the list leaves its pipelines out of runs.
                                match child(&[n], None, |n, ms, there| made_one(n, ms, there, None)) {
                                    (_, Some(alone)) => {
                                        // Then with other clean-up passes (not after a hang: each
                                        // try could cost as long again).
                                        let usual = victory_shader::emit::configured_shader_opt();
                                        let fixed = TRIES
                                            .into_iter()
                                            .filter(|&passes| passes != usual && !alone.hung)
                                            .find(|&passes| {
                                                let mut there = false;
                                                let (_, ended) = child(&[n], Some(passes), |n, ms, got| {
                                                    there = got;
                                                    made_one(n, ms, got, Some(passes));
                                                });
                                                ended.is_none() && there
                                            });
                                        let hashes = shaders.get(n).cloned().unwrap_or_default();
                                        let noted = fixed.filter(|_| !hashes.is_empty()).map(|passes| {
                                            // (Under the lock: the file and the table stay alike.)
                                            let mut table = lock(&variants);
                                            let why = format!("pipeline {} ended the warm-up's process ({})", keys[n], alone.why);
                                            let written = known::note_variants(&dir, &hashes, passes, &why);
                                            if written.is_ok() {
                                                table.extend(hashes.iter().map(|h| (h.clone(), passes)));
                                            }
                                            (passes, written)
                                        });
                                        match noted {
                                            Some((passes, Ok(()))) => {
                                                println!(
                                                    "pipeline {n} {}: {}; made with clean-up passes {passes} (shader-variants.txt: {})",
                                                    keys[n],
                                                    alone.why,
                                                    hashes.join(", ")
                                                );
                                                lock(&state).3 += 1;
                                            }
                                            other => {
                                                if let Some((_, Err(e))) = other {
                                                    println!("pipeline {n} {}: shader-variants.txt not written: {e}", keys[n]);
                                                }
                                                println!("pipeline {n} {}: {}", keys[n], alone.why);
                                                let _ = writeln!(lock(&bad_out), "{} {}", keys[n], alone.why);
                                                lock(&state).2 += 1;
                                            }
                                        }
                                    }
                                    (_, None) => println!("pipeline {n} {}: {} beside others; made alone", keys[n], why.why),
                                }
                                rest = after;
                            }
                            _ => break,
                        }
                    }
                }
            });
        }
    });
    let (mut times, refused, crashed, varied) = state.into_inner().unwrap_or_else(|e| e.into_inner());
    times.sort_by(f64::total_cmp);
    let at = |q: f64| times.get((times.len() as f64 * q) as usize).copied().unwrap_or(0.0);
    println!(
        "{} made in {:.0} s ({refused} have no host pipeline, {crashed} ended their process, {varied} made with other clean-up passes); ms each: median {:.1}, p90 {:.1}, p99 {:.1}, most {:.0}, sum {:.0} s",
        times.len(),
        began.elapsed().as_secs_f64(),
        at(0.5),
        at(0.9),
        at(0.99),
        times.last().copied().unwrap_or(0.0),
        times.iter().sum::<f64>() / 1e3
    );
    Ok(())
}

fn lock<T>(m: &Mutex<T>) -> std::sync::MutexGuard<'_, T> {
    m.lock().unwrap_or_else(|e| e.into_inner())
}

/// The fingerprint a pipeline of `shaders` is made under: the run's, and
/// the passes of those translated with others (`variants`, or `tried` for
/// all of them), e.g. `<fingerprint>+-.59` for a pixel program's.
fn under(fingerprint: &str, shaders: Option<&[String]>, variants: &HashMap<String, u32>, tried: Option<u32>) -> String {
    let passes: Vec<Option<u32>> =
        shaders.into_iter().flatten().map(|h| tried.or_else(|| variants.get(h).copied())).collect();
    if passes.iter().all(Option::is_none) {
        return fingerprint.to_owned();
    }
    let each: Vec<String> = passes.iter().map(|p| p.map_or_else(|| "-".to_owned(), |p| p.to_string())).collect();
    format!("{fingerprint}+{}", each.join("."))
}

/// How a process ended, if not well.
struct Ended {
    why: String,
    /// It made nothing for [`LONGEST`] and was ended.
    hung: bool,
}

/// Has a process make `these` (with the clean-up passes `tried` for every
/// shader, if some); how many it made, and how it ended if not well.
fn child(these: &[usize], tried: Option<u32>, mut each: impl FnMut(usize, f64, bool)) -> (usize, Option<Ended>) {
    let list: Vec<String> = these.iter().map(usize::to_string).collect();
    let spawned = std::env::current_exe().and_then(|exe| {
        use std::os::windows::process::CommandExt;
        const IDLE_PRIORITY_CLASS: u32 = 0x40;
        let mut command = Command::new(exe);
        command
            .args(["warm", "--these", &list.join(",")])
            .stdin(Stdio::null())
            .stdout(Stdio::piped())
            .stderr(Stdio::null())
            .creation_flags(IDLE_PRIORITY_CLASS);
        if let Some(passes) = tried {
            command.env("VICTORY_SHADER_OPT_TRY", passes.to_string());
        }
        command.spawn()
    });
    let Ok(mut process) = spawned else { return (these.len(), None) };
    let Some(out) = process.stdout.take() else { return (these.len(), None) };
    let process = Mutex::new(process);
    let (heard, over) = (Mutex::new(Instant::now()), AtomicBool::new(false));
    let hung = AtomicBool::new(false);
    let mut made = 0;
    std::thread::scope(|s| {
        let watchdog = s.spawn(|| {
            loop {
                std::thread::park_timeout(Duration::from_millis(500));
                if over.load(Ordering::Acquire) {
                    return;
                }
                if lock(&heard).elapsed() > LONGEST {
                    hung.store(true, Ordering::Relaxed);
                    let _ = lock(&process).kill();
                    return;
                }
            }
        });
        for line in BufReader::new(out).lines().map_while(Result::ok) {
            *lock(&heard) = Instant::now();
            let mut words = line.split(' ');
            if words.next() == Some("made")
                && let (Some(n), Some(ms), Some(there)) = (words.next(), words.next(), words.next())
                && let (Ok(n), Ok(ms)) = (n.parse(), ms.parse())
            {
                made += 1;
                each(n, ms, there == "1");
            }
        }
        over.store(true, Ordering::Release);
        watchdog.thread().unpark();
    });
    let status = lock(&process).wait();
    let well = status.as_ref().is_ok_and(|s| s.success());
    if well {
        return (these.len(), None);
    }
    let hung = hung.load(Ordering::Relaxed);
    let why = if hung {
        format!("hung for {} s", LONGEST.as_secs())
    } else {
        status.map_or_else(|e| e.to_string(), |s| format!("{s}"))
    };
    (made, Some(Ended { why, hung }))
}

/// What such a process does.
fn make(dir: &Path, these: &str) -> Result<()> {
    let these: Vec<usize> = these.split(',').map(|n| n.parse().context("--these")).collect::<Result<_>>()?;
    let cfg = victory_core::Config::load()?;
    victory_hle::known_pipelines::use_translations(cfg.cache_subdir("shaders")?);
    let mut out = std::io::stdout();
    known::make(dir, &these, |n, came| {
        let told = match came {
            None => writeln!(out, "at {n}"),
            Some((ms, there)) => writeln!(out, "made {n} {ms:.2} {}", u8::from(there)),
        };
        if told.and_then(|()| out.flush()).is_err() {
            // Whoever asked is gone.
            std::process::exit(1);
        }
    });
    // Without what a run's end does (nothing to save, the host's threads).
    let _ = out.flush();
    std::process::exit(0)
}
