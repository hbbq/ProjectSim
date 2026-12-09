param([int]$Ticks = 2000)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    dotnet build ProjectSim.sln
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    dotnet run --no-build --project tests/ProjectSim.Tests
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
    New-Item -ItemType Directory -Force artifacts | Out-Null
    foreach ($name in @('abundant','starvation','competition')) {
        dotnet run --no-build --project src/ProjectSim.Cli -- --config "experiments/$name.json" --ticks $Ticks --output "artifacts/$name-result.json"
        if ($LASTEXITCODE -ne 0) { throw "Experiment $name failed" }
    }
} finally { Pop-Location }
