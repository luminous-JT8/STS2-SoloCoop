param(
    [Parameter(Mandatory = $true)]
    [string]$SteamUsername,
    [string]$SteamCmdPath = "steamcmd",
    [string]$PublishedFileId = "3851946553",
    [string]$ChangeNote = "v1.1.3：修复撤销结束回合（Undo End Turn）未同步导致漏切回待行动角色的逻辑漏洞；新增后台抽牌 NCard 零销毁复用池大幅降低回合初切人卡顿；优化快速 SL 早期同步器关闭与黑屏时长；更新忠于原版《杀戮尖塔 2》手绘漫画画风的全新 Mod 封面"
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

$docImg = Join-Path $root "docs\cover.jpg"
if (Test-Path $docImg) {
    Copy-Item $docImg $previewFile -Force
} elseif (-not (Test-Path $previewFile)) {
    throw "Preview image not found: $previewFile"
}

$trackedDescFile = Join-Path $root "docs\WORKSHOP_DESCRIPTION.txt"
$descFile = Join-Path $workshopRoot "WORKSHOP_DESCRIPTION.txt"
if (Test-Path $trackedDescFile) {
    $description = Get-Content $trackedDescFile -Raw -Encoding UTF8
} elseif (Test-Path $descFile) {
    $description = Get-Content $descFile -Raw -Encoding UTF8
} else {
    $description = "SoloCoop - Slay the Spire 2 Single-Player 2-4P Co-op Mod (https://github.com/luminous-JT8/STS2-SoloCoop)"
}

# SteamCMD VDF 默认不解析 \n 转义序列（会把字面量 \n 直接显示在工坊页面上），
# 必须直接保留真实的多行 LF 换行，并将半角双引号替换为中文引号防止提前闭合 VDF 字段。
$escapedContent = $contentDir.Replace('\', '\\')
$escapedPreview = $previewFile.Replace('\', '\\')
$cleanDesc = $description.Replace('\n', "`n").Replace('"', '”').Replace("`r`n", "`n").Trim()
$cleanNote = $ChangeNote.Replace('\n', "`n").Replace('"', '”').Replace("`r`n", "`n").Trim()

$vdf = @"
"workshopitem"
{
	"appid"		"2868840"
	"publishedfileid"		"$PublishedFileId"
	"contentfolder"		"$escapedContent"
	"previewfile"		"$escapedPreview"
	"visibility"		"0"
	"title"		"SoloCoop - 单人多角色多人模式"
	"description"		"$cleanDesc"
	"changenote"		"$cleanNote"
}
"@
$vdf = $vdf.Replace("`r`n", "`n")

[System.IO.File]::WriteAllText($vdfPath, $vdf, [System.Text.UTF8Encoding]::new($false))
[System.IO.File]::WriteAllText($descFile, $cleanDesc, [System.Text.UTF8Encoding]::new($true))

Write-Host "Generated VDF: $vdfPath" -ForegroundColor Cyan
Write-Host "Launching SteamCMD for Workshop upload (you will be prompted for Steam password / Guard 2FA)..." -ForegroundColor Yellow

& $SteamCmdPath +login $SteamUsername +workshop_build_item "$vdfPath" +quit
if ($LASTEXITCODE -ne 0) {
    throw "SteamCMD exited with code $LASTEXITCODE"
}
Write-Host "Steam Workshop upload completed!" -ForegroundColor Green
