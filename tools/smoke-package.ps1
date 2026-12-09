param(
    [string] $Archive = './dist/ReportRelay-1.0.0-win-x64.zip',
    [int] $Port = 5091
)
$ErrorActionPreference = 'Stop'
$archivePath = (Resolve-Path -LiteralPath $Archive).Path
$expectedHash = ((Get-Content -Raw -LiteralPath ($archivePath + '.sha256')).Trim() -split '\s+')[0]
$actualHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $archivePath).Hash
if ($expectedHash -ne $actualHash) { throw 'Release SHA-256 mismatch.' }
$workRoot = Join-Path (Split-Path -Parent $PSScriptRoot) '.data'
New-Item -ItemType Directory -Path $workRoot -Force | Out-Null
$workRoot = (Resolve-Path -LiteralPath $workRoot).Path
$work = Join-Path $workRoot ("smoke-" + [guid]::NewGuid().ToString('N'))
$server = $null
$baseUrl = "http://127.0.0.1:$Port"
$headers = @{ 'X-ReportRelay' = 'demo' }

function Start-Demo {
    $options = @{
        FilePath = Join-Path $release 'ReportRelay.exe'
        WorkingDirectory = $release
        WindowStyle = 'Hidden'
        PassThru = $true
        RedirectStandardOutput = Join-Path $work 'server.log'
        RedirectStandardError = Join-Path $work 'server-error.log'
    }
    $script:server = Start-Process @options
    for ($attempt = 0; $attempt -lt 20; $attempt++) {
        if ($server.HasExited) { throw "The packaged process exited with code $($server.ExitCode)." }
        try {
            if ((Invoke-RestMethod "$baseUrl/health" -TimeoutSec 2).status -eq 'ok') { return }
        }
        catch { Start-Sleep -Milliseconds 350 }
    }
    throw 'The packaged service did not reach its health endpoint.'
}

function Stop-Demo {
    if ($server -and !$server.HasExited) {
        Stop-Process -Id $server.Id
        $server.WaitForExit()
    }
}

try {
    Expand-Archive -LiteralPath $archivePath -DestinationPath $work
    $release = (Get-ChildItem -LiteralPath $work -Directory | Select-Object -First 1).FullName
    $env:ASPNETCORE_URLS = $baseUrl
    $env:Relay__DataPath = Join-Path $work 'data'
    $env:Relay__Node = Join-Path $release 'node.exe'
    $env:Relay__OcrPath = Join-Path $release 'tools/recognize.mjs'
    $env:Relay__SecureCookie = 'false'
    Start-Demo
    if ((Invoke-WebRequest "$baseUrl/" -TimeoutSec 5).Content -notmatch 'ReportRelay') { throw 'React entry page missing.' }
    Invoke-RestMethod "$baseUrl/api/session" -Method Post -Headers $headers -SessionVariable relaySession | Out-Null
    $sample = (Invoke-RestMethod "$baseUrl/api/samples/clear" -Method Post -Headers $headers -WebSession $relaySession).report
    if ($sample.rows[5].value -ne '252') { throw 'The packaged OCR did not read the fixture.' }
    $review = @{
        revision = $sample.revision; patientId = $sample.patientId; reportDate = $sample.reportDate
        rows = $sample.rows; attested = $true
    } | ConvertTo-Json -Depth 8 -Compress
    $path = "$baseUrl/api/reports/$($sample.id)"
    $approved = Invoke-RestMethod "$path/approve" -Method Post -Headers $headers -WebSession $relaySession -ContentType 'application/json' -Body $review
    if ($approved.report.status -ne 'approved') { throw 'Packaged approval failed.' }
    Stop-Demo
    Start-Demo
    $persisted = Invoke-RestMethod $path -WebSession $relaySession
    $export = Invoke-RestMethod "$path/export/fhir" -WebSession $relaySession
    if ($export -is [byte[]]) { $export = [Text.Encoding]::UTF8.GetString($export) }
    if ($export -is [string]) { $export = $export | ConvertFrom-Json }
    if ($persisted.report.status -ne 'approved' -or $export.type -ne 'collection' -or $export.entry.Count -ne 7) {
        throw 'Approved record or FHIR export failed after restart.'
    }
    Write-Output 'Verified archive SHA-256, React entry, bundled OCR, approval, SQLite restart persistence, and seven-entry FHIR export.'
}
finally {
    Stop-Demo
    if (Test-Path -LiteralPath $work) {
        $resolved = (Resolve-Path -LiteralPath $work).Path
        if ((Split-Path -Parent $resolved) -eq $workRoot -and (Split-Path -Leaf $resolved) -match '^smoke-[0-9a-f]{32}$') {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
}
