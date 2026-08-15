param(
    [string]$UnityEditorPath = $env:UNITY_EDITOR_PATH,
    [int]$TimeoutMinutes = 20
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($UnityEditorPath)) {
    $UnityEditorPath = 'C:\Program Files\Unity\Hub\Editor\2022.3.62f3c1\Editor\Unity.exe'
}
if (-not (Test-Path -LiteralPath $UnityEditorPath)) {
    throw "Unity Editor is unavailable at '$UnityEditorPath'."
}

$build = Join-Path $root 'Build'
New-Item -ItemType Directory -Path $build -Force | Out-Null

function Invoke-UnityTests([string]$platform, [bool]$useGraphics) {
    $semanticName = $platform.ToLowerInvariant()
    $resultPath = Join-Path $build "ci-$semanticName-results.xml"
    $logPath = Join-Path $build "ci-$semanticName.log"
    if (Test-Path -LiteralPath $resultPath) { Remove-Item -LiteralPath $resultPath -Force }
    $arguments = @(
        '-batchmode',
        '-projectPath', $root,
        '-runTests',
        '-testPlatform', $platform,
        '-testResults', $resultPath,
        '-logFile', $logPath
    )
    if (-not $useGraphics) { $arguments = @('-nographics') + $arguments }
    $process = Start-Process -FilePath $UnityEditorPath -ArgumentList $arguments -WindowStyle Hidden -PassThru
    $deadline = (Get-Date).AddMinutes($TimeoutMinutes)
    # Unity creates the result path before the XML is complete on some 2022 LTS runners.
    # Treat a readable test-run node as the completion signal, not mere file existence.
    $run = $null
    while ((Get-Date) -lt $deadline -and -not $process.HasExited -and $null -eq $run) {
        Start-Sleep -Milliseconds 500
        $process.Refresh()
        if (Test-Path -LiteralPath $resultPath) {
            try {
                [xml]$candidate = Get-Content -LiteralPath $resultPath
                $run = $candidate.SelectSingleNode('/test-run')
            }
            catch { $run = $null }
        }
    }
    if ($null -eq $run) {
        if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force }
        throw "Unity $platform verification did not produce a result report."
    }
    if ($null -eq $run -or $run.GetAttribute('result') -ne 'Passed' -or [int]$run.GetAttribute('total') -le 0) {
        if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force }
        throw "Unity $platform verification failed or discovered no tests. See '$resultPath'."
    }
    if (Select-String -LiteralPath $logPath -Pattern 'warning CS\d+' -Quiet) {
        if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force }
        throw "Unity $platform compilation emitted C# warnings. See '$logPath'."
    }
    if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force }
}

Invoke-UnityTests 'EditMode' $true
& (Join-Path $PSScriptRoot 'Verify-UnityAssemblyProjects.ps1')
Invoke-UnityTests 'PlayMode' $true
Write-Output 'Unity verification passed.'
