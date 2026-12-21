$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$realm = Join-Path $repo 'compose/priorauth-realm.json'
$image = 'quay.io/keycloak/keycloak:26.4.5@sha256:7cde151c91ae3722cb3af367e9ce231e108ad728ba0caadd7f91d9f4641b22a5'
$env:KC_BOOTSTRAP_ADMIN_USERNAME = 'admin'
$env:KC_BOOTSTRAP_ADMIN_PASSWORD = [guid]::NewGuid().ToString('N')
$env:PRIORAUTH_DEMO_PASSWORD = [guid]::NewGuid().ToString('N')
$env:PRIORAUTH_INTAKE_CLIENT_SECRET = [guid]::NewGuid().ToString('N')
$env:PRIORAUTH_RADIOLOGY_CLIENT_SECRET = [guid]::NewGuid().ToString('N')
$env:PRIORAUTH_PROVIDER_CLIENT_SECRET = [guid]::NewGuid().ToString('N')
$env:PRIORAUTH_EVENTS_CLIENT_SECRET = [guid]::NewGuid().ToString('N')
$env:PriorAuth__Events__PublisherClientSecret = $env:PRIORAUTH_EVENTS_CLIENT_SECRET
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:Logging__LogLevel__Default = 'Warning'
$processes = @()
$container = "priorauth-keycloak-smoke-$PID"
$containerStarted = $false
$certPath = Join-Path ([System.IO.Path]::GetTempPath()) "priorauth-smoke-$([guid]::NewGuid().ToString('N')).pem"

function Wait-ForEndpoint([string]$url) {
    for ($i = 0; $i -lt 35; $i++) {
        try {
            $response = Invoke-WebRequest -Uri $url -SkipCertificateCheck -TimeoutSec 10
            return $response
        } catch {
            if ($_.Exception.Response) { return $_.Exception.Response }
            Start-Sleep -Seconds 2
        }
    }
    throw "Endpoint did not start: $url"
}

function Call-Kaleido([string]$url, [string]$token, [object]$body, [string]$processId = '') {
    $headers = @{ Authorization = "Bearer $token"; 'Idempotency-Key' = [guid]::NewGuid().ToString() }
    if ($processId) { $headers['X-Kaleido-Process-Id'] = $processId }
    return Invoke-RestMethod -Method Post -Uri $url -SkipCertificateCheck -TimeoutSec 30 -Headers $headers -ContentType 'application/json' -Body ($body | ConvertTo-Json -Depth 20 -Compress)
}

try {
    podman run -d --rm --name $container -p '127.0.0.1:8180:8080' -v "${realm}:/opt/keycloak/data/import/priorauth-realm.json:ro" -e KC_BOOTSTRAP_ADMIN_USERNAME -e KC_BOOTSTRAP_ADMIN_PASSWORD -e PRIORAUTH_DEMO_PASSWORD -e PRIORAUTH_INTAKE_CLIENT_SECRET -e PRIORAUTH_RADIOLOGY_CLIENT_SECRET -e PRIORAUTH_PROVIDER_CLIENT_SECRET -e PRIORAUTH_EVENTS_CLIENT_SECRET $image start-dev '--hostname=http://localhost:8180' --import-realm | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not start local Keycloak.' }
    $containerStarted = $true
    Wait-ForEndpoint 'http://localhost:8180/realms/priorauth/.well-known/openid-configuration' | Out-Null
    $admin = Invoke-RestMethod -Method Post -Uri 'http://localhost:8180/realms/master/protocol/openid-connect/token' -Body @{ grant_type = 'password'; client_id = 'admin-cli'; username = 'admin'; password = $env:KC_BOOTSTRAP_ADMIN_PASSWORD }
    $authorization = @{ Authorization = "Bearer $($admin.access_token)" }
    $client = (Invoke-RestMethod -Uri 'http://localhost:8180/admin/realms/priorauth/clients?clientId=priorauth-ui' -Headers $authorization)[0]
    $client.directAccessGrantsEnabled = $true
    Invoke-RestMethod -Method Put -Uri "http://localhost:8180/admin/realms/priorauth/clients/$($client.id)" -Headers $authorization -ContentType 'application/json' -Body ($client | ConvertTo-Json -Depth 50) | Out-Null
    $user = Invoke-RestMethod -Method Post -Uri 'http://localhost:8180/realms/priorauth/protocol/openid-connect/token' -Body @{ grant_type = 'password'; client_id = 'priorauth-ui'; username = 'bob'; password = $env:PRIORAUTH_DEMO_PASSWORD }

    $services = @(
        @('EventCollector', 'Kaleido.Samples.PriorAuth.EventCollector.dll', 8086, ''),
        @('ReferenceData', 'Kaleido.Samples.PriorAuth.Direct.ReferenceData.dll', 8081, ''),
        @('CodeSet', 'Kaleido.Samples.PriorAuth.Direct.CodeSet.dll', 8082, ''),
        @('Configuration', 'Kaleido.Samples.PriorAuth.Direct.Configuration.dll', 8087, ''),
        @('Member', 'Kaleido.Samples.PriorAuth.Direct.Member.dll', 8084, ''),
        @('History', 'Kaleido.Samples.PriorAuth.Direct.History.dll', 8089, ''),
        @('Provider', 'Kaleido.Samples.PriorAuth.Direct.Provider.dll', 8083, $env:PRIORAUTH_PROVIDER_CLIENT_SECRET),
        @('Radiology', 'Kaleido.Samples.PriorAuth.Direct.Radiology.dll', 8088, $env:PRIORAUTH_RADIOLOGY_CLIENT_SECRET),
        @('Intake', 'Kaleido.Samples.PriorAuth.Direct.Intake.dll', 8085, $env:PRIORAUTH_INTAKE_CLIENT_SECRET)
    )
    foreach ($service in $services) {
        $env:PriorAuth__Identity__ClientSecret = $service[3]
        $dir = Join-Path $repo $(if ($service[0] -eq 'EventCollector') { 'src/EventCollector' } else { "src/Services/$($service[0])" })
        $processes += Start-Process dotnet -WorkingDirectory $dir -ArgumentList "bin/Debug/net10.0/$($service[1])" -PassThru -NoNewWindow
        Wait-ForEndpoint "https://localhost:$($service[2])/health" | Out-Null
        if ($service[0] -eq 'CodeSet') {
            $serviceToken = Invoke-RestMethod -Method Post -Uri 'http://localhost:8180/realms/priorauth/protocol/openid-connect/token' -Body @{ grant_type = 'client_credentials'; client_id = 'radiology'; client_secret = $env:PRIORAUTH_RADIOLOGY_CLIENT_SECRET }
            try {
                $document = Invoke-RestMethod -Uri 'https://localhost:8082/registry' -SkipCertificateCheck -Headers @{ Authorization = "Bearer $($serviceToken.access_token)" }
                if ($document.services.Count -ne 1) { throw 'The service-account Registry was not authorized.' }
                Write-Output 'Radiology service account can read the unfiltered CodeSet registry.'
            } catch {
                Write-Output "Radiology service account CodeSet registry status: $([int]$_.Exception.Response.StatusCode)"
                throw
            }
        }
    }
    $headers = @{ Authorization = "Bearer $($user.access_token)"; 'X-Kaleido-Registry-Contract-Version' = '1.0' }
    $registry = Invoke-RestMethod -Uri 'https://localhost:8085/registry' -SkipCertificateCheck -Headers $headers
    if ($registry.contract.version -ne '1.0') { throw 'Intake did not return Registry V1.' }
    $started = Call-Kaleido 'https://localhost:8085/processes/steps/startintakestep' $user.access_token @{ processStep = @{} }
    if (!$started.processId) { throw 'Intake did not create a process.' }
    $codes = Invoke-RestMethod -Method Post -Uri 'https://localhost:8082/queryable/procedurecodequerycontextsource/query' -SkipCertificateCheck -Headers $headers -ContentType 'application/json' -Body '{"query":{"page":{"size":10,"offset":0}}}'
    $code = $codes.results | Where-Object { $_.requiresAuthorization } | Select-Object -First 1
    if (!$code) { throw 'No seeded prior-authorization procedure code was found.' }
    $handoff = Call-Kaleido 'https://localhost:8085/processes/steps/capturerequestedservicestep' $user.access_token @{ processStep = @{ codeValue = $code.codeValue; codeSystem = $code.codeSystem } } $started.processId
    if ($handoff.targetProcessorName -ne 'radiology' -or $handoff.targetProcessorVersion -ne '1') { throw "The process did not hand off to Radiology: $($handoff.state)" }
    $target = Invoke-RestMethod -Uri "https://localhost:8088/processes/$($started.processId)" -SkipCertificateCheck -Headers $headers
    $alice = Invoke-RestMethod -Method Post -Uri 'http://localhost:8180/realms/priorauth/protocol/openid-connect/token' -Body @{ grant_type = 'password'; client_id = 'priorauth-ui'; username = 'alice'; password = $env:PRIORAUTH_DEMO_PASSWORD }
    $aliceStart = Call-Kaleido 'https://localhost:8085/processes/steps/startintakestep' $alice.access_token @{ processStep = @{} }
    $aliceResult = Call-Kaleido 'https://localhost:8085/processes/steps/capturerequestedservicestep' $alice.access_token @{ processStep = @{ codeValue = $code.codeValue; codeSystem = $code.codeSystem } } $aliceStart.processId
    if ($aliceResult.targetProcessorName -eq 'radiology' -or $aliceResult.steps[0].executionStatus -eq 'completed') { throw 'An Intake-only user completed a Radiology handoff.' }
    $carol = Invoke-RestMethod -Method Post -Uri 'http://localhost:8180/realms/priorauth/protocol/openid-connect/token' -Body @{ grant_type = 'password'; client_id = 'priorauth-ui'; username = 'carol'; password = $env:PRIORAUTH_DEMO_PASSWORD }
    $auditor = Invoke-WebRequest -Uri 'https://localhost:8086/events' -SkipCertificateCheck -Headers @{ Authorization = "Bearer $($carol.access_token)" }
    if ($auditor.StatusCode -ne 200) { throw 'The administrator cannot read events.' }
    try {
        Invoke-WebRequest -Uri 'https://localhost:8086/events' -SkipCertificateCheck -Headers @{ Authorization = "Bearer $($user.access_token)" } | Out-Null
        throw 'A non-admin user read protected events.'
    } catch {
        if ([int]$_.Exception.Response.StatusCode -ne 403) { throw }
    }
    $dateOfService = [DateTime]::UtcNow.AddDays(14).ToString('yyyy-MM-dd')
    $memberResults = Invoke-RestMethod -Method Post -Uri 'https://localhost:8084/queryable/memberquerycontextsource/membersearchviewsource/query' -SkipCertificateCheck -Headers @{ Authorization = "Bearer $($user.access_token)"; 'X-Kaleido-Process-Id' = $started.processId } -ContentType 'application/json' -Body '{"query":{"page":{"size":100,"offset":0}}}'
    $activeMember = $memberResults.results | Where-Object { $_.effectiveDate -le $dateOfService -and !$_.terminationDate } | Select-Object -First 1
    if (!$activeMember) { throw 'No active member was available for the browser smoke test.' }
    $env:PRIORAUTH_SMOKE_MEMBER_NUMBER = $activeMember.memberNumber
    $env:PRIORAUTH_SMOKE_MEMBER_EFFECTIVE_DATE = $activeMember.effectiveDate
    $env:PRIORAUTH_SMOKE_TOKEN = $user.access_token
    $env:PRIORAUTH_HANDOFF_PROCESS_ID = $started.processId
    dotnet dev-certs https --export-path $certPath --format Pem | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not export the public local development certificate.' }
    $env:NODE_EXTRA_CA_CERTS = $certPath
    node (Join-Path $PSScriptRoot 'smoke-client.mjs')
    if ($LASTEXITCODE -ne 0) { throw 'The JavaScript client failed the live smoke test.' }
    node (Join-Path $PSScriptRoot 'smoke-browser.cjs')
    if ($LASTEXITCODE -ne 0) { throw 'The browser PKCE smoke test failed.' }
    Write-Output "Real Keycloak smoke passed: Intake Registry V1, handoff to Radiology v$($handoff.targetProcessorVersion), next $($target.requiredStep), wrong-role denial and admin-only events."
} finally {
    foreach ($process in $processes) { Stop-Process -Id $process.Id -ErrorAction SilentlyContinue }
    if ($containerStarted) { podman stop $container | Out-Null }
    Remove-Item Env:PriorAuth__Identity__ClientSecret -ErrorAction SilentlyContinue
    Remove-Item Env:PriorAuth__Events__PublisherClientSecret -ErrorAction SilentlyContinue
    Remove-Item Env:PRIORAUTH_SMOKE_TOKEN -ErrorAction SilentlyContinue
    Remove-Item Env:PRIORAUTH_HANDOFF_PROCESS_ID -ErrorAction SilentlyContinue
    Remove-Item Env:PRIORAUTH_SMOKE_MEMBER_NUMBER -ErrorAction SilentlyContinue
    Remove-Item Env:PRIORAUTH_SMOKE_MEMBER_EFFECTIVE_DATE -ErrorAction SilentlyContinue
    Remove-Item Env:NODE_EXTRA_CA_CERTS -ErrorAction SilentlyContinue
    Remove-Item $certPath -ErrorAction SilentlyContinue
}
