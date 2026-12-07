# engine_build.py [--next] <amd|nvidia>[=<commit>]... (2026-12-06, the owner 10:04-12:02: the new base, GL0KK-Engine.exe):
# for each
# flavour a checkout of the upstream engine source at the tested commit, GL0KK's names (brand.py) and fixes
# (fg_fix.py; ui_fix.py: the title's window hidden until the launcher shows it, GL0KK_START_HIDDEN, the pipelines'
# count for the launcher, F1 for its menu, GL0KK_LAUNCHER_KEYS) applied, built at idle priority, and its runtime folder put together in
# %USERPROFILE%\Documents\Places\gl0kk-engine\package\engine\<flavour>: GL0KK-Engine.exe, shader-replace\,
# D3D12\ (Microsoft's D3D12Core.dll 1.620.2, signed); AMD's FidelityFX DLLs come from GL0KK's fidelityfx folder.
# Nothing is committed or pushed; the checkout's own changes are those of the two scripts only.
import os, sys, shutil, subprocess, hashlib, time
HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = r'%USERPROFILE%\Documents\Places\gl0kk-engine'
GIT = r'C:\Program Files\Git\cmd\git.exe'
URL = 'https://github.com/gamingwithhomie/larp'
# flavour: (upstream branch, the commit in use), from engine_commits.json beside this script (the daily update
# check, engine_update.py, moves it on); these are the ones of GL0KK 1.4.5 (2026-12-07: release v1.2.0, amd-test
# e23da0ae and main 05e5f00a; 1.4.3 and 1.4.4: amd 7409424b, nvidia 0890fd30 = v1.1.12; 1.4.2: nvidia 02fa2b5d;
# 1.4 and 1.4.1: amd c8bffe4, nvidia 459db13).
FLAVOURS = {'amd': ('amd-test', 'e23da0ae27cf804464fc89789bd8dec8e0ba6374'),
            'nvidia': ('main', '05e5f00aa226cfe34a59321f898fce24e9fbbc67')}
COMMITS = os.path.join(HERE, 'engine_commits.json')
if os.path.isfile(COMMITS):
    import json
    for k, v in json.load(open(COMMITS)).items(): FLAVOURS[k] = (v['branch'], v['commit'])
# --next: a candidate (a newer upstream commit) in src-<flavour>-next and package-next\engine\<flavour>, the build
# in use untouched.
NEXT = '--next' in sys.argv
# --tag=<t> (2026-12-07, GL0KK 1.4.6): a build of its own in src-<flavour>-<t>, package-<t>\engine\<flavour> and
# symbols\<flavour>-<t>, the build in use and the candidates untouched. --perf: perf_fix.py too (after ui_fix.py: host
# lists with nothing for the card left out, after ReVictory-RDNA3; FSR's own pick when a pinned version is refused).
TAG = next((a.split('=', 1)[1] for a in sys.argv[1:] if a.startswith('--tag=')), '')
PERF = '--perf' in sys.argv
# --rtoff (2026-12-07, GL0KK 1.4.6's engines from tag 149): rt_fix.py too (GL0KK_RAY_TRACING=off leaves the title's
# ray-tracing structures unbuilt); --rtreport (a test only) its GL0KK_SETTINGS_REPORT as well.
RTOFF = '--rtoff' in sys.argv
RTREPORT = '--rtreport' in sys.argv
if TAG and (NEXT or not TAG.replace('-', '').isalnum()): sys.exit('Abbruch: --tag nur ohne --next, nur Buchstaben und Ziffern')
D3D12 = r'%USERPROFILE%\Documents\Places\larp-amd\target\release\D3D12'
FFX = os.path.join(os.environ['LOCALAPPDATA'], 'foxhound', 'fidelityfx')
FFX_DLLS = ('amd_fidelityfx_loader_dx12.dll', 'amd_fidelityfx_upscaler_dx12.dll', 'amd_fidelityfx_framegeneration_dx12.dll')

def run(args, cwd, log=None, prio=0):
    print('>', ' '.join(a if ' ' not in a else '"%s"' % a for a in args), flush=True)
    r = subprocess.run(args, cwd=cwd, stdout=log, stderr=subprocess.STDOUT if log else None, creationflags=prio)
    if r.returncode != 0: sys.exit('Abbruch: exit %d' % r.returncode)

def md5(p):
    h = hashlib.md5()
    with open(p, 'rb') as f:
        for chunk in iter(lambda: f.read(1 << 20), b''): h.update(chunk)
    return h.hexdigest()

def flavour(name, commit=None):
    branch, used = FLAVOURS[name]
    commit = commit or used
    suffix = ('-next' if NEXT else '') + ('-' + TAG if TAG else '')
    src = os.path.join(ROOT, 'src-' + name + suffix)
    os.makedirs(os.path.join(ROOT, 'logs'), exist_ok=True)
    if not os.path.isdir(os.path.join(src, '.git')):
        run([GIT, 'clone', '--branch', branch, '--depth', '100', URL, src], ROOT)
    else:
        run([GIT, 'fetch', '--depth', '100', 'origin', branch], src)
    # (2026-12-07: a release's commit can sit on another branch, e.g. an AMD pre-release on release/amd-v1.2.3: then
    # that commit is fetched by itself, which GitHub allows for any commit of the repository)
    if subprocess.run([GIT, 'cat-file', '-e', commit + '^{commit}'], cwd=src, capture_output=True).returncode != 0:
        run([GIT, 'fetch', '--depth', '100', 'origin', commit], src)
    run([GIT, 'checkout', '--force', '--detach', commit], src)
    run([sys.executable, '-I', os.path.join(HERE, 'brand.py'), src], src)
    run([sys.executable, '-I', os.path.join(HERE, 'fg_fix.py'), src], src)
    run([sys.executable, '-I', os.path.join(HERE, 'ui_fix.py'), src], src)
    if PERF:
        run([sys.executable, '-I', os.path.join(HERE, 'perf_fix.py'), src], src)
    if RTOFF:
        run([sys.executable, '-I', os.path.join(HERE, 'rt_fix.py'), src] + (['--report'] if RTREPORT else []), src)
    # No path of this PC in the exe, part 2: larp-core's policy.rs compiles in the source tree's path
    # (env!("CARGO_MANIFEST_DIR")) for its first check, which its second check (a .larp-root marker in any folder
    # above the path) already covers; the first gets an empty path, so the check stays and no path is compiled in.
    pol = os.path.join(src, 'crates', 'larp-core', 'src', 'policy.rs')
    t = open(pol, encoding='utf-8', newline='').read()
    old = 'Path::new(env!("CARGO_MANIFEST_DIR")).join("..").join("..")'
    if t.count(old) == 1:
        open(pol, 'w', encoding='utf-8', newline='').write(t.replace(old, 'PathBuf::new() // GL0KK: no build path in the exe'))
        print('policy.rs: kein Pfad vom Bauen mehr in der exe', flush=True)
    elif 'PathBuf::new() // GL0KK: no build path in the exe' not in t:
        sys.exit('Abbruch: policy.rs anders als erwartet')
    # No path of this PC in the exe (2026-12-06, release 1.4): the user folder becomes ~, the source . (as the
    # Classic renderer's build does it); only the paths in panic texts change, not the code.
    os.environ['RUSTFLAGS'] = '--remap-path-prefix=%s=~ --remap-path-prefix=%s=.' % (os.environ['USERPROFILE'], src)
    t0 = time.time()
    with open(os.path.join(ROOT, 'logs', 'build-%s%s.txt' % (name, '-' + TAG if TAG else '')), 'w') as log:
        run(['cargo', 'build', '--release', '-p', 'larp', '--locked'], src, log, 0x40)
    print('gebaut in %.0f s' % (time.time() - t0), flush=True)
    rel = os.path.join(src, 'target', 'release')
    exe = os.path.join(rel, 'GL0KK-Engine.exe')
    if not os.path.isfile(exe): sys.exit('Abbruch: GL0KK-Engine.exe fehlt')
    pkg = os.path.join(ROOT, 'package-next' if NEXT else 'package-' + TAG if TAG else 'package')
    out = os.path.join(pkg, 'engine', name)
    if os.path.isdir(out):
        stale = os.path.join(pkg, 'old-%s-%d' % (name, int(time.time())))
        os.rename(out, stale)  # kept, not deleted
    os.makedirs(out)
    shutil.copy2(exe, out)
    shutil.copytree(os.path.join(src, 'target', 'shader-replace'), os.path.join(out, 'shader-replace'))
    shutil.copytree(D3D12, os.path.join(out, 'D3D12'))
    # (AMD's FidelityFX DLLs: one shared fidelityfx folder in GL0KK's folder, GL0KK_FSR_PATH; fg_fix.py loads the
    # effect DLLs from there by their full paths, so none are needed beside the exe.)
    sym = os.path.join(ROOT, 'symbols', name + suffix); os.makedirs(sym, exist_ok=True)
    shutil.copy2(os.path.join(rel, 'GL0KK_Engine.pdb'), sym)
    print('%s: %s  GL0KK-Engine.exe md5 %s  (commit %s)' % (name, out, md5(os.path.join(out, 'GL0KK-Engine.exe')), commit[:12]), flush=True)

for a in sys.argv[1:]:
    if a.startswith('--'): continue
    n, _, c = a.partition('=')
    flavour(n, c or None)
print('ENGINE FERTIG', flush=True)
