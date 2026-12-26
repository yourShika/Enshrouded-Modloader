<#
.SYNOPSIS
  Builds the launcher and runs its tests. No window, no download, no access to a real installation.

.PARAMETER Filter    Parts of test names, or "criterion=4". The pages are then not drawn.
.PARAMETER Scenes    Draw only these areas, for example "mods,help": mods, mod-settings, others, server-overview,
                     server-settings, help, journeys. The tests then only run with a filter.
.PARAMETER Baseline  Folder with copies of the user's own old files (shroudtopia.json, mods\...). Only
                     read. Without it the tests that need it are skipped, and the output says so.
.PARAMETER ResolveCases  Other folder with the shared cases, for example of another worktree.
.PARAMETER Previews  Folder for the pictures of all pages. Its old pictures are deleted.
.PARAMETER PreviewSettings  A real esl.settings.json of the minimap for these pictures.
.PARAMETER NoBuild   Use the programs of the last build.
.PARAMETER LowPriority  Idle priority, for example while the game runs.
#>
param([string[]]$Filter = @(), [string]$Scenes, [string]$Baseline = $env:ESL_BASELINE, [string]$ResolveCases = $env:ESL_RESOLVE_CASES, [string]$Previews = (Join-Path $PSScriptRoot "out\previews"), [string]$PreviewSettings, [switch]$NoBuild, [switch]$LowPriority)
$ErrorActionPreference = "Stop"
if ($LowPriority) { (Get-Process -Id $PID).PriorityClass = "Idle" }
if (-not $NoBuild) {
    & (Join-Path $PSScriptRoot "build.ps1")
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
$env:ESL_BASELINE = $Baseline
$env:ESL_RESOLVE_CASES = $ResolveCases
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
if (-not $Scenes -or $Filter.Count -gt 0) {
    & (Join-Path $PSScriptRoot "tests\Esl.Tests\bin\Release\net10.0\Esl.Tests.exe") @Filter
    if ($LASTEXITCODE -ne 0 -or (-not $Scenes -and $Filter.Count -gt 0)) { exit $LASTEXITCODE }
}
Write-Host "Pages, drawn in memory:"
$arguments = @(if ($Scenes) { "--only", $Scenes }) + @($Previews) + @($PreviewSettings | Where-Object { $_ })
& (Join-Path $PSScriptRoot "tests\Esl.Views\bin\Release\net10.0-windows\Esl.Views.exe") @arguments
exit $LASTEXITCODE
