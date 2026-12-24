<#
.SYNOPSIS
  Builds the loader (Release x64), runs the offline tests and packs the release zips.

.DESCRIPTION
  Needs Visual Studio 2022 with the v143 toolset. No download, no window, nothing is written outside
  this folder. Steps:
    1. sdk\SHA256SUMS must fit
    2. MSBuild: dinput8.dll, esl_core.dll, esl_shroudtopia.dll -> build\bin
    3. checks of the DLLs: imports, ordinals, version, no local paths
    4. tests: core_test.exe and tests\fakegame_test.py (needs Python 3.8 or newer)
    5. launcher\build-launcher.ps1, if it is there; it puts its files into launcher\out
    6. dist\*.zip with .sha256.txt

.PARAMETER LowPriority  One compiler process at idle priority, for example while the game runs.
.PARAMETER SkipTests    Build, check and pack only.
.PARAMETER NoZip        Do not pack and do not build the launcher.
#>
[CmdletBinding()]
param([switch]$LowPriority, [switch]$SkipTests, [switch]$NoZip)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
Set-Location $root
$version = (Get-Content (Join-Path $root "version.txt") -Raw).Trim()
if ($version -notmatch '^\d{1,5}\.\d{1,5}\.\d{1,5}$') { throw "version.txt: '$version' is not x.y.z" }
$bin = Join-Path $root "build\bin"
$tests = Join-Path $root "build\tests"

function Step([string]$text) { Write-Host "== $text" }
function Invoke-Checked([string]$what, [scriptblock]$block) {
    Step $what
    & $block
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE)" }
}

if ($LowPriority) { (Get-Process -Id $PID).PriorityClass = "Idle" }

# 1. The SDK copy is frozen.
Step "sdk\SHA256SUMS"
foreach ($line in Get-Content (Join-Path $root "sdk\SHA256SUMS")) {
    $hash, $name = $line -split '\s+', 2
    if (-not $name) { continue }
    $file = Join-Path $root ("sdk\" + (Split-Path -Leaf $name.TrimStart('*')))
    if ((Get-FileHash $file -Algorithm SHA256).Hash -ne $hash) { throw "$file differs from sdk\SHA256SUMS" }
}

# 2. DLLs
$vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
if (-not (Test-Path $vswhere)) { throw "vswhere.exe not found: install Visual Studio 2022 with 'Desktop development with C++'." }
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw "No Visual Studio 2022 with the C++ x64 tools found." }
$msbuild = Join-Path $vs "MSBuild\Current\Bin\MSBuild.exe"
$parallel = if ($LowPriority) { @("/m:1", "/nr:false", "/p:CL_MPCount=1") } else { @("/m") }
foreach ($name in "dinput8", "esl_core", "esl_shroudtopia") {
    Invoke-Checked "MSBuild $name.dll" {
        & $msbuild "$name.vcxproj" /p:Configuration=Release /p:Platform=x64 /nologo /v:minimal @parallel
    }
}

# Compiler environment for the tests and dumpbin.
$env:PATH = "$env:PATH;" + (Split-Path $vswhere)
$vcvars = Join-Path $vs "VC\Auxiliary\Build\vcvars64.bat"
cmd /d /c "`"$vcvars`" >nul && set" | ForEach-Object {
    if ($_ -match '^([^=]+)=(.*)$') { Set-Item -LiteralPath "env:$($Matches[1])" -Value $Matches[2] }
}

# 3. Checks
Step "imports, exports, version, paths"
$expected = @{ "dinput8" = "KERNEL32.dll"; "esl_core" = "KERNEL32.dll" }
foreach ($name in "dinput8", "esl_core", "esl_shroudtopia") {
    $dll = Join-Path $bin "$name.dll"
    if ((Get-Item $dll).VersionInfo.FileVersion -ne $version) { throw "$name.dll has another version than version.txt" }
    if ($expected.ContainsKey($name)) {
        $imports = @(dumpbin /nologo /dependents $dll | Where-Object { $_ -match '^\s+\S+\.dll$' } | ForEach-Object { $_.Trim() })
        if (($imports -join ",") -ne $expected[$name]) { throw "$name.dll imports $($imports -join ', ')" }
    }
    $bytes = [System.IO.File]::ReadAllBytes($dll)
    foreach ($text in [System.Text.Encoding]::ASCII.GetString($bytes), [System.Text.Encoding]::Unicode.GetString($bytes)) {
        if ($text -match '[A-Za-z]:\\[A-Za-z0-9_ .-]{2,}') { throw "$name.dll contains the path '$($Matches[0])'" }
        if ($text.IndexOf([Environment]::UserName, [StringComparison]::OrdinalIgnoreCase) -ge 0) { throw "$name.dll contains the user name" }
    }
}
$exports = (dumpbin /nologo /exports (Join-Path $bin "dinput8.dll") | Where-Object { $_ -match '^\s+(\d+)\s+[0-9A-F]+\s+[0-9A-F]+\s+(\S+)' } |
    ForEach-Object { "$($Matches[1])=$($Matches[2])" }) -join " "
$wanted = "1=DirectInput8Create 2=DllCanUnloadNow 3=DllGetClassObject 4=DllRegisterServer 5=DllUnregisterServer 6=GetdfDIJoystick"
if ($exports -ne $wanted) { throw "dinput8.dll exports $exports" }

# 4. Tests
if (-not $SkipTests) {
    New-Item -ItemType Directory -Force $tests | Out-Null
    $common = "/nologo", "/W4", "/WX", "/O2", "/std:c++17", "/utf-8", "/permissive-", "/EHsc", "/DNOMINMAX", "/DUNICODE", "/D_UNICODE",
              "/DESL_VERSION_TEXT=\`"$version\`"", "/Iinclude", "/Fobuild\tests\"
    $core = "files", "foreign", "json", "log", "manifest", "resolve", "safestart", "sha256" | ForEach-Object { "core\$_.cpp" }
    $adapter = "adapter\shroudtopia_host.cpp", "adapter\memory.cpp", "core\files.cpp", "core\json.cpp"
    Invoke-Checked "cl core_test.exe" { cl @common /MT tests\core_test.cpp @core proxy\chain.cpp /Fe:build\tests\core_test.exe }
    Invoke-Checked "cl fakegame.exe" { cl @common /MT tests\fakegame\fakegame.cpp /Fe:build\tests\fakegame.exe /link dinput8.lib }
    Invoke-Checked "cl testmod.dll" { cl @common /MT /LD tests\fakegame\testmod.cpp /Fe:build\tests\testmod.dll }
    Invoke-Checked "cl chain_testmod.dll" { cl @common /MD /LD tests\fakegame\chain_testmod.cpp /Fe:build\tests\chain_testmod.dll }
    Invoke-Checked "cl shroudtopia_testmod.dll" { cl @common /MD /LD tests\fakegame\shroudtopia_testmod.cpp /Fe:build\tests\shroudtopia_testmod.dll }
    Invoke-Checked "cl adapter_probe.exe" { cl @common /MD tests\fakegame\adapter_probe.cpp @adapter /Fe:build\tests\adapter_probe.exe }

    $temp = Join-Path $tests "core"
    if (Test-Path $temp) { Remove-Item $temp -Recurse -Force }
    New-Item -ItemType Directory $temp | Out-Null
    Invoke-Checked "core_test" { & (Join-Path $tests "core_test.exe") $root $temp }
    $python = Get-Command python -ErrorAction SilentlyContinue
    if ($python) { Invoke-Checked "fakegame_test.py" { & $python.Source -I tests\fakegame_test.py } }
    else { Write-Warning "Python not found: the tests with the fake game were skipped." }
}
