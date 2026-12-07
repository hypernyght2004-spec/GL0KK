# build148.py (2026-12-07; intern 148): GL0KK 1.4.6 in the making (not released; 1.4.5 is the release of 7 December
# 2026), built as build147.py builds 1.4.5, but into target\gl0kk146neu\ with README-148.txt, so that 1.4.5's build
# (target\gl0kk145neu, README-147.txt, release-145-neu) and the earlier unreleased 1.4.6 (target\gl0kk146,
# README-146.txt, release-146-alt) stay as they are. The sources 1.4.5 was released with: gl0kk\*.cs.before-148.
#   py -3 target\claude\gl0kk-engine\build148.py [<version>, 1.4.6 by default]
# build147.py (2026-12-07; intern 147): GL0KK 1.4.5 as released, into target\gl0kk145neu\ with README-147.txt.
# build14.py (2026-12-06): GL0KK.exe 1.4 with the engine (gl0kk\Engine.cs), built as gl0kk\build.py builds it, but
# into its own folder (the released 1.3 build in target\gl0kk stays as it is) and with the version in the copies
# compiled (gl0kk\Program.cs keeps "1.3" until the owner releases).
import hashlib, os, re, subprocess, sys
VERSION = sys.argv[1] if len(sys.argv) > 1 else '1.4.6'
if not re.fullmatch(r'1\.4(\.\d+)?', VERSION): sys.exit('Version 1.4 oder 1.4.x')
repo = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..'))
out = os.path.join(repo, 'target', 'gl0kk146neu')
gen = os.path.join(out, 'gen')
os.makedirs(gen, exist_ok=True)
csc = os.path.join(os.environ['WINDIR'], 'Microsoft.NET', 'Framework64', 'v4.0.30319', 'csc.exe')
if not os.path.exists(csc):
    sys.exit('kein ' + csc)
libs = []
for src, name in ((os.path.join(repo, 'launcher', 'Launcher.cs'), 'Launcher.lib.cs'), (os.path.join(repo, 'monitor', 'Monitor.cs'), 'Monitor.lib.cs')):
    text = open(src, encoding='utf-8-sig').read().split('\n')
    kept = [('// (assembly line left out for GL0KK) ' + l) if l.lstrip().startswith('[assembly:') else l for l in text]
    if name == 'Monitor.lib.cs':
        # GL0KK 1.4: the engine's window title says "| GL0KK <fps> fps <ms> ms/frame <draws> draws/frame"; the copy
        # compiled into GL0KK reads it beside VIctory's (monitor\Monitor.cs itself stays as it is).
        old = r'new Regex(@"\| VIctory (?<fps>'
        if sum(l.count(old) for l in kept) != 1:
            sys.exit('Monitor.cs: TitleNumbers nicht genau einmal gefunden')
        kept = [l.replace(old, r'new Regex(@"\| (?:VIctory|GL0KK) (?<fps>') for l in kept]
        # GL0KK 1.4.6: the save of an engine session from its log's first line, as for VIctory's (its gamertag): the
        # engine's data folder (GL0KK_DATA_DIR=...\GL0KK\data-profile2..4; profile 1 is "data"). Before, every engine
        # session counted for save 1 on the Saves page (Saves.Of: no gamertag in the line: 1).
        old = r'static readonly Regex Tag = new Regex(@"(?:^|\s)VICTORY_GAMERTAG=Player (?<n>[1-4])(?=\s|$)");'
        if sum(l.count(old) for l in kept) != 1:
            sys.exit('Monitor.cs: Saves.Tag nicht genau einmal gefunden')
        kept = [l.replace(old, r'static readonly Regex Tag = new Regex(@"(?:^|\s)VICTORY_GAMERTAG=Player (?<n>[1-4])(?=\s|$)|\\GL0KK\\data-profile(?<n>[2-4])(?=\s|;|$)");')
                for l in kept]
    path = os.path.join(gen, name)
    open(path, 'w', encoding='utf-8', newline='\n').write('\n'.join(kept))
    libs.append(path)
mine = []
for f in sorted(os.listdir(os.path.join(repo, 'gl0kk'))):
    if not f.endswith('.cs'): continue
    text = open(os.path.join(repo, 'gl0kk', f), encoding='utf-8-sig').read()
    if f == 'Program.cs':
        n = len(re.findall(r'public const string Version = "1\.3";', text))
        if n != 1: sys.exit('Program.cs: Version "1.3" not found once')
        text = text.replace('public const string Version = "1.3";', 'public const string Version = "' + VERSION + '";')
    path = os.path.join(gen, f)
    open(path, 'w', encoding='utf-8', newline='\n').write(text)
    mine.append(path)
exe = os.path.join(out, 'GL0KK.exe')
ico = os.path.join(out, 'gl0kk.ico')
def compile(icon):
    args = [csc, '-nologo', '-target:winexe', '-platform:x64', '-optimize+', '-codepage:65001', '-warn:0', '-main:GL0KK.Program',
            '-out:' + exe, '-r:System.dll', '-r:System.Core.dll', '-r:System.Drawing.dll', '-r:System.Windows.Forms.dll', '-r:System.Management.dll',
            '-r:System.IO.Compression.dll', '-r:System.IO.Compression.FileSystem.dll',
            '-resource:' + os.path.join(os.path.dirname(os.path.abspath(__file__)), 'README-148.txt') + ',GL0KK.ReadMe.txt']   # 1.4's "What's new"
    if icon:
        args.append('-win32icon:' + ico)
    r = subprocess.run(args + libs + mine, capture_output=True, text=True)
    lines = [l for l in (r.stdout + r.stderr).splitlines() if l.strip()]
    for l in lines[:60]:
        print(l.replace(repo, '.'))
    if r.returncode != 0:
        sys.exit('NICHT GEBAUT')
compile(False)
r = subprocess.run([exe, '--make-icon', ico])
if r.returncode != 0 or not os.path.exists(ico):
    sys.exit('Icon nicht gemacht')
compile(True)
data = open(exe, 'rb').read()
print('gebaut: target\\gl0kk146neu\\GL0KK.exe', VERSION, len(data), 'Bytes', hashlib.md5(data).hexdigest())
