param([int]$Ticks = 3000)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    dotnet build ProjectSim.sln
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    dotnet run --no-build --project tests/ProjectSim.Tests
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
    New-Item -ItemType Directory -Force artifacts | Out-Null
    $presets = @('Abundant ecosystem', 'Limited ecosystem', 'Apple competition', 'Mixed food sources')
    foreach ($name in $presets) {
        $slug = $name.ToLowerInvariant().Replace(' ', '-')
        dotnet run --no-build --project src/ProjectSim.Cli -- --preset $name --ticks $Ticks --output "artifacts/$slug-result.json"
        if ($LASTEXITCODE -ne 0) { throw "Experiment $name failed" }
    }
} finally { Pop-Location }
