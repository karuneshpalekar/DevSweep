# Builds the Windows app: the WinUI 3 window, with devsweep.exe and the Swift
# runtime in its cli folder. Produces dist\DevSweep-<version>-windows-x64.zip
# and, when Inno Setup is installed, a per-user installer next to it.
# Builds only: it never publishes a release or signs anything.
param([string]$Version = "0.0.0")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root "dist"
$app = Join-Path $dist "DevSweep-app"

# 1. The command line, packed and smoke-tested by its own script.
& (Join-Path $PSScriptRoot "package-windows.ps1") -Version $Version
$cli = Get-ChildItem $dist -Directory -Filter "devsweep-$Version-windows-*" | Select-Object -First 1

# 2. The app, self-contained so nothing else needs installing.
if (Test-Path $app) { Remove-Item -Recurse -Force $app }
# A suffix such as 0.10.0-rc.1 is dropped: Windows file versions are numbers only.
$assemblyVersion = (($Version -split '[-+]')[0] -replace '[^0-9.]', '')
if (-not $assemblyVersion) { $assemblyVersion = "0.0.0" }
# WinUI's resource packing (PRI) needs Visual Studio's MSBuild; the plain
# dotnet CLI lacks those tasks. Windows\global.json pins the .NET 8 SDK.
$project = Join-Path $root "Windows\DevSweep.App\DevSweep.App.csproj"
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$msbuild = if (Test-Path $vswhere) { & $vswhere -latest -requires Microsoft.Component.MSBuild -find "MSBuild\**\Bin\MSBuild.exe" | Select-Object -First 1 }
if (-not $msbuild) { throw "Visual Studio's MSBuild wasn't found. Install Visual Studio 2022 with the Windows App SDK (WinUI) workload." }
Push-Location (Join-Path $root "Windows")
& $msbuild $project /restore /t:Publish /p:Configuration=Release /p:Platform=x64 /p:RuntimeIdentifier=win-x64 `
  /p:SelfContained=true /p:Version=$assemblyVersion "/p:PublishDir=$app\" /v:minimal /nologo
$code = $LASTEXITCODE
Pop-Location
if ($code -ne 0) { throw "Building the app failed" }

# 3. devsweep.exe and its runtime go in a folder of their own.
Copy-Item -Recurse $cli.FullName (Join-Path $app "cli")
if (-not (Test-Path (Join-Path $app "cli\devsweep.exe"))) { throw "devsweep.exe missing from the app" }
& (Join-Path $app "cli\devsweep.exe") version

$zip = Join-Path $dist "DevSweep-$Version-windows-x64.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path "$app\*" -DestinationPath $zip
Write-Host "Packed $zip"

# 4. Installer, if Inno Setup is here (it is on GitHub's Windows runners).
$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if ($iscc) {
  & $iscc "/DAppVersion=$Version" "/DSourceDir=$app" (Join-Path $root "Windows\installer.iss")
  if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed" }
} else {
  Write-Host "Inno Setup not found; skipping the installer."
}
