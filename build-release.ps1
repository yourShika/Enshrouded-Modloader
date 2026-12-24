param([switch]$LowPriority)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
foreach ($name in "dinput8", "esl_core", "esl_shroudtopia") {
  & "$vs\MSBuild\Current\Bin\MSBuild.exe" "$root\$name.vcxproj" /p:Configuration=Release /p:Platform=x64 /nologo /v:minimal /m:1 /nr:false
  if ($LASTEXITCODE -ne 0) { exit 1 }
}
