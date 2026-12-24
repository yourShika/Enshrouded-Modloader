<#
.SYNOPSIS
  Builds the launcher and runs its tests. No window, no download, no access to a real installation.

.PARAMETER Filter    Parts of test names, or "criterion=4".
.PARAMETER Baseline  Folder with copies of the user's own old files (shroudtopia.json, mods\...). Only
                     read. Without it the tests that need it are skipped, and the output says so.
.PARAMETER ResolveCases  Other folder with the shared cases, for example of another worktree.
.PARAMETER NoBuild   Use the programs of the last build.
.PARAMETER LowPriority  Idle priority, for example while the game runs.
#>
param([string[]]$Filter = @(), [string]$Baseline = $env:ESL_BASELINE, [string]$ResolveCases = $env:ESL_RESOLVE_CASES, [switch]$NoBuild, [switch]$LowPriority)
$ErrorActionPreference = "Stop"
if ($LowPriority) { (Get-Process -Id $PID).PriorityClass = "Idle" }
if (-not $NoBuild) {
    & (Join-Path $PSScriptRoot "build.ps1")
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
$env:ESL_BASELINE = $Baseline
$env:ESL_RESOLVE_CASES = $ResolveCases
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
& (Join-Path $PSScriptRoot "tests\Esl.Tests\bin\Release\net8.0\Esl.Tests.exe") @Filter
exit $LASTEXITCODE
