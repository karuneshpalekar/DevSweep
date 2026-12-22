<#
.SYNOPSIS
  Writes the winget manifest set and the Scoop manifest for one DevSweep for Windows release.

.DESCRIPTION
  Fills in the templates in windows/distribution/templates with the version and the SHA-256 of the
  setup and the portable zip, and writes:
    <OutputDir>/winget/manifests/k/KaruneshPalekar/DevSweep/<version>/KaruneshPalekar.DevSweep*.yaml
    <OutputDir>/scoop/devsweep.json
  It never pushes, uploads or submits anything.

  Where the hashes come from (one of):
    -Sha256Sums <file>   the SHA256SUMS.txt that scripts/release.ps1 wrote (the release workflow)
    -FromRelease         downloads SHA256SUMS.txt from the published GitHub release windows-v<version>
    -Placeholder         made-up hashes, only to check the templates (windows.yml dry run)

  -UpdateScoopBucket also copies the Scoop manifest to windows/scoop/devsweep.json (the file people
  install from by URL); commit it yourself. It refuses with -Placeholder.

.EXAMPLE
  ./windows/distribution/New-DistributionManifests.ps1 -Version 0.3.0 -FromRelease -UpdateScoopBucket
#>
#Requires -Version 7
[CmdletBinding(DefaultParameterSetName = 'Sums')]
param(
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(ParameterSetName = 'Sums', Mandatory)] [string] $Sha256Sums,
    [Parameter(ParameterSetName = 'Release', Mandatory)] [switch] $FromRelease,
    [Parameter(ParameterSetName = 'Placeholder', Mandatory)] [switch] $Placeholder,
    [string] $OutputDir,
    [switch] $UpdateScoopBucket
)

$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$windows = Split-Path $here -Parent
$templates = Join-Path $here 'templates'
$packageId = 'KaruneshPalekar.DevSweep'
$releaseBase = "https://github.com/karuneshpalekar/DevSweep/releases/download/windows-v$Version"

if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z][0-9A-Za-z.-]*)?$') { throw "'$Version' is not a version like 1.2.3 or 1.2.3-rc.1" }
if ($UpdateScoopBucket -and $Placeholder) { throw '-UpdateScoopBucket needs real hashes, not -Placeholder' }
if (-not $OutputDir) { $OutputDir = Join-Path $windows "artifacts/distribution/$Version" }
$OutputDir = [IO.Path]::GetFullPath($OutputDir)

$setupName = "DevSweep-$Version-win-x64-setup.exe"
$portableName = "DevSweep-$Version-win-x64-portable.zip"

# --- hashes ---
function Read-Sums([string] $Text) {
    $map = @{}
    foreach ($line in $Text -split "`r?`n") {
        if ($line -match '^\s*([0-9A-Fa-f]{64})\s+\*?(.+?)\s*$') { $map[$Matches[2]] = $Matches[1].ToUpperInvariant() }
    }
    $map
}

switch ($PSCmdlet.ParameterSetName) {
    'Sums' { $sums = Read-Sums (Get-Content -Raw $Sha256Sums) }
    'Release' {
        $url = "$releaseBase/SHA256SUMS.txt"
        Write-Host "Downloading $url"
        $content = (Invoke-WebRequest -Uri $url -UseBasicParsing).Content
        if ($content -is [byte[]]) { $content = [Text.Encoding]::UTF8.GetString($content) }
        $sums = Read-Sums $content
    }
    'Placeholder' {
        $fake = { param($s) ([BitConverter]::ToString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes("placeholder:$s")))).Replace('-', '') }
        $sums = @{ $setupName = (& $fake $setupName); $portableName = (& $fake $portableName) }
        Write-Warning 'Placeholder hashes: these manifests only check the templates and must never be published.'
    }
}
foreach ($name in $setupName, $portableName) {
    if (-not $sums.ContainsKey($name)) { throw "no SHA-256 for $name (have: $($sums.Keys -join ', '))" }
}

$values = [ordered]@{
    '{VERSION}'         = $Version
    '{SETUP_SHA256}'    = $sums[$setupName]
    '{PORTABLE_SHA256}' = $sums[$portableName].ToLowerInvariant()
}

function Expand-Template([string] $From, [string] $To) {
    $text = Get-Content -Raw $From
    foreach ($key in $values.Keys) { $text = $text.Replace($key, $values[$key]) }
    if ($text -match '\{(VERSION|SETUP_SHA256|PORTABLE_SHA256)\}') { throw "$From still has a placeholder after filling in" }
    New-Item -ItemType Directory -Force (Split-Path $To -Parent) | Out-Null
    # UTF-8 without BOM and LF line ends, as winget-pkgs and Scoop buckets use.
    [IO.File]::WriteAllText($To, ($text -replace "`r`n", "`n"), [Text.UTF8Encoding]::new($false))
    "  $To"
}

# --- winget ---
$letter = $packageId.Substring(0, 1).ToLowerInvariant()
$wingetDir = Join-Path $OutputDir ("winget/manifests/$letter/" + ($packageId -replace '\.', '/') + "/$Version")
Remove-Item -Recurse -Force (Join-Path $OutputDir 'winget') -ErrorAction SilentlyContinue
Write-Host "winget ($packageId $Version):"
foreach ($file in Get-ChildItem (Join-Path $templates 'winget') -Filter '*.yaml') {
    Expand-Template $file.FullName (Join-Path $wingetDir $file.Name)
}

# --- Scoop ---
Write-Host 'Scoop:'
$scoopFile = Join-Path $OutputDir 'scoop/devsweep.json'
Expand-Template (Join-Path $templates 'scoop/devsweep.json') $scoopFile
$null = Get-Content -Raw $scoopFile | ConvertFrom-Json   # must be valid JSON

if ($UpdateScoopBucket) {
    $bucket = Join-Path $windows 'scoop/devsweep.json'
    New-Item -ItemType Directory -Force (Split-Path $bucket -Parent) | Out-Null
    Copy-Item -Force $scoopFile $bucket
    Write-Host "Updated $bucket. Review and commit it (nothing was pushed)." -ForegroundColor Green
}

# Hand the paths to a workflow step.
if ($env:GITHUB_OUTPUT) {
    "manifests=$OutputDir" | Add-Content $env:GITHUB_OUTPUT
    "winget=$wingetDir" | Add-Content $env:GITHUB_OUTPUT
    "scoop=$scoopFile" | Add-Content $env:GITHUB_OUTPUT
}
Write-Host "Done: $OutputDir (nothing was pushed or submitted)."
