param([int]$Ticks = 2000)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    dotnet build ProjectSim.sln
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    dotnet run --no-build --project tests/ProjectSim.Tests
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
    New-Item -ItemType Directory -Force artifacts | Out-Null
    foreach ($config in Get-ChildItem experiments/*.json | Sort-Object Name) {
        $result = Join-Path artifacts ($config.BaseName + '-result.json')
        dotnet run --no-build --project src/ProjectSim.Cli -- --config $config.FullName --ticks $Ticks --output $result
        if ($LASTEXITCODE -ne 0) { throw "Experiment $($config.Name) failed" }
    }
} finally { Pop-Location }
