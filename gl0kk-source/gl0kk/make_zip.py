# Makes target\GL0KK-foxhound.zip to give to someone: GL0KK.exe, victory.exe, AMD's FidelityFX DLLs (with AMD's
# licence, which allows passing them on in binary form), a short guide, the licences, and the source (GPL-3.0).
# No game files, no settings, logs, saves or reports of this PC.
#   py -3 gl0kk\make_zip.py
import hashlib, io, os, sys, zipfile
repo = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
local = os.environ['LOCALAPPDATA']
ffx = os.path.join(local, 'foxhound', 'fidelityfx')
out = os.path.join(repo, 'target', 'GL0KK-foxhound.zip')
top = 'GL0KK-foxhound/'
files = [
    (os.path.join(repo, 'target', 'gl0kk', 'GL0KK.exe'), 'GL0KK.exe'),
    (os.path.join(repo, 'target', 'dist', 'dist', 'victory.exe'), 'victory.exe'),
    (os.path.join(ffx, 'amd_fidelityfx_loader_dx12.dll'), 'fidelityfx/amd_fidelityfx_loader_dx12.dll'),
    (os.path.join(ffx, 'amd_fidelityfx_upscaler_dx12.dll'), 'fidelityfx/amd_fidelityfx_upscaler_dx12.dll'),
    (os.path.join(ffx, 'amd_fidelityfx_framegeneration_dx12.dll'), 'fidelityfx/amd_fidelityfx_framegeneration_dx12.dll'),
    (os.path.join(repo, 'target', 'claude', 'amd-fidelityfx-license.md'), 'fidelityfx/AMD-License.md'),
    (os.path.join(repo, 'gl0kk', 'READ ME.txt'), 'READ ME.txt'),
    (os.path.join(repo, 'LICENSE'), 'LICENSE'),
    (os.path.join(repo, 'THIRD_PARTY_NOTICES.md'), 'THIRD_PARTY_NOTICES.md'),
]
missing = [d for s, d in files if not os.path.isfile(s)]
if missing:
    sys.exit('FEHLT: ' + ', '.join(missing))
# The source: the repository without its build output.
src = io.BytesIO()
keep_dirs = ('apps', 'crates', 'docs', 'gl0kk', 'launcher', 'monitor', 'scripts', 'tests', 'xtask')
keep_files = ('Cargo.toml', 'Cargo.lock', 'rust-toolchain.toml', 'rustfmt.toml', 'README.md', 'LICENSE', 'THIRD_PARTY_NOTICES.md', 'victory.example.toml', 'Play-VIctory.cmd')
count = 0
with zipfile.ZipFile(src, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    for name in keep_files:
        p = os.path.join(repo, name)
        if os.path.isfile(p):
            z.write(p, 'foxhound-gl0kk/' + name); count += 1
    for d in keep_dirs:
        for root, dirs, names in os.walk(os.path.join(repo, d)):
            dirs[:] = [x for x in dirs if x not in ('target', '.git', '__pycache__')]
            for n in names:
                p = os.path.join(root, n)
                z.write(p, 'foxhound-gl0kk/' + os.path.relpath(p, repo).replace('\\', '/')); count += 1
print('Quellcode:', count, 'Dateien,', round(src.tell() / 1048576, 1), 'MB')
with zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    for s, d in files:
        z.write(s, top + d)
    z.writestr(top + 'source.zip', src.getvalue())
# Read back: every file as it went in, nothing of this PC's own.
bad = ('launcher.ini', 'controls.txt', '.log', 'bericht-', 'verlauf.csv', 'monitor.ini', 'prepared.txt')
with zipfile.ZipFile(out) as z:
    names = z.namelist()
    for s, d in files:
        if hashlib.sha256(z.read(top + d)).digest() != hashlib.sha256(open(s, 'rb').read()).digest():
            sys.exit('ABWEICHUNG: ' + d)
    inner = zipfile.ZipFile(io.BytesIO(z.read(top + 'source.zip'))).namelist()
    own = [n for n in names + inner if any(b in n.lower() for b in bad)]
    for i in z.infolist():
        print('  %-58s %12s' % (i.filename, format(i.file_size, ',').replace(',', '.')))
print('Eigene Dateien dieses PCs im Paket:', own if own else 'keine')
print('Geprüft: alle Dateien gleich wie die Quellen')
print('ZIP:', round(os.path.getsize(out) / 1048576, 1), 'MB')
