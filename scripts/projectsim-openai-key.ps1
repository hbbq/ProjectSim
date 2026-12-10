[CmdletBinding()]
param([ValidateSet('Provision', 'Validate', 'Rotate')][string]$Action = 'Provision')
$ErrorActionPreference = 'Stop'
$workspace = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
. (Join-Path $workspace '.bq\openai\credentials.ps1')
if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT -or !$env:LOCALAPPDATA) {
    throw 'Provision the historian credential in the Windows account that runs ProjectSim.'
}
$directory = Join-Path $env:LOCALAPPDATA 'BQ\OpenAI'
$path = Join-Path $directory 'ProjectSim.clixml'

function Assert-DedicatedKey([Security.SecureString]$Secret) {
    $candidate = [Net.NetworkCredential]::new('', $Secret).Password
    try {
        if ($candidate -cnotmatch '\Ask-[-A-Za-z0-9._~+/]+=*\z') {
            throw 'The value is not an OpenAI API key. Use your terminal Paste command to enter the full dedicated ProjectSim key beginning with sk-.'
        }
        foreach ($scope in @('Process', 'User', 'Machine')) {
            $other = [Environment]::GetEnvironmentVariable('OPENAI_API_KEY', $scope)
            if ($other -and [string]::Equals($candidate, $other.Trim(), [StringComparison]::Ordinal)) {
                throw 'The historian requires its own ProjectSim project key.'
            }
        }
        foreach ($project in Get-BqOpenAIProjects) {
            if (!(Test-Path -LiteralPath (Get-BqOpenAIKeyPath $project))) { continue }
            $existing = Read-BqOpenAIProjectKey -Project $project
            try {
                if ([string]::Equals($candidate, [Net.NetworkCredential]::new('', $existing).Password, [StringComparison]::Ordinal)) {
                    throw 'The historian key matches another BQ project credential.'
                }
            } finally { $existing.Dispose() }
        }
    } finally { $candidate = $null; $other = $null }
}

if ($Action -eq 'Validate') {
    $secret = Read-BqOpenAIKeyFile $path
    try { Assert-DedicatedKey $secret } finally { $secret.Dispose() }
    Write-Host 'ProjectSim credential passed offline validation. Confirm the ProjectSim project in the OpenAI dashboard.'
    return
}
[IO.Directory]::CreateDirectory($directory) | Out-Null
$lock = [IO.File]::Open((Join-Path $directory 'provisioning.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
$secret = $null
$stage = $null
try {
    if ($Action -eq 'Provision' -and (Test-Path -LiteralPath $path)) { throw 'A ProjectSim credential already exists. Use Rotate.' }
    if ($Action -eq 'Rotate') { Assert-BqOpenAIKeyAcl $path }
    $secret = Read-Host 'Enter the dedicated ProjectSim historian API key (masked)' -AsSecureString
    Assert-DedicatedKey $secret
    $stage = Join-Path $directory ('ProjectSim.stage.' + [guid]::NewGuid().ToString('N') + '.clixml')
    [IO.File]::Open($stage, 'CreateNew', 'Write', 'None').Dispose()
    $owner = [Security.Principal.WindowsIdentity]::GetCurrent().User
    $acl = [Security.AccessControl.FileSecurity]::new()
    $acl.SetOwner($owner)
    $acl.SetAccessRuleProtection($true, $false)
    $acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($owner, 'FullControl', 'Allow'))
    Set-Acl -LiteralPath $stage -AclObject $acl
    Export-Clixml -LiteralPath $stage -InputObject $secret
    $roundTrip = Read-BqOpenAIKeyFile $stage
    try {
        if (![string]::Equals([Net.NetworkCredential]::new('', $secret).Password,
                              [Net.NetworkCredential]::new('', $roundTrip).Password, [StringComparison]::Ordinal)) {
            throw 'Credential verification failed.'
        }
    } finally { $roundTrip.Dispose() }
    if ($Action -eq 'Rotate') {
        $backup = Join-Path $directory ('ProjectSim.previous.' + [guid]::NewGuid().ToString('N') + '.clixml')
        [IO.File]::Replace($stage, $path, $backup)
        Write-Host 'Previous protected ProjectSim credential retained alongside the replacement.'
    } else { [IO.File]::Move($stage, $path) }
    Write-Host 'ProjectSim credential saved. The historian detects it automatically.'
} finally {
    if ($secret) { $secret.Dispose() }
    if ($stage -and [IO.File]::Exists($stage)) { [IO.File]::Delete($stage) }
    $lock.Dispose()
}
