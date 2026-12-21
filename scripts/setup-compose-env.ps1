param(
    [Parameter(Mandatory)]
    [ValidateNotNullOrEmpty()]
    [string]$DemoPassword
)

$ErrorActionPreference = 'Stop'
$path = Join-Path $PSScriptRoot '..\compose\.env'
if (Test-Path -LiteralPath $path) {
    Write-Output 'compose/.env already exists; left it unchanged.'
    exit 0
}
if ($DemoPassword -match '[\r\n]') { throw 'The local demo password cannot contain a newline.' }

function New-LocalSecret {
    [Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
}

$values = [ordered]@{
    PRIORAUTH_KEYCLOAK_ADMIN_PASSWORD = New-LocalSecret
    PRIORAUTH_DEMO_PASSWORD = $DemoPassword
    PRIORAUTH_INTAKE_CLIENT_SECRET = New-LocalSecret
    PRIORAUTH_RADIOLOGY_CLIENT_SECRET = New-LocalSecret
    PRIORAUTH_PROVIDER_CLIENT_SECRET = New-LocalSecret
    PRIORAUTH_EVENTS_CLIENT_SECRET = New-LocalSecret
}
$lines = $values.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }
$stream = [System.IO.File]::Open($path, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
try {
    $writer = [System.IO.StreamWriter]::new($stream, [System.Text.UTF8Encoding]::new($false))
    foreach ($line in $lines) { $writer.WriteLine($line) }
    $writer.Flush()
} finally {
    if ($writer) { $writer.Dispose() }
    $stream.Dispose()
}
Write-Output 'Created local compose/.env with generated admin and service secrets; no secret values printed.'
