# SoloCoop ——《杀戮尖塔 2》单人多角色合作模式 Mod

<p align="center">
  <img src="docs/cover.jpg" alt="SoloCoop Cover" width="820" />
</p>

<p align="center">
  <b>当前适配版本：Slay the Spire 2 <code>v0.115.0</code></b>（兼容 v0.114.0+ · Godot 4.5.1 Mono / .NET 9.0）<br/>
  <b>发布渠道：</b><b>Steam 创意工坊（搜索 <code>SoloCoop</code>）</b> 与 <a href="https://github.com/luminous-JT8/STS2-SoloCoop/releases">GitHub Releases</a> · <b>开源协议：</b>MIT
</p>

---

> **无需联机，单人即可自由组建并操控 2～4 名角色，体验《杀戮尖塔 2》原版多人合作模式的完整玩法。**  
> 支持 **同职业重复选角**（如多名愚者或多名铁甲战士），保留原版多人血量计算、多人卡牌/遗物池、篝火照料队友（Mend）与宝箱遗物分配，并提供便捷的角色切换、队友手牌预览与全房间快速读档（SL）。

---

## ✨ 主要功能

| 模块 | 功能说明 |
|---|---|
| **原版多人合作规则** | 完整保留多人卡牌池、遗物池、敌人血量计算、篝火 `Mend` 与宝箱遗物分配；每位角色拥有各自独立的牌组、手牌、能量/星辰、金币、药水栏、遗物、先古选项与战后奖励。 |
| **自由组队与重复选角** | 入口：`主菜单 → 多人游戏 → 创建房间 → 单人多角色 (Solo Co-op)`。选人界面顶部支持 2P / 3P / 4P 人数切换与随机组队，支持同职业重复选角；多名愚者同场时敌人身上的「扎穿」状态与箭矢按 P1 / P2 清晰区分。 |
| **便捷的多角色战斗操控** | **① 常驻状态与切人**：友方及召唤物常驻显示血条/格挡与 P1～P4 标识，点击左侧原版队友头像、右侧小队状态栏或按快捷键即可切换操控角色，查看牌组/牌堆时切人自动同步刷新；<br/>**② F8 队友手牌预览 + F9 全队总览**：按 `F8` 展开队友手牌条（点击可打出牌直接切换角色出牌），按 `F9` 查看全队手牌、牌堆、遗物与药水总览。 |
| **自定义改键与快速 SL** | 接入游戏原生 **「设置 → 输入」** 面板底部，支持自定义 4 个角色切换键与快速读档键，并可随时重看操作指南；右上角提供 **`↻ 快速SL`** 按钮（默认 `F6`），可在各类房间中一键重载当前层存档。 |
| **事件、商店与存档适配** | 地图选路、跨幕与共享事件自动同步全队选择；独立事件、篝火与宝箱支持按角色依次决策；商店顶部提供角色钱包切换栏，每人拥有独立货架与删牌服务；战后奖励按角色顺序结算并支持一键领取全队金币；队伍存档信息独立保存，不影响普通单人与正常联机存档。 |

---

## 📸 实战截图

<p align="center">
  <img src="docs/screenshot-combat.jpg" alt="SoloCoop 实战演示" width="820" />
</p>

> *※ 展示截图说明：截图中的角色外观皮肤来自 Steam 创意工坊中的 **「提弗洛斯替换愚者」** Mod；本 Mod 仅提供单人多角色多人模式玩法功能，不包含任何角色皮肤资源。*

---

## ⌨️ 默认快捷键

所有角色切换键与快速 SL 键均可在游戏 **「设置 → 输入」** 底部直接自定义改键（设置界面打开、改键监听中或输入框获焦时自动拦截，防止误触）。

| 按键 | 功能 |
|---|---|
| `Z` / `X` / `C` / `V` | 快速切换至 P1 / P2 / P3 / P4 视角（可在「设置 → 输入」自定义） |
| `Tab` / `Shift+Tab` | 切换至下一位 / 上一位存活角色 |
| `Alt+1~4` / 小键盘 `1~4` | 备用直切 P1~P4（保留主键盘 `1~0` 给原版出牌快捷键） |
| `F6` | 快速 SL（重载本层/本房间存档，全房间通用，可在设置中自定义） |
| `F8` | 显示 / 隐藏队友手牌预览条（点击可打出牌直接切换角色出牌） |
| `F9` / `Esc` | 打开 / 关闭全队状态总览面板 |

配置文件路径：`%APPDATA%\SlayTheSpire2\SoloCoop\config.json`

---

## 📦 安装指南

### 方式一：Steam 创意工坊（推荐）
在 Steam 创意工坊搜索并订阅 **SoloCoop**，启动游戏后在 Mod 管理器中启用即可。

### 方式二：GitHub Releases 手动安装
1. 前往 [Releases 页面](https://github.com/luminous-JT8/STS2-SoloCoop/releases) 下载最新 `SoloCoop-v1.1.3-sts2-v0.115.0.zip`；
2. 解压至 `<Slay the Spire 2 安装目录>\mods\SoloCoop\`，确保目录内包含 `SoloCoop.dll` 与 `mod_manifest.json`；
3. 启动游戏并在 Mod 管理器中启用。

---

## 🛠️ 从源码构建与打包

```powershell
# 编译 Release 并运行全部单元测试
dotnet build SoloCoop.csproj -c Release
dotnet test tests\SoloCoop.Tests\SoloCoop.Tests.csproj -c Release

# 一键打包 GitHub Release Zip + Steam Workshop 目录并部署到游戏目录
.\scripts\package-release.ps1 -DeployToGame
```
