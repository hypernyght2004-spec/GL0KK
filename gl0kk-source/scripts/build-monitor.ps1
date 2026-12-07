# Builds the monitor (monitor\Monitor.cs) into target\monitor\Foxhound Monitor.exe with the C# compiler of the
# .NET Framework that Windows 10 and 11 have; nothing to install.
#   .\scripts\build-monitor.ps1
param()
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "No $csc (the .NET Framework 4 compiler)." }
$out = Join-Path $repo 'target\monitor'
New-Item -ItemType Directory -Force $out | Out-Null
$exe = Join-Path $out 'Foxhound Monitor.exe'
& $csc -nologo -target:winexe -platform:x64 -optimize+ -codepage:65001 "-out:$exe" -r:System.dll -r:System.Core.dll -r:System.Drawing.dll -r:System.Windows.Forms.dll -r:System.Management.dll (Join-Path $repo 'monitor\Monitor.cs')
if ($LASTEXITCODE -ne 0) { throw 'the monitor did not compile' }
"built $exe"
