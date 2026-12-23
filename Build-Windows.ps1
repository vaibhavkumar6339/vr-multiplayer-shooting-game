param(
    [string]$UnityPath = "C:\Program Files\Unity\Hub\Editor\2022.3.62f2\Editor\Unity.exe",
    [string]$OutputPath = "$PSScriptRoot\Build\AdvancedVRShootingRange.exe"
)

$projectPath = (Resolve-Path $PSScriptRoot).Path
$outputDirectory = Split-Path -Parent $OutputPath
New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null

& $UnityPath -batchmode -nographics -quit -projectPath $projectPath `
    -buildWindowsPlayer $OutputPath -logFile "$projectPath\Build\build.log"
exit $LASTEXITCODE
