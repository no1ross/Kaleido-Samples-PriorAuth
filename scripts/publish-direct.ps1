$ErrorActionPreference = 'Stop'
$sample = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$kaleido = (Resolve-Path (Join-Path $sample '..\Kaleido')).Path
$feed = Join-Path $sample 'artifacts\kaleido-packages'

function Invoke-Dotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args -join ' ') failed ($LASTEXITCODE)." }
}

Invoke-Dotnet build (Join-Path $kaleido 'Kaleido.slnx') -c Debug --nologo
Invoke-Dotnet pack (Join-Path $kaleido 'Kaleido.slnx') -c Debug --no-build -o $feed --nologo

$versions = @(Get-ChildItem $feed -Filter 'Kaleido.*.nupkg' | Where-Object { $_.Name -match '^Kaleido\.(\d.*)\.nupkg$' } | ForEach-Object { [regex]::Match($_.Name, '^Kaleido\.(\d.*)\.nupkg$').Groups[1].Value })
if ($versions.Count -ne 1 -or @(Get-ChildItem $feed -Filter '*.snupkg').Count -eq 0) {
    throw 'Expected one Kaleido package version and symbol packages in the local feed.'
}
Set-Content (Join-Path $sample 'artifacts\kaleido-version.txt') $versions[0]
& (Join-Path $kaleido 'tools\packaging\Test-PackageConsumer.ps1') -Packages $feed
if ($LASTEXITCODE -ne 0) { throw 'Kaleido local package consumer verification failed.' }
