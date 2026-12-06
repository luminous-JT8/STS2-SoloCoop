param(
    [Parameter(Mandatory = $true)]
    [string]$SteamUsername,
    [string]$SteamCmdPath = "steamcmd",
    [string]$PublishedFileId = "0"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$workshopRoot = Join-Path $root "dist\workshop"
$contentDir = Join-Path $workshopRoot "SoloCoop"
$previewFile = Join-Path $workshopRoot "preview.jpg"
$vdfPath = Join-Path $workshopRoot "workshop.vdf"

if (-not (Test-Path $contentDir)) {
    throw "Workshop content directory not found: $contentDir. Run .\scripts\package-release.ps1 first."
}

if (-not (Test-Path $previewFile)) {
    $docImg = Join-Path $root "docs\cover.jpg"
    if (Test-Path $docImg) {
        Copy-Item $docImg $previewFile -Force
    } else {
        throw "Preview image not found: $previewFile"
    }
}

$descFile = Join-Path $workshopRoot "WORKSHOP_DESCRIPTION.txt"
if (Test-Path $descFile) {
    $description = Get-Content $descFile -Raw -Encoding UTF8
} else {
    $description = "SoloCoop - Slay the Spire 2 Single-Player 2-4P Co-op Mod (https://github.com/luminous-JT8/STS2-SoloCoop)"
}

$escapedContent = $contentDir.Replace('\', '\\')
$escapedPreview = $previewFile.Replace('\', '\\')
$escapedDesc = $description.Replace('"', '\"').Replace("`r`n", "\n").Replace("`n", "\n")

$vdf = @"
"workshopitem"
{
	"appid"		"2868840"
	"publishedfileid"		"$PublishedFileId"
	"contentfolder"		"$escapedContent"
	"previewfile"		"$escapedPreview"
	"visibility"		"0"
	"title"		"SoloCoop - 单人多角色多人模式"
	"description"		"$escapedDesc"
	"changenote"		"v1.0.0: 首个正式发布版（支持 2-4P 单人全控、原生设置改键 Z/X/C/V、全房间快速 SL、首次操作指南、F8 幽灵手牌与 F9 全景板）"
}
"@

[System.IO.File]::WriteAllText($vdfPath, $vdf, [System.Text.UTF8Encoding]::new($false))
[System.IO.File]::WriteAllText((Join-Path $workshopRoot "WORKSHOP_DESCRIPTION.txt"), $description, [System.Text.UTF8Encoding]::new($true))

Write-Host "Generated VDF: $vdfPath" -ForegroundColor Cyan
Write-Host "Launching SteamCMD for Workshop upload (you will be prompted for Steam password / Guard 2FA)..." -ForegroundColor Yellow

& $SteamCmdPath +login $SteamUsername +workshop_build_item "$vdfPath" +quit
if ($LASTEXITCODE -ne 0) {
    throw "SteamCMD exited with code $LASTEXITCODE"
}
Write-Host "Steam Workshop upload completed!" -ForegroundColor Green
