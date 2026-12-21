$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$project = "priorauthsmoke$PID"
$compose = @('-p', $project, '-f', (Join-Path $repo 'compose/docker-compose.yml'))
$env:PRIORAUTH_KEYCLOAK_ADMIN_PASSWORD = [guid]::NewGuid().ToString('N')
$env:PRIORAUTH_DEMO_PASSWORD = [guid]::NewGuid().ToString('N')
$env:PRIORAUTH_INTAKE_CLIENT_SECRET = [guid]::NewGuid().ToString('N')
$env:PRIORAUTH_RADIOLOGY_CLIENT_SECRET = [guid]::NewGuid().ToString('N')
$env:PRIORAUTH_PROVIDER_CLIENT_SECRET = [guid]::NewGuid().ToString('N')
$env:PRIORAUTH_EVENTS_CLIENT_SECRET = [guid]::NewGuid().ToString('N')
$started = $false
try {
    podman compose @compose up -d keycloak
    if ($LASTEXITCODE -ne 0) { throw 'Local Keycloak did not start in compose.' }
    $started = $true
    $discovery = $null
    for ($i = 0; $i -lt 35; $i++) {
        try {
            $discovery = Invoke-RestMethod -Uri 'http://localhost:8180/realms/priorauth/.well-known/openid-configuration' -TimeoutSec 3
            break
        } catch { Start-Sleep -Seconds 2 }
    }
    if (!$discovery) { throw 'The imported Keycloak realm is unavailable.' }

    podman compose @compose up --no-build -d intake
    if ($LASTEXITCODE -ne 0) {
        podman compose @compose logs --tail=60 provider
        throw 'The Direct compose hosts did not start.'
    }
    $ready = $false
    for ($i = 0; $i -lt 35; $i++) {
        try {
            $health = Invoke-WebRequest -Uri 'https://localhost:8085/health' -SkipCertificateCheck -TimeoutSec 5
            $ready = $health.StatusCode -eq 200
            if ($ready) { break }
        } catch { Start-Sleep -Seconds 2 }
    }
    if (!$ready) { throw 'Intake is not healthy in compose.' }

    $master = Invoke-RestMethod -Method Post -Uri 'http://localhost:8180/realms/master/protocol/openid-connect/token' -Body @{ grant_type = 'password'; client_id = 'admin-cli'; username = 'admin'; password = $env:PRIORAUTH_KEYCLOAK_ADMIN_PASSWORD }
    $authorization = @{ Authorization = "Bearer $($master.access_token)" }
    $client = (Invoke-RestMethod -Uri 'http://localhost:8180/admin/realms/priorauth/clients?clientId=priorauth-ui' -Headers $authorization)[0]
    $client.directAccessGrantsEnabled = $true
    Invoke-RestMethod -Method Put -Uri "http://localhost:8180/admin/realms/priorauth/clients/$($client.id)" -Headers $authorization -ContentType 'application/json' -Body ($client | ConvertTo-Json -Depth 50) | Out-Null
    $user = Invoke-RestMethod -Method Post -Uri $discovery.token_endpoint -Body @{ grant_type = 'password'; client_id = 'priorauth-ui'; username = 'bob'; password = $env:PRIORAUTH_DEMO_PASSWORD }
    $registry = Invoke-RestMethod -Uri 'https://localhost:8085/registry' -SkipCertificateCheck -Headers @{ Authorization = "Bearer $($user.access_token)"; 'X-Kaleido-Registry-Contract-Version' = '1.0' }
    if ($registry.contract.version -ne '1.0' -or $registry.services[0].id.name -ne 'intake') {
        throw 'The compose Intake host did not publish an authenticated Registry V1 document.'
    }
    try {
        Invoke-WebRequest -Uri 'https://localhost:8086/events' -SkipCertificateCheck | Out-Null
        throw 'The compose EventCollector allowed anonymous event access.'
    } catch {
        if ([int]$_.Exception.Response.StatusCode -ne 401) { throw }
    }
    Write-Output 'Compose smoke passed: locally packed image, Keycloak realm, authenticated Intake Registry V1 and protected EventCollector.'
} finally {
    if ($started) { podman compose @compose down | Out-Null }
}
