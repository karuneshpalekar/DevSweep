# Builds devsweep.exe in release mode and packs it with its rule packs and the
# Swift runtime into dist\devsweep-windows-<arch>.zip. Then it runs the copy
# from the zip with Swift off PATH, to prove nothing else is needed.
# Builds only: it never publishes a release.
param([string]$Version = "dev")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$arch = if ($env:PROCESSOR_ARCHITECTURE -eq "ARM64") { "arm64" } else { "x64" }
$out = Join-Path $root "dist\devsweep-$Version-windows-$arch"

Push-Location (Join-Path $root "Core")
swift build -c release --product devsweep
$bin = (swift build -c release --show-bin-path).Trim()
Pop-Location

if (Test-Path $out) { Remove-Item -Recurse -Force $out }
New-Item -ItemType Directory -Force $out | Out-Null
Copy-Item (Join-Path $bin "devsweep.exe") $out
# SwiftPM puts each target's resources in a folder next to the program.
Get-ChildItem $bin -Directory -Filter "*.resources" | ForEach-Object { Copy-Item -Recurse $_.FullName $out }

# The Swift runtime DLLs live next to swiftCore.dll, which is on PATH.
$core = (Get-Command swiftCore.dll -ErrorAction Stop).Source
$runtime = Split-Path -Parent $core
Get-ChildItem $runtime -Filter "*.dll" | Copy-Item -Destination $out

Copy-Item (Join-Path $root "LICENSE") $out
@"
DevSweep $Version for Windows (command line)

  devsweep scan --explain     what's safe to clean, and why
  devsweep help               every command

Scanning never changes anything. Nothing is removed unless you run a plan
you reviewed (the DevSweep app does this for you).
"@ | Set-Content (Join-Path $out "README.txt")

# Smoke test with only Windows itself on PATH.
$saved = $env:Path
$env:Path = "$env:SystemRoot\System32;$env:SystemRoot"
try {
  & (Join-Path $out "devsweep.exe") version
  & (Join-Path $out "devsweep.exe") rules | Select-Object -First 5
  if ($LASTEXITCODE -ne 0) { throw "devsweep.exe failed to run from the package" }
} finally { $env:Path = $saved }

$zip = "$out.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path "$out\*" -DestinationPath $zip
Write-Host "Packed $zip"
