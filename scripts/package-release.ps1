param(
    [string]$GameVersion = "v0.114.0",
    [switch]$DeployToGame
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root

try {
    $manifest = Get-Content "mod_manifest.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $version = $manifest.version
    $modId = $manifest.id

    Write-Host "[1/4] Building $modId v$version (Release)..." -ForegroundColor Cyan
    $deployArg = if ($DeployToGame) { "-p:DeployToGame=true" } else { "" }
    dotnet build SoloCoop.csproj -c Release -nologo $deployArg
    if ($LASTEXITCODE -ne 0) { throw "Build failed." }

    Write-Host "[2/4] Running unit tests..." -ForegroundColor Cyan
    dotnet test tests\SoloCoop.Tests\SoloCoop.Tests.csproj -c Release --no-restore -nologo
    if ($LASTEXITCODE -ne 0) { throw "Unit tests failed." }

    Write-Host "[3/4] Staging Steam Workshop & GitHub Release artifacts..." -ForegroundColor Cyan
    $distDir = Join-Path $root "dist"
    $workshopDir = Join-Path $distDir "workshop\$modId"
    $zipPath = Join-Path $distDir "$modId-v$version-sts2-$GameVersion.zip"

    if (Test-Path $workshopDir) { Remove-Item $workshopDir -Recurse -Force }
    New-Item -ItemType Directory -Force $workshopDir | Out-Null

    Copy-Item "bin\Release\$modId.dll" $workshopDir -Force
    Copy-Item "mod_manifest.json" $workshopDir -Force
    Copy-Item "README.md" $workshopDir -Force
    Copy-Item "CHANGELOG.md" $workshopDir -Force
    Copy-Item "LICENSE" $workshopDir -Force

    if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
    Compress-Archive -Path $workshopDir -DestinationPath $zipPath -CompressionLevel Optimal

    $hash = (Get-FileHash $zipPath -Algorithm SHA256).Hash
    "$hash  $(Split-Path -Leaf $zipPath)" | Set-Content (Join-Path $distDir "SHA256SUMS.txt") -Encoding UTF8

    Write-Host "[4/4] Package ready!" -ForegroundColor Green
    Write-Host "  GitHub Release Zip : $zipPath"
    Write-Host "  Steam Workshop Dir : $workshopDir"
    Write-Host "  SHA256             : $hash"
}
finally {
    Pop-Location
}
