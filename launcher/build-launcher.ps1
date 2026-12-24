<#
.SYNOPSIS
  Builds and tests the programs of the launcher and puts them into launcher\out.

.DESCRIPTION
  Needs the .NET SDK named in global.json and nothing else: no packages, no download, no window.
  build-release.ps1 of the repository calls this script and packs what is in launcher\out.

.PARAMETER LowPriority  One process at idle priority, for example while the game runs.
.PARAMETER SkipTests    Only build.
#>
[CmdletBinding()]
param([switch]$LowPriority, [switch]$SkipTests)
$ErrorActionPreference = "Stop"
if ($LowPriority) { (Get-Process -Id $PID).PriorityClass = "Idle" }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"
$env:DOTNET_CLI_UI_LANGUAGE = "en"
$out = Join-Path $PSScriptRoot "out"
if (-not $SkipTests) {
    & (Join-Path $PSScriptRoot "run-tests.ps1")
    if ($LASTEXITCODE -ne 0) { throw "launcher tests failed" }
}
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
Push-Location $PSScriptRoot
try {
    foreach ($project in "Esl.Cli/Esl.Cli.csproj", "Esl.Launcher/Esl.Launcher.csproj") {
        & dotnet publish $project -c Release -r win-x64 --self-contained false -m:1 -nodeReuse:false `
            -p:PublishSingleFile=true -p:EnableSingleFileAnalyzer=false -v:minimal -o $out
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $project (exit code $LASTEXITCODE)" }
    }
} finally { Pop-Location }

# No private data in what is published.
foreach ($file in Get-ChildItem $out -File) {
    $bytes = [System.IO.File]::ReadAllBytes($file.FullName)
    foreach ($text in [System.Text.Encoding]::ASCII.GetString($bytes), [System.Text.Encoding]::Unicode.GetString($bytes)) {
        if ($text.IndexOf([Environment]::UserName, [StringComparison]::OrdinalIgnoreCase) -ge 0 -or $text.Contains($PSScriptRoot)) {
            throw "$($file.Name) contains the user name or the local path"
        }
    }
}
Get-ChildItem $out -File | ForEach-Object { Write-Host ("out\{0}  {1} bytes  {2}" -f $_.Name, $_.Length, (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()) }
