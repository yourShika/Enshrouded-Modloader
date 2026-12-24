<#
.SYNOPSIS
  Builds the projects of the launcher with one process and without network access.

.PARAMETER Project  The default needs all others and builds them, too.
#>
param([string]$Project = "tests/Esl.Views/Esl.Views.csproj", [string]$Configuration = "Release")
$ErrorActionPreference = "Stop"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"
$env:DOTNET_CLI_UI_LANGUAGE = "en"
Push-Location $PSScriptRoot
try {
    & dotnet build $Project -c $Configuration -m:1 -nodeReuse:false -v:minimal
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
} finally { Pop-Location }
