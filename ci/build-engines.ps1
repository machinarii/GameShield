param(
    [string]$UnityEditor = $env:UNITY_EDITOR_PATH,
    [string]$UnrealRoot = $env:UNREAL_ENGINE_ROOT,
    [string]$UnrealTestProject = $env:GAMESHIELD_UNREAL_TEST_PROJECT
)
$ErrorActionPreference = 'Stop'
$Repository = Split-Path $PSScriptRoot -Parent
$BuildDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ('gameshield-engines-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $BuildDirectory | Out-Null
if (-not $UnityEditor -and -not $UnrealRoot) { throw 'Supply UnityEditor or UnrealRoot.' }
if ($UnityEditor) {
    if (-not (Test-Path $UnityEditor)) { throw 'UnityEditor does not exist.' }
    $Project = Join-Path $BuildDirectory 'UnityChecks'
    foreach ($Directory in @('Assets', 'Packages', 'ProjectSettings')) {
        New-Item -ItemType Directory -Path (Join-Path $Project $Directory) -Force | Out-Null
    }
    $Package = (Join-Path $Repository 'runtime-sdk/unity/com.gameshield.runtime').Replace('\', '/')
    $Manifest = @{
        dependencies = @{
            'com.unity.test-framework' = '1.1.33'
            'com.gameshield.runtime' = "file:$Package"
        }
        testables = @('com.gameshield.runtime')
    } | ConvertTo-Json -Depth 4
    [System.IO.File]::WriteAllText((Join-Path $Project 'Packages/manifest.json'), $Manifest)
    $Results = Join-Path $BuildDirectory 'unity-results.xml'
    $Log = Join-Path $BuildDirectory 'unity.log'
    & $UnityEditor -batchmode -nographics -projectPath $Project -runTests -testPlatform EditMode -testResults $Results -logFile $Log | Out-Host
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $Results)) { throw "Unity failed. See $Log" }
    [xml]$Report = Get-Content $Results
    if ([int]$Report.'test-run'.failed -ne 0 -or [int]$Report.'test-run'.passed -lt 1) { throw "Unity tests failed or none ran. See $Results" }
    Write-Host "Unity tests passed: $Results"
}
if ($UnrealRoot) {
    $Automation = Join-Path $UnrealRoot 'Engine/Build/BatchFiles/RunUAT.bat'
    if (-not (Test-Path $Automation)) { throw 'Unreal RunUAT.bat does not exist.' }
    $Plugin = Join-Path $Repository 'runtime-sdk/unreal/GameShield/GameShield.uplugin'
    $Package = Join-Path $BuildDirectory 'UnrealPlugin'
    & $Automation BuildPlugin "-Plugin=$Plugin" "-Package=$Package" -TargetPlatforms=Win64 | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Unreal plugin build failed.' }
    Write-Host "Unreal plugin built: $Package"
    if ($UnrealTestProject) {
        if (-not (Test-Path $UnrealTestProject)) { throw 'UnrealTestProject does not exist.' }
        # The supplied host must already contain and build this version of the plugin.
        $Editor = Join-Path $UnrealRoot 'Engine/Binaries/Win64/UnrealEditor-Cmd.exe'
        $Reports = Join-Path $BuildDirectory 'unreal-reports'
        & $Editor $UnrealTestProject '-ExecCmds=Automation RunTests GameShield' '-TestExit=Automation Test Queue Empty' "-ReportExportPath=$Reports" -unattended -nullrhi -nosplash | Out-Host
        if ($LASTEXITCODE -ne 0) { throw 'Unreal automation failed.' }
        $Index = Join-Path $Reports 'index.json'
        if (-not (Test-Path $Index)) { throw 'Unreal produced no automation report.' }
        $Result = Get-Content $Index -Raw | ConvertFrom-Json
        if ($Result.failed -gt 0 -or ($Result.succeeded + $Result.succeededWithWarnings) -lt 1) { throw 'Unreal tests failed or none ran.' }
        Write-Host "Unreal tests passed: $Reports"
    } else {
        Write-Host 'Unreal automation was not run; supply a compiled UnrealTestProject containing this plugin.'
    }
}
Write-Host "Engine build output: $BuildDirectory"
