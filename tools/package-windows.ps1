param(
    [string] $Version = '1.0.0',
    [string] $OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($Version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+$') { throw 'Use a three-part release version.' }
$projectRoot = Split-Path -Parent $PSScriptRoot
if (!$OutputDirectory) { $OutputDirectory = Join-Path $projectRoot 'dist' }
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$outputPath = (Resolve-Path -LiteralPath $OutputDirectory).Path
$staging = Join-Path $outputPath ("package-" + [guid]::NewGuid().ToString('N'))
$packageName = "ReportRelay-$Version-win-x64"
$bundle = Join-Path $staging $packageName
$archive = Join-Path $outputPath ($packageName + '.zip')
$dotnet = Join-Path $projectRoot '.dotnet/dotnet.exe'
if (!(Test-Path -LiteralPath $dotnet)) { $dotnet = (Get-Command dotnet).Source }
$node = (Get-Command node).Source
if ((& $node -p process.arch) -ne 'x64') { throw 'Run the Windows release build with x64 Node.' }
$nodeLicense = Join-Path (Split-Path -Parent $node) 'LICENSE'
if (!(Test-Path -LiteralPath $nodeLicense)) { throw 'Install the official Windows Node distribution, including LICENSE.' }

Push-Location $projectRoot
try {
    npm run build
    if ($LASTEXITCODE) { throw 'React build failed.' }
    New-Item -ItemType Directory -Force -Path $bundle | Out-Null
    $publishLock = Join-Path $staging 'publish.lock.json'
    & $dotnet publish server -c Release -r win-x64 --self-contained true -o $bundle "-p:NuGetLockFilePath=$publishLock"
    if ($LASTEXITCODE) { throw '.NET publish failed.' }
    Copy-Item package.json,package-lock.json -Destination $bundle
    Copy-Item -LiteralPath $node -Destination (Join-Path $bundle 'node.exe')
    Copy-Item -LiteralPath $nodeLicense -Destination (Join-Path $bundle 'NODE-LICENSE.txt')
    Copy-Item README.md,DEMO.md,HEALTHCARE_AND_HMIS.md -Destination $bundle
    New-Item -ItemType Directory -Force -Path (Join-Path $bundle 'tools') | Out-Null
    Copy-Item tools/recognize.mjs -Destination (Join-Path $bundle 'tools')
    Copy-Item tools/Start-ReportRelay.cmd -Destination $bundle

    Push-Location $bundle
    try {
        npm ci --omit=dev --no-fund
        if ($LASTEXITCODE) { throw 'Windows OCR package installation failed.' }
    }
    finally { Pop-Location }

    Compress-Archive -LiteralPath $bundle -DestinationPath $archive -Force
    $digest = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    "$digest  $packageName.zip" | Set-Content -LiteralPath ($archive + '.sha256') -Encoding ascii
    Write-Output $archive
}
finally {
    Pop-Location
    if (Test-Path -LiteralPath $staging) {
        $resolved = (Resolve-Path -LiteralPath $staging).Path
        if ((Split-Path -Parent $resolved) -eq $outputPath -and (Split-Path -Leaf $resolved) -match '^package-[0-9a-f]{32}$') {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
}
