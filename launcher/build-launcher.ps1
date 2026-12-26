<#
.SYNOPSIS
  Builds and tests the programs of the launcher and puts them into launcher\out.

.DESCRIPTION
  Needs the .NET SDK named in global.json and the runtime packages of the version in Directory.Build.props in
  the NuGet folder of this PC. No download, no window. Both programs share one folder with the .NET runtime, so
  nobody has to install it. build-release.ps1 of the repository calls this script and packs what is in launcher\out.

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

# The runtime is the part of the SDK that is not installed with it.
$packages = (& dotnet nuget locals global-packages --list) -replace '^global-packages:\s*', '' | Select-Object -First 1
$runtime = ([xml](Get-Content (Join-Path $PSScriptRoot "Directory.Build.props") -Raw)).Project.PropertyGroup.RuntimeFrameworkVersion
$core = Join-Path $packages "microsoft.netcore.app.runtime.win-x64\$runtime"
$desktop = Join-Path $packages "microsoft.windowsdesktop.app.runtime.win-x64\$runtime"
foreach ($pack in $core, $desktop) {
    if (-not (Test-Path $pack)) { throw "Runtime package not found: $(Split-Path (Split-Path $pack) -Leaf) $runtime. See docs\building.md." }
}
# Our own part starts faster if it is compiled in advance. The runtime always is.
$ready = Test-Path (Join-Path $packages "microsoft.netcore.app.crossgen2.win-x64\$runtime")
if (-not $ready) { Write-Warning "microsoft.netcore.app.crossgen2.win-x64 $runtime not found: the programs start a little slower." }

# The window comes last: it brings a full WindowsBase.dll, the console program only an empty one.
Push-Location $PSScriptRoot
try {
    foreach ($project in "Esl.Cli/Esl.Cli.csproj", "Esl.Launcher/Esl.Launcher.csproj") {
        $part = Join-Path $PSScriptRoot ("obj\publish\" + [System.IO.Path]::GetFileNameWithoutExtension($project))
        if (Test-Path $part) { Remove-Item $part -Recurse -Force }
        & dotnet publish $project -c Release -r win-x64 --self-contained true -m:1 -nodeReuse:false `
            "-p:PublishReadyToRun=$ready" -v:minimal -o $part
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $project (exit code $LASTEXITCODE)" }
        New-Item -ItemType Directory -Force $out | Out-Null
        Copy-Item (Join-Path $part "*") $out -Recurse -Force
    }
} finally { Pop-Location }

$notices = New-Item -ItemType Directory (Join-Path $out "licenses")
Copy-Item (Join-Path $core "LICENSE.TXT") (Join-Path $notices "dotnet-runtime-LICENSE.txt")
Copy-Item (Join-Path $core "THIRD-PARTY-NOTICES.TXT") (Join-Path $notices "dotnet-runtime-ThirdPartyNotices.txt")
Copy-Item (Join-Path $desktop "LICENSE") (Join-Path $notices "dotnet-windowsdesktop-LICENSE.txt")

# No private data in what is published. Everything else is from Microsoft.
$own = Get-ChildItem $out -File | Where-Object { $_.Name -match '^esl' }
foreach ($file in $own) {
    $bytes = [System.IO.File]::ReadAllBytes($file.FullName)
    foreach ($text in [System.Text.Encoding]::ASCII.GetString($bytes), [System.Text.Encoding]::Unicode.GetString($bytes)) {
        if ($text.IndexOf([Environment]::UserName, [StringComparison]::OrdinalIgnoreCase) -ge 0 -or $text.Contains($PSScriptRoot)) {
            throw "$($file.Name) contains the user name or the local path"
        }
    }
}
$own | ForEach-Object { Write-Host ("out\{0}  {1} bytes  {2}" -f $_.Name, $_.Length, (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()) }
$all = Get-ChildItem $out -File -Recurse | Measure-Object Length -Sum
Write-Host ("out: {0} files, {1:n0} MB, .NET {2}" -f $all.Count, ($all.Sum / 1MB), $runtime)

# The programs must not need an installed runtime.
$before = $env:DOTNET_ROOT, $env:DOTNET_MULTILEVEL_LOOKUP
$env:DOTNET_ROOT = $notices.FullName
$env:DOTNET_MULTILEVEL_LOOKUP = "0"
try { & (Join-Path $out "esl.exe") --version } finally { $env:DOTNET_ROOT, $env:DOTNET_MULTILEVEL_LOOKUP = $before }
if ($LASTEXITCODE -ne 0) { throw "esl.exe does not start (exit code $LASTEXITCODE)" }
