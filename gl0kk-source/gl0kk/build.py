# Builds GL0KK.exe: gl0kk\*.cs together with foxhound's launcher and Foxhound Monitor (their own assembly lines
# left out), with the C# compiler of the .NET Framework that Windows 10 and 11 have. Then its icon, and again
# with the icon. Output: target\gl0kk\GL0KK.exe
#   py -3 gl0kk\build.py
import hashlib, os, subprocess, sys
repo = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
out = os.path.join(repo, 'target', 'gl0kk')
gen = os.path.join(out, 'gen')
os.makedirs(gen, exist_ok=True)
csc = os.path.join(os.environ['WINDIR'], 'Microsoft.NET', 'Framework64', 'v4.0.30319', 'csc.exe')
if not os.path.exists(csc):
    sys.exit('kein ' + csc)
libs = []
for src, name in ((os.path.join(repo, 'launcher', 'Launcher.cs'), 'Launcher.lib.cs'), (os.path.join(repo, 'monitor', 'Monitor.cs'), 'Monitor.lib.cs')):
    text = open(src, encoding='utf-8-sig').read().split('\n')
    kept = [('// (assembly line left out for GL0KK) ' + l) if l.lstrip().startswith('[assembly:') else l for l in text]
    path = os.path.join(gen, name)
    open(path, 'w', encoding='utf-8', newline='\n').write('\n'.join(kept))
    libs.append(path)
mine = sorted(os.path.join(repo, 'gl0kk', f) for f in os.listdir(os.path.join(repo, 'gl0kk')) if f.endswith('.cs'))
exe = os.path.join(out, 'GL0KK.exe')
ico = os.path.join(out, 'gl0kk.ico')
def compile(icon):
    args = [csc, '-nologo', '-target:winexe', '-platform:x64', '-optimize+', '-codepage:65001', '-warn:0', '-main:GL0KK.Program',
            '-out:' + exe, '-r:System.dll', '-r:System.Core.dll', '-r:System.Drawing.dll', '-r:System.Windows.Forms.dll', '-r:System.Management.dll',
            '-r:System.IO.Compression.dll', '-r:System.IO.Compression.FileSystem.dll',
            '-resource:' + os.path.join(repo, 'gl0kk', 'READ ME.txt') + ',GL0KK.ReadMe.txt']   # "What's new" (Extras.cs)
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
print('gebaut: target\\gl0kk\\GL0KK.exe', len(data), 'Bytes', hashlib.sha256(data).hexdigest()[:16])
