# Builds dist\Riptide.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
# No SDK or download needed:  powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }

$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
Copy-Item (Join-Path $root 'assets\riptide.png') $dist -Force

& $csc /nologo /target:winexe /optimize+ /platform:anycpu `
  "/out:$(Join-Path $dist 'Riptide.exe')" `
  "/win32icon:$(Join-Path $root 'assets\riptide.ico')" `
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
  (Join-Path $root 'src\Riptide.cs')
if ($LASTEXITCODE -ne 0) { throw "build failed ($LASTEXITCODE)" }
Write-Host "built $(Join-Path $dist 'Riptide.exe')"
