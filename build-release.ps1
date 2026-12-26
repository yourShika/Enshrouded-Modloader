<#
.SYNOPSIS
  Builds the loader (Release x64), runs the offline tests and packs the release zips.

.DESCRIPTION
  Needs Visual Studio 2022 with the v143 toolset; docs\building.md names the rest. No download, no window,
  nothing is written outside this folder. Steps:
    1. sdk\SHA256SUMS must fit
    2. MSBuild: dinput8.dll, esl_core.dll, esl_shroudtopia.dll, esl_overlay.dll -> build\bin
    3. checks of the DLLs: imports, ordinals, version, no local paths
    4. tests: core_test.exe and tests\fakegame_test.py (needs Python 3.8 or newer)
    5. dist\ESL-Loader-v<version>-client.zip, -server.zip and, with -LootMagnetServer, -server-loot-magnet.zip
    6. launcher\build-launcher.ps1: the programs with the .NET runtime in launcher\out, client and server zip in "pakete"
    7. dist\ESL-Loader-v<version>-portable.zip and, with installer\build-msi.ps1, -x64.msi
  Every file in dist gets a .sha256.txt.

.PARAMETER LowPriority  One compiler process at idle priority, for example while the game runs.
.PARAMETER SkipTests    Build, check and pack only.
.PARAMETER NoZip        Do not pack and do not build the programs.
.PARAMETER NoMsi        Everything but the MSI, for a PC without WiX.
.PARAMETER LootMagnetServer  Enshrouded-Loot-Magnet-Server-v<version>-esl.zip. Without it the ready-made package
                        for a server is left out.
#>
[CmdletBinding()]
param([switch]$LowPriority, [switch]$SkipTests, [switch]$NoZip, [switch]$NoMsi, [string]$LootMagnetServer)

$ErrorActionPreference = "Stop"
if ($LootMagnetServer) { $LootMagnetServer = (Resolve-Path $LootMagnetServer).ProviderPath }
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
# The type keeps a list of one entry: PowerShell would pass a plain text letter by letter.
[string[]]$parallel = if ($LowPriority) { @("/m:1", "/nr:false", "/p:CL_MPCount=1") } else { @("/m") }
foreach ($name in "dinput8", "esl_core", "esl_shroudtopia", "esl_overlay") {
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
# dotnet would take it as a property and put the launcher into other folders than its tests expect.
Remove-Item env:Platform -ErrorAction SilentlyContinue

# 3. Checks
Step "imports, exports, version, paths"
$expected = @{ "dinput8" = "KERNEL32.dll"; "esl_core" = "KERNEL32.dll"; "esl_overlay" = "GDI32.dll,KERNEL32.dll" }
foreach ($name in "dinput8", "esl_core", "esl_shroudtopia", "esl_overlay") {
    $dll = Join-Path $bin "$name.dll"
    if ((Get-Item $dll).VersionInfo.FileVersion -ne $version) { throw "$name.dll has another version than version.txt" }
    if ($expected.ContainsKey($name)) {
        $imports = @(dumpbin /nologo /dependents $dll | Where-Object { $_ -match '^\s+\S+\.dll$' } | ForEach-Object { $_.Trim() })
        if (($imports -join ",") -ne $expected[$name]) { throw "$name.dll imports $($imports -join ', ')" }
    }
    $bytes = [System.IO.File]::ReadAllBytes($dll)
    foreach ($text in [System.Text.Encoding]::ASCII.GetString($bytes), [System.Text.Encoding]::Unicode.GetString($bytes)) {
        if ($text -match '\?A0x[0-9a-f]{8}') { throw "$name.dll contains '$($Matches[0])', a hash of the build folder" }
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
    $core = "files", "foreign", "gamebuild", "host", "json", "log", "manifest", "menu_note", "resolve", "safestart", "sha256", "status" | ForEach-Object { "core\$_.cpp" }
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

if ($NoZip) { return }

# 5. Packages of the loader
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$dist = Join-Path $root "dist"
New-Item -ItemType Directory -Force $dist | Out-Null
# No package of an older build may lie next to the new ones.
Remove-Item (Join-Path $dist "ESL-Loader-v*")

# Fixed time stamp and line ends (.gitattributes): the same sources give the same bytes, also without git.
$stamp = [DateTimeOffset]::new(2026, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
function Get-Text([string[]]$files, [string]$newLine = "`r`n") {
    $parts = foreach ($file in $files) { [System.IO.File]::ReadAllText((Join-Path $root $file)).Replace("`r`n", "`n").Trim() }
    $text = ($parts -join ("`n`n" + "-" * 78 + "`n`n")).Replace("@VERSION@", $version) + "`n"
    return ,[System.Text.UTF8Encoding]::new($false).GetBytes($text.Replace("`n", $newLine))
}
function Write-Sum([string]$file) {
    $hash = (Get-FileHash (Join-Path $dist $file) -Algorithm SHA256).Hash.ToLowerInvariant()
    $sums = [System.IO.Path]::GetFileNameWithoutExtension($file) + ".sha256.txt"
    [System.IO.File]::WriteAllText((Join-Path $dist $sums), "$hash  $file`n")
    Write-Host "   $file $hash"
}
function New-Package([string]$name, [System.Collections.IDictionary]$entries) {
    $archive = [System.IO.Compression.ZipFile]::Open((Join-Path $dist "$name.zip"), "Create")
    try {
        foreach ($path in $entries.Keys) {
            $entry = $archive.CreateEntry($path, "Optimal")
            $entry.LastWriteTime = $stamp
            $stream = $entry.Open()
            try { $stream.Write($entries[$path], 0, $entries[$path].Length) } finally { $stream.Dispose() }
        }
    } finally { $archive.Dispose() }
    Write-Sum "$name.zip"
}
# Path in the package to content, for a whole folder.
function Add-Folder([System.Collections.IDictionary]$entries, [string]$folder) {
    foreach ($file in Get-ChildItem $folder -File -Recurse | Sort-Object FullName) {
        $entries[$file.FullName.Substring($folder.Length + 1).Replace("\", "/")] = [System.IO.File]::ReadAllBytes($file.FullName)
    }
}
function Get-LoaderFiles {
    [ordered]@{
        "dinput8.dll"                    = [System.IO.File]::ReadAllBytes((Join-Path $bin "dinput8.dll"))
        "esl/loader/esl_core.dll"        = [System.IO.File]::ReadAllBytes((Join-Path $bin "esl_core.dll"))
        "esl/loader/esl_shroudtopia.dll" = [System.IO.File]::ReadAllBytes((Join-Path $bin "esl_shroudtopia.dll"))
        "esl/loader/foreign.json"        = Get-Text "loader\foreign.json" "`n"
        "esl/loader/LICENSES.txt"        = Get-Text "LICENSE", "include\SHROUDTOPIA-NOTICE.md"
    }
}

Step "packages of the loader"
foreach ($side in "client", "server") {
    $entries = Get-LoaderFiles
    if ($side -eq "client") {
        # The line in the main menu. A server has none.
        $entries["esl/loader/overlay/esl_overlay.dll"] = [System.IO.File]::ReadAllBytes((Join-Path $bin "esl_overlay.dll"))
        $entries["esl/loader/LICENSES.txt"] = Get-Text "LICENSE", "include\SHROUDTOPIA-NOTICE.md", "overlay\NOTICE.md"
        $entries["esl/loader/overlay/esl_overlay.json"] = Get-Text "overlay\esl_overlay.json" "`n"
    }
    $entries["ESL-Loader-ANLEITUNG.txt"] = Get-Text "loader\ANLEITUNG-$side.txt"
    New-Package "ESL-Loader-v$version-$side" $entries
}
if ($LootMagnetServer) {
    # Loader, mod and settings together. The files of the mod must be those that its list names.
    $entries = Get-LoaderFiles
    $archive = [System.IO.Compression.ZipFile]::OpenRead($LootMagnetServer)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $files = [ordered]@{}
        foreach ($entry in $archive.Entries) {
            $memory = [System.IO.MemoryStream]::new()
            $stream = $entry.Open()
            try { $stream.CopyTo($memory) } finally { $stream.Dispose() }
            $files[$entry.FullName] = $memory.ToArray()
        }
    } finally { $archive.Dispose() }
    if (-not $files.Contains("esl.mod.json")) { throw "$LootMagnetServer is not a package for ESL Loader" }
    $manifest = [System.Text.Encoding]::UTF8.GetString($files["esl.mod.json"]) | ConvertFrom-Json
    if ($manifest.id -ne "loot_mod_server") { throw "$LootMagnetServer contains '$($manifest.id)', not loot_mod_server" }
    $listed = @($manifest.files.PSObject.Properties)
    if ($listed.Count + 1 -ne $files.Count) { throw "$LootMagnetServer contains other files than its list" }
    foreach ($file in $listed) {
        $hash = if ($files.Contains($file.Name)) { [BitConverter]::ToString($sha.ComputeHash($files[$file.Name])).Replace("-", "") }
        if ($hash -ne $file.Value) { throw "$LootMagnetServer`: wrong checksum of $($file.Name)" }
    }
    foreach ($name in $files.Keys) { $entries["esl/mods/loot_mod_server/$name"] = $files[$name] }
    Add-Folder $entries (Join-Path $root "installer\server-loot-magnet")
    $entries["ANLEITUNG.txt"] = Get-Text "loader\ANLEITUNG-server-loot-magnet.txt"
    New-Package "ESL-Loader-v$version-server-loot-magnet" $entries
} else { Write-Host "   without -LootMagnetServer: no package server-loot-magnet" }

# 6. Programs
$programs = Join-Path $root "launcher\out"
Invoke-Checked "launcher\build-launcher.ps1" { $global:LASTEXITCODE = 0; & (Join-Path $root "launcher\build-launcher.ps1") -LowPriority:$LowPriority -SkipTests:$SkipTests }
$bundled = New-Item -ItemType Directory (Join-Path $programs "pakete")
foreach ($side in "client", "server") { Copy-Item (Join-Path $dist "ESL-Loader-v$version-$side.*") $bundled }
[System.IO.File]::WriteAllBytes((Join-Path $programs "ANLEITUNG.txt"), (Get-Text "loader\ANLEITUNG-launcher.txt"))
[System.IO.File]::WriteAllBytes((Join-Path $programs "LICENSES.txt"), (Get-Text "LICENSE", "loader\NOTICE-dotnet.txt"))

# 7. Packages of the programs
Step "packages of the programs"
$entries = [ordered]@{}
Add-Folder $entries $programs
New-Package "ESL-Loader-v$version-portable" $entries
if (-not $NoMsi) {
    $msi = "ESL-Loader-v$version-x64.msi"
    Invoke-Checked "installer\build-msi.ps1" { & (Join-Path $root "installer\build-msi.ps1") -Version $version -Source $programs -Out (Join-Path $dist $msi) }
    Write-Sum $msi
}
