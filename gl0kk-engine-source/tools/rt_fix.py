#!/usr/bin/env python3
# rt_fix.py <checkout> (2026-12-07, the owner 15:22: "Raytracing abschalten, aber trotzdem schoenes Licht", first step):
# GL0KK_RAY_TRACING=off (or 0) leaves the title's ray-tracing structures unbuilt, as the engine does on a card without
# ray tracing (apps/larp run.rs bvh_builder: the builder's imports not hooked; larp_gpu::bvh: then nothing builds the
# title's structures, its programs get no structure, its rays find nothing). For measuring what ray tracing costs and
# seeing the light without it; the light then needs a stand-in (GL0KK's Classic renderer has one, ambient.rs), which is
# not part of this. Unset: everything as before. The anchor must match exactly once.
# Second part (15:45, a test; only with --report, 16:10: not in GL0KK 1.4.6's engines): GL0KK_SETTINGS_REPORT=1 prints
# the title's own value of every option of the settings file (crates/larp-hle/src/settings.rs applying: the levels the
# console's profile chose, e.g. its global illumination and ray-traced shadows), at the first apply and whenever they
# change, at most 6 times. Unset: nothing printed.
#   rt_fix.py <checkout> [--report]
import os, sys
ROOT = sys.argv[1]
REPORT = '--report' in sys.argv[2:]

def patch(rel, old_lines, new_lines, before):
    """new_lines put in after (before=False) or before (before=True) the anchor old_lines, which must be there once."""
    path = os.path.join(ROOT, *rel.split('/'))
    with open(path, encoding='utf-8', newline='') as f:
        s = f.read()
    nl = '\r\n' if '\r\n' in s else '\n'
    old = nl.join(old_lines) + nl
    add = nl.join(new_lines) + nl
    if s.count(old) != 1:
        sys.exit('rt_fix: %s: Anker %d-mal gefunden, erwartet 1' % (rel, s.count(old)))
    with open(path, 'w', encoding='utf-8', newline='') as f:
        f.write(s.replace(old, add + old if before else old + add))

patch('apps/larp/src/run.rs',
      ['fn bvh_builder(image: &larp_loader::LoadedImage, hash: &str) -> Result<()> {',
       '    use larp_hle::bvh;'],
      ['    // GL0KK (2026-12-07): GL0KK_RAY_TRACING=off leaves the title\'s structures unbuilt, as on a card without ray',
       '    // tracing: its rays find nothing (rt_fix.py).',
       '    if std::env::var("GL0KK_RAY_TRACING").is_ok_and(|v| matches!(v.trim(), "off" | "0")) {',
       '        tracing::info!("ray tracing off (GL0KK_RAY_TRACING): the title\'s structures are not built, its rays find nothing");',
       '        return Ok(());',
       '    }'], before=False)
print('rt_fix: run.rs bvh_builder: GL0KK_RAY_TRACING=off')
if not REPORT:
    sys.exit(0)

patch('crates/larp-hle/src/settings.rs',
      ['    if first {',
       '        println!(',
       '            "settings       the title\'s first settings apply: {}",'],
      ['    // GL0KK (2026-12-07, rt_fix.py, a test): GL0KK_SETTINGS_REPORT=1 prints the title\'s own value of every option',
       '    // (the levels its console profile chose), at the first apply and whenever they change, at most 6 times.',
       '    if std::env::var_os("GL0KK_SETTINGS_REPORT").is_some() {',
       '        static REPORTED: Mutex<(String, u32)> = Mutex::new((String::new(), 0));',
       '        let all = s',
       '            .opts',
       '            .iter()',
       '            .filter_map(|o| o.title.map(|t| format!("{} {}", o.def.key, o.number(t))))',
       '            .collect::<Vec<_>>()',
       '            .join(", ");',
       '        let mut last = REPORTED.lock().unwrap_or_else(|e| e.into_inner());',
       '        if last.0 != all && last.1 < 6 {',
       '            last.1 += 1;',
       '            println!("settings       the title\'s values ({}): {}", last.1, all);',
       '            last.0 = all;',
       '        }',
       '    }'], before=True)
print('rt_fix: settings.rs applying: GL0KK_SETTINGS_REPORT=1')
