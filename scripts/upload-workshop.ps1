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
    $docImg = Join-Path $root "docs\screenshot-combat.jpg"
    if (Test-Path $docImg) {
        Copy-Item $docImg $previewFile -Force
    } else {
        throw "Preview image not found: $previewFile"
    }
}

$description = @"
SoloCoop —— 《杀戮尖塔2》单人全控多人模式 Mod（适配 v0.114.0）

本项目已开源并同步上传至 GitHub：
https://github.com/luminous-JT8/STS2-SoloCoop

一个人也能完整体验《杀戮尖塔2》原版多人模式的全部机制！
• 2~4 人自由编队，支持同职业重复选择（如 4 铁甲战士）。
• 100% 原版多人血量缩放、多人卡牌/遗物池、篝火照料（Mend）、宝箱分配，零资源镜像复制。
• 首次进入 SoloCoop 模式自动弹出中文操作指南；可在「设置 → 输入」底部自由修改快捷键（冲突自动交换）。
• 默认快捷键：Z / X / C / V 切换 P1~P4 视角，Tab / Shift+Tab 轮切，F6 或右上角按钮全房间快速 SL（先古/事件/商店/篝火/战斗通用），F8 队友幽灵手牌（一键接管出牌），F9 四分战术全景板。
• 非战斗流程防死锁：地图/换幕自动跟投、事件/篝火/宝箱进度条、商店多角色钱包页签、战后奖励按角色顺序结算。

※ 展示截图说明：截图中的角色外观皮肤为 Steam 创意工坊中的「提弗洛斯替换愚者」Mod，本 Mod 仅提供单人多角色多人模式玩法功能，不包含角色皮肤。
"@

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
