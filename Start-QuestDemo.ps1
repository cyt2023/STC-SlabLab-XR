$ErrorActionPreference = 'Stop'

$adb = 'D:\untiy\2022.3.62f3\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe'
$python = 'D:\python\python.exe'
$matPlotRoot = 'C:\Users\cyt\Desktop\matplotagent\MatPlotAgent'
$healthUrl = 'http://127.0.0.1:8010/health'

function Test-MatPlotAgent {
    try {
        $result = Invoke-RestMethod -Uri $healthUrl -TimeoutSec 2
        return $result.status -eq 'ok'
    }
    catch {
        return $false
    }
}

if (-not (Test-MatPlotAgent)) {
    $env:MATPLOT_API_HOST = '127.0.0.1'
    $env:MATPLOT_API_PORT = '8010'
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

& $adb start-server | Out-Null
& $adb reverse tcp:8010 tcp:8010 | Out-Null
& $adb shell am force-stop com.volumestcube.quest | Out-Null
& $adb shell monkey -p com.volumestcube.quest -c android.intent.category.LAUNCHER 1 | Out-Null

Write-Host 'Quest demo started.' -ForegroundColor Green
Write-Host 'MatPlotAgent: OK  http://127.0.0.1:8010'
Write-Host 'ADB reverse:   Quest tcp:8010 -> PC tcp:8010'
Write-Host 'App:           com.volumestcube.quest'
