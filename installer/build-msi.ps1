<#
.SYNOPSIS
  Packs a finished program folder as an MSI and checks it without installing it.

.DESCRIPTION
  Needs WiX 6.0.2 and its UI extension on this PC; nothing is downloaded. build-release.ps1 calls this script.
  The check: the rules of Windows Installer (ICE), then an unpacked copy (msiexec /a) with the same files, and
  esl.exe of this copy starts without an installed .NET.

.PARAMETER Source  Folder with EslLoader.exe, esl.exe, the .NET runtime, pakete\ and licenses\.
.PARAMETER Out     The MSI file to write.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Version, [Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot
$wix = "6.0.2"
# Whole paths with backslashes: the comparison below and msiexec need them.
$Source = (Resolve-Path $Source).ProviderPath.TrimEnd("\")
$Out = [System.IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out))
if (-not (Get-Command wix -ErrorAction SilentlyContinue) -or (& wix --version) -notmatch "^$([regex]::Escape($wix))\b") { throw "WiX $wix not found. See docs\building.md." }
if (-not (& wix extension list -g | Where-Object { $_ -eq "WixToolset.UI.wixext $wix" })) { throw "WixToolset.UI.wixext $wix not found. See docs\building.md." }
# EslLoader.wxs names the folders one by one.
$folders = (Get-ChildItem $Source -Directory -Recurse | ForEach-Object { $_.FullName.Substring($Source.Length + 1) } | Sort-Object) -join ", "
if ($folders -ne "licenses, pakete") { throw "Folders in the program folder: $folders. EslLoader.wxs does not know all of them." }

$work = Join-Path $root "build\msi"
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory $work | Out-Null
& wix build (Join-Path $PSScriptRoot "EslLoader.wxs") -loc (Join-Path $PSScriptRoot "EslLoader.de.wxl") -culture de-DE -arch x64 `
    -ext "WixToolset.UI.wixext/$wix" -d "Version=$Version" -d "SourceDir=$Source" -d "PictureDir=$PSScriptRoot" `
    -d "IconFile=$(Join-Path $root 'launcher\Esl.Launcher\app.ico')" -intermediatefolder (Join-Path $work "obj") -pdbtype none -o $Out
if ($LASTEXITCODE -ne 0) { throw "wix build failed (exit code $LASTEXITCODE)" }

# ICE38 and ICE91 want one registry value per file for profiles that move between PCs. This folder never moves.
# ICE61 remarks that the same version may be installed again, which is wanted.
& wix msi validate $Out -sice ICE38 -sice ICE61 -sice ICE91 -intermediateFolder (Join-Path $work "ice")
if ($LASTEXITCODE -ne 0) { throw "wix msi validate failed (exit code $LASTEXITCODE)" }

$copy = Join-Path $work "copy"
$process = Start-Process msiexec.exe -ArgumentList "/a `"$Out`" /qn TARGETDIR=`"$copy`" /L*v `"$work\msiexec.log`"" -Wait -PassThru -WindowStyle Hidden
if ($process.ExitCode -ne 0) { throw "msiexec /a failed (exit code $($process.ExitCode)), see $work\msiexec.log" }
$unpacked = Split-Path (Get-ChildItem $copy -Recurse -Filter EslLoader.exe | Select-Object -First 1 -ExpandProperty FullName)
function Get-Hashes([string]$folder) {
    Get-ChildItem $folder -File -Recurse | ForEach-Object { $_.FullName.Substring($folder.Length + 1) + " " + (Get-FileHash $_.FullName -Algorithm SHA256).Hash } | Sort-Object
}
$expected = @(Get-Hashes $Source)
$found = @(Get-Hashes $unpacked)
$difference = Compare-Object $expected $found
if ($difference) { throw "The MSI has other files than the program folder: $(($difference.InputObject | Select-Object -First 5) -join '; ')" }

$before = $env:DOTNET_ROOT
$env:DOTNET_ROOT = New-Item -ItemType Directory (Join-Path $work "empty")
try { $answer = & (Join-Path $unpacked "esl.exe") --version } finally { $env:DOTNET_ROOT = $before }
if ($LASTEXITCODE -ne 0 -or $answer -ne "ESL Loader $Version") { throw "esl.exe from the MSI says '$answer' (exit code $LASTEXITCODE)" }
Write-Host ("   MSI: {0} files with the right checksums, esl.exe answers '{1}'" -f $expected.Count, $answer)
Remove-Item $copy -Recurse -Force
