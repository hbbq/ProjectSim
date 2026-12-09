param([string]$BaseUrl = 'http://127.0.0.1:5271')
$ErrorActionPreference = 'Stop'
function State { Invoke-RestMethod "$BaseUrl/api/state" }
function Post($path, $body) { Invoke-RestMethod "$BaseUrl/api/$path" -Method Post -ContentType 'application/json' -Body ($body | ConvertTo-Json -Depth 20) }
function Assert($condition, $message) { if (-not $condition) { throw $message } }
$presets = Invoke-RestMethod "$BaseUrl/api/presets"
$config = ($presets | Where-Object name -eq 'Mixed food sources').config
$initial = Post reset $config
try {
    Start-Sleep -Milliseconds 150
    Assert ((State).tick -eq 0) 'Paused world advanced'
    Assert ($initial.config.experiment -eq 'PopulationDynamics' -and @($initial.sources.foodType | Sort-Object -Unique).Count -eq 2) 'Expected a mixed ecosystem'
    $step = Post control @{command='step'}
    Assert ($step.tick -eq 1 -and -not $step.isRunning) 'Step did not advance exactly once and pause'
    $null = Post control @{command='start';speed=100}
    Start-Sleep -Milliseconds 150
    $paused = Post control @{command='pause'}
    Assert ($paused.tick -gt 1) 'Running world did not advance'
    Start-Sleep -Milliseconds 150
    Assert ((State).tick -eq $paused.tick) 'Pause did not freeze tick'
    $reset = Post reset $config
    Assert ($reset.tick -eq 0 -and -not $reset.isRunning) 'Reset did not pause at zero'
    Assert (($reset.animals | ConvertTo-Json -Depth 10 -Compress) -eq ($initial.animals | ConvertTo-Json -Depth 10 -Compress)) 'Reset did not replay animals'
    Assert (($reset.sources | ConvertTo-Json -Depth 10 -Compress) -eq ($initial.sources | ConvertTo-Json -Depth 10 -Compress)) 'Reset did not replay food sources'
    $invalid = $config | ConvertTo-Json -Depth 20 | ConvertFrom-Json
    $invalid.width = -1
    $rejected = $false
    try { $null = Post reset $invalid } catch { $rejected = [int]$_.Exception.Response.StatusCode -eq 400 }
    Assert $rejected 'Invalid reset did not return 400'
    Assert ((State).config.width -eq $config.width) 'Invalid reset changed world'
    Write-Output 'PASS API pause, step, start, speed, deterministic reset, invalid configuration'
} finally {
    $null = Post control @{command='speed';speed=1}
    $null = Post reset $config
}
