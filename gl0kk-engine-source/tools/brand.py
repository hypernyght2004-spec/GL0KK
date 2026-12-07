#!/usr/bin/env python3
# brand.py <checkout>: GL0KK's names on the engine's user-visible surface, applied to a fresh checkout of the
# upstream engine source (GPL-3.0-or-later; its authors stay credited in the source and in the licence file).
# the owner 2026-12-06 11:58: the upstream name nowhere a player sees it (exe, window, menus, overlay, logs,
# crash texts, NVIDIA profile, folders); inner names (crates, module paths, thread names) stay, so that the
# daily upstream updates merge without conflicts. Every rule says how often it must match: a rule that no longer
# matches stops the script (the upstream changed there); then start again from a fresh checkout. Once per checkout.
import os, re, sys, json

ROOT = sys.argv[1]
EXE = 'GL0KK-Engine'
changed = {}

def rd(p):
    with open(os.path.join(ROOT, p), encoding='utf-8', newline='') as f: return f.read()
def wr(p, s):
    with open(os.path.join(ROOT, p), 'w', encoding='utf-8', newline='') as f: f.write(s)
    changed[p] = changed.get(p, 0) + 1

def sub(path, old, new, count=1, gone_ok=False):
    # gone_ok: the upstream (v1.1.11, 6 December 2026) took the text out; then nothing is to be done there.
    s = rd(path)
    nl = '\r\n' if '\r\n' in s else '\n'  # a Windows checkout has CRLF
    old, new = old.replace('\n', nl), new.replace('\n', nl)
    n = s.count(old)
    if n == 0 and gone_ok:
        print('brand: %s: "%s" not there any more (upstream), nothing to do' % (path, old))
        return
    if count is not None and n != count:  # None: as often as it is there
        sys.exit('brand: %s: "%s" found %d times, expected %d' % (path, old, n, count))
    wr(path, s.replace(old, new))

def files(top, ext):
    for d, dirs, fs in os.walk(os.path.join(ROOT, top)):
        dirs[:] = [x for x in dirs if x not in ('target', '.git')]
        for f in fs:
            if f.endswith(ext):
                yield os.path.relpath(os.path.join(d, f), ROOT)

# 1. The executable's name (the package stays "larp": cargo build -p larp).
toml = 'apps/larp/Cargo.toml'
s = rd(toml)
if '[[bin]]' in s or 'autobins' in s:
    sys.exit('brand: %s already has bin targets' % toml)
nl = '\r\n' if '\r\n' in s else '\n'
if s.count('name = "larp"' + nl) != 1:
    sys.exit('brand: %s: the package name line not found once' % toml)
s = s.replace('name = "larp"' + nl, 'name = "larp"' + nl + 'autobins = false' + nl, 1)
s = s.rstrip('\r\n') + nl + nl + '[[bin]]' + nl + 'name = "%s"' % EXE + nl + 'path = "src/main.rs"' + nl
wr(toml, s)

# 2. Everywhere in the Rust source and the translations: the switches' prefix and the executable's file name.
TOKEN = re.compile(r'\bLARP_')
for p in list(files('apps', '.rs')) + list(files('crates', '.rs')) + list(files('locales', '.json')):
    s = rd(p)
    t = TOKEN.sub('GL0KK_', s).replace('larp.exe', EXE + '.exe')
    if t != s: wr(p, t)

# 3. What a player reads: window, overlay, menus, crash and error texts, the NVIDIA profile, folders.
sub('apps/larp/src/nvprofile.rs', 'Larp (shader heap)', 'GL0KK (shader heap)')
sub('apps/larp/src/main.rs', 'Larp (shader heap)', 'GL0KK (shader heap)')
sub('apps/larp/src/ziplogs.rs', 'larp-logs-{stamp}.zip', 'gl0kk-logs-{stamp}.zip')
sub('crates/larp-gpu/src/host.rs', '" | larp {fps', '" | GL0KK {fps')
sub('crates/larp-gpu/src/host.rs', 'const CLASS: PCWSTR = w!("larp");', 'const CLASS: PCWSTR = w!("GL0KK");')
sub('crates/larp-gpu/src/host.rs', '            w!("larp"),\n', '            w!("GL0KK"),\n')
sub('crates/larp-gpu/src/dxgi.rs', '"larp console GPU"', '"GL0KK console GPU"')
sub('crates/larp-gpu/src/slfg.rs', 'c"larp 0.1"', 'c"GL0KK 1.4"')
sub('crates/larp-loader/src/prepare.rs', '"larp-image-{}.dll"', '"gl0kk-image-{}.dll"')
sub('crates/larp-loader/src/crash.rs', '"larp: panic on thread', '"GL0KK: panic on thread')
sub('crates/larp-loader/src/crash.rs', '"larp: {what}', '"GL0KK: {what}')
sub('crates/larp-loader/src/thunks.rs', '"larp: unimplemented import', '"GL0KK: unimplemented import')
sub('crates/larp-loader/src/stacks.rs', '"larp: stacks of', '"GL0KK: stacks of')
sub('crates/larp-hle/src/modules/xmem.rs', '"larp: Windows commit limit reached', '"GL0KK: Windows commit limit reached')
sub('crates/larp-hle/src/modules/d3d12x.rs', '"larp: host GPU failure', '"GL0KK: host GPU failure')
sub('crates/larp-core/src/config.rs', 'base.join("larp")', 'base.join("%s")' % EXE)
sub('apps/larp/src/mods.rs', 'local.join("larp")', 'local.join("%s")' % EXE, count=None)  # 2 until v1.1.11, 3 from v1.1.12
sub('apps/larp/src/mods.rs', '"proxy beside larp"', '"proxy beside %s"' % EXE)
sub('crates/larp-hle/src/modules/gameinput/mouse.rs', 'controls for larp', 'controls for GL0KK', count=2)
sub('crates/larp-core/src/logging.rs', '.with_target(true)', '.with_target(false)')
sub('apps/larp/src/nvprofile.rs', '`larp nv-profile --remove`', '`%s nv-profile --remove`' % EXE)
sub('apps/larp/src/mods.rs', '%LOCALAPPDATA%\\\\larp\\\\mfg', '%LOCALAPPDATA%\\\\' + EXE + '\\\\mfg', gone_ok=True)
sub('crates/larp-hle/src/modules/gameinput/mouse.rs', 'in your Larp folder', 'in your GL0KK folder')
sub('crates/larp-hle/src/settings/look.rs', '"LARP SETTINGS"', '"GL0KK SETTINGS"')
sub('crates/larp-gpu/src/slfg.rs', "larp's own present", "GL0KK's own present")
sub('crates/larp-gpu/src/regions.rs', 'larp_hle gave no way to ask', 'the HLE layer gave no way to ask')
sub('crates/larp-gpu/src/pipeline/make.rs', 'larp #208', 'issue #208', count=None)  # log lines and comments (v1.1.11)
# In the translations only the texts change, never the keys: v1.1.11 has a key look.fg_backend.larp, which the
# code asks for by that name (its build stops at a key it does not know).
PAIR = re.compile(r'("(?:[^"\\]|\\.)*"\s*:\s*)("(?:[^"\\]|\\.)*")')
def brand_text(v):
    v = v.replace('LARP SETTINGS', 'GL0KK SETTINGS').replace('(Larp)', '(GL0KK)')
    v = re.sub(r'\bLarp\b', 'GL0KK', v)
    v = re.sub(r'\blarps\b', 'GL0KKs', v)  # German genitive (v1.1.11)
    v = re.sub(r'\blarp\b', 'GL0KK', v)
    return re.sub(r'\bLARP\b', 'GL0KK', v)
for p in files('locales', '.json'):
    s = rd(p)
    t = PAIR.sub(lambda m: m.group(1) + brand_text(m.group(2)), s)
    if t != s:
        json.loads(t)  # still valid JSON
        wr(p, t)

# 4. What is left with the upstream name in a string a player could read: listed, not changed. Left out: tests,
# thread and tracing names, assembler labels, the DXIL metadata name, the shaders' own defines, the root marker.
LITERAL = re.compile(r'"(?:[^"\\\n]|\\.)*"')
INNER = re.compile(r'^"(larp[-_ :][^"]*|larp|larp\.wndproc|larp\.probe\.[uf]32|\.larp-root|info,larp=debug|LarpTestNoSuchValue|'
                   r'\.(globl|def|seh_proc) larp_[^"]*|-DLARP_[^"]*|\.\./\.\./larp-shader[^"]*)"$')
left = []
for p in list(files('apps', '.rs')) + list(files('crates', '.rs')):
    if '/tests' in p.replace('\\', '/') or p.endswith('tests.rs') or p.endswith('_test.rs'):
        continue
    for i, line in enumerate(rd(p).splitlines(), 1):
        code = line.split('//')[0] if not line.lstrip().startswith('"') else line
        for m in LITERAL.finditer(code):
            lit = m.group(0)
            if re.search(r'(?i)larp', lit) and not INNER.match(lit) and 'host_name.rs' not in p:
                left.append('%s:%d: %s' % (p, i, lit[:100]))
for p in files('locales', '.json'):
    for i, line in enumerate(rd(p).splitlines(), 1):
        m = PAIR.search(line)  # the text only: a key may keep the upstream's name (v1.1.11)
        if re.search(r'(?i)larp', m.group(2) if m else line): left.append('%s:%d: %s' % (p, i, line.strip()[:90]))
print('brand: %d files changed' % len(changed))
print('brand: strings still naming the upstream (check each): %d' % len(left))
for l in left: print(('  ' + l).encode('ascii', 'replace').decode())  # a console of any code page
