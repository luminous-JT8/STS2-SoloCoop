# SoloCoop ——《杀戮尖塔2》单人全控多人模式 Mod

<p align="center">
  <img src="docs/cover.jpg" alt="SoloCoop Cover" width="820" />
</p>

<p align="center">
  <b>适配游戏版本：Slay the Spire 2 <code>v0.114.0</code></b>（Godot 4.5.1 Mono / .NET 9.0）<br/>
  <b>发布渠道：</b>已同步上传 <b>Steam 创意工坊（搜索 <code>SoloCoop</code>）</b> 与 <a href="https://github.com/luminous-JT8/STS2-SoloCoop/releases">GitHub Releases</a> · <b>协议：</b>MIT（洁净室原创实现）
</p>

---

> **一个人也能完整体验《杀戮尖塔2》原版多人模式的全部机制！**  
> 自由组建 **2～4 人小队**，支持 **同职业重复选角**（如 4 铁甲战士），100% 保留原版多人血量缩放、多人卡牌/遗物池、篝火照料（Mend）与宝箱分配，并针对单人全控深度重构了同屏多视角 UI、原生设置改键与全房间快速 SL。

---

## ✨ 核心特性

| 模块 | 功能亮点 |
|---|---|
| **原版多人保真** | 基于进程内回环网络（`LoopbackNetService`）以真实 `NetGameType.Host` 会话运行；多人卡牌池、遗物池、敌人血量缩放、篝火 `Mend`、宝箱分配 100% 原汁原味；**零资源镜像复制**，每位角色拥有完全独立的牌组、手牌、能量/星辰、金币、药水、遗物、先古选项与战后奖励。 |
| **自由编队与引导** | 入口：`主菜单 → 多人游戏 → 创建房间 → 单人多角色 (Solo Co-op)`（兼容 0 局新存档）。首次进入自动弹出**中文操作指南**；选人界面顶部配备 `Squad Dock`（2P/3P/4P 切换、四色槽位卡、随机小队、最高进阶继承）。 |
| **同屏多视角战斗 UI** | **① 场景常驻**：友方及宠物血条/格挡常驻 + `[P1]~[P4]` 四色徽章与主控金环；<br/>**② 右侧 Party HUD**：实时展示全队状态，点击即切人；<br/>**③ F8 幽灵手牌 + F9 全景板**：点击队友可打出幽灵牌一步接管出牌，F9 同屏总览全队牌堆/遗物/药水。 |
| **原生改键与全房间 SL** | 无缝接入游戏原生 **「设置 → 输入」** 面板底部，支持自定义 4 个切人键与快速 SL 键（冲突自动交换 + 输入防误触守卫）；右上角常驻 **`↻ 快速SL`** 按钮，**先古 / 事件 / 商店 / 篝火 / 宝箱 / 地图 / 奖励 / 战斗全房间通用**。 |
| **非战斗防死锁与存档** | 大地图/换幕/共享事件自动跟投；事件/篝火/宝箱顶部进度条自动重绑选项；商店多角色钱包页签与独立货架隔离；战后奖励按角色顺序结算并支持奖励页切人查看队友与「一键领全队金币」；侧车无侵入存档，绝不污染单人与正常联机存档。 |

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
| `F8` | 开关队友幽灵手牌条（点击可打出牌直接接管出牌） |
| `F9` / `Esc` | 打开 / 关闭四分战术全景板 |

配置文件路径：`%APPDATA%\SlayTheSpire2\SoloCoop\config.json`

---

## 📦 安装指南

### 方式一：Steam 创意工坊（推荐）
在 Steam 创意工坊搜索并订阅 **SoloCoop**，启动游戏后在 Mod 管理器中启用即可。

### 方式二：GitHub Releases 手动安装
1. 前往 [Releases 页面](https://github.com/luminous-JT8/STS2-SoloCoop/releases) 下载最新 `SoloCoop-v1.0.0-sts2-v0.114.0.zip`；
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
