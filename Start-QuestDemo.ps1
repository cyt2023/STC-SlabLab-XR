$ErrorActionPreference = 'Stop'

$adb = 'D:\untiy\2022.3.62f3\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe'
$python = 'D:\python\python.exe'
$matPlotRoot = Join-Path $PSScriptRoot 'Services\MatPlotAgent'
$matPlotHealthUrl = 'http://127.0.0.1:8010/health'
$s4dHealthUrl = 'http://127.0.0.1:8020/health'

function Test-MatPlotAgent {
    try {
        $result = Invoke-RestMethod -Uri $matPlotHealthUrl -TimeoutSec 2
        return $result.status -eq 'ok'
    }
    catch {
        return $false
    }
}

function Test-S4DService {
    try {
        $result = Invoke-RestMethod -Uri $s4dHealthUrl -TimeoutSec 2
        return $result.status -eq 'ok'
    }
    catch {
        return $false
    }
}

if (-not (Test-MatPlotAgent)) {
    $env:MATPLOT_API_HOST = '127.0.0.1'
    $env:MATPLOT_API_PORT = '8010'
    # Full Matrix code generation is text-only. Keep the fast code model
    # independent from the vision model used later for the Findings digest.
    if (-not $env:MATPLOT_CODE_MODEL) {
        $env:MATPLOT_CODE_MODEL = 'qwen-flash'
    }
    if (-not $env:MATPLOT_SUMMARY_MODEL) {
        $env:MATPLOT_SUMMARY_MODEL = 'qwen-vl-max'
    }
    # A 3x3 Full Matrix consists of nine independent MatPlotAgent jobs.
    # Run them together on the PC; Quest still receives each texture lazily.
    $env:MATPLOT_MAX_CONCURRENT = '9'
    Start-Process -FilePath $python -ArgumentList 'api_server.py' -WorkingDirectory $matPlotRoot -WindowStyle Hidden

    $ready = $false
    for ($attempt = 0; $attempt -lt 15; $attempt++) {
        Start-Sleep -Milliseconds 500
        if (Test-MatPlotAgent) {
            $ready = $true
            break
        }
    }
    if (-not $ready) {
        throw 'MatPlotAgent did not become healthy on port 8010.'
    }
}

if (-not (Test-S4DService)) {
    $env:S4D_MATPLOT_SUBMIT_CONCURRENCY = '9'
    # Keep Quest voice input usable even when the cloud speech account has no
    # remaining quota. The multilingual base model is cached on this PC after
    # its first use and handles both Chinese and English task prompts.
    $env:VOICE_LOCAL_FIRST = '1'
    $env:VOICE_LOCAL_MODEL = 'base'
    Start-Process -FilePath $python `
        -ArgumentList '-m', 'uvicorn', 'Services.S4DAnalysisService.app:app', '--host', '127.0.0.1', '--port', '8020' `
        -WorkingDirectory $PSScriptRoot `
        -WindowStyle Hidden

    $ready = $false
    for ($attempt = 0; $attempt -lt 15; $attempt++) {
        Start-Sleep -Milliseconds 500
        if (Test-S4DService) {
            $ready = $true
            break
        }
    }
    if (-not $ready) {
        throw 'S4D analysis service did not become healthy on port 8020.'
    }
}

& $adb start-server | Out-Null
& $adb reverse tcp:8010 tcp:8010 | Out-Null
& $adb reverse tcp:8020 tcp:8020 | Out-Null
& $adb shell am force-stop com.volumestcube.quest | Out-Null
& $adb shell monkey -p com.volumestcube.quest -c android.intent.category.LAUNCHER 1 | Out-Null

Write-Host 'Quest demo started.' -ForegroundColor Green
Write-Host 'MatPlotAgent: OK  http://127.0.0.1:8010'
Write-Host 'S4D analysis: OK  http://127.0.0.1:8020'
Write-Host 'ADB reverse:   Quest tcp:8010 -> PC tcp:8010'
Write-Host 'ADB reverse:   Quest tcp:8020 -> PC tcp:8020'
Write-Host 'App:           com.volumestcube.quest'
