# Changelog

## v1.0.1 (2026-12-07) — 社区反馈修复（药水跨角色选牌 & 篝火 Mend）

### Bug 修复
- **修复给队友使用选牌类药水（攻击药水、无色药水、技能药水、能力药水等）时选牌界面无法加载导致药水白费的问题**（`SEL-03A/B/C`）：在 `HookPlayerChoiceContext.SignalPlayerChoiceBegun` / `SignalPlayerChoiceEnded` 中将 `_localPlayerId` 对齐至当前本地选牌槽位，并在 `GameActionPlayerChoiceContext.SignalPlayerChoiceEnded` 中为所有本地槽位兜底发送 `RequestResumeActionAfterPlayerChoice`，彻底解决跨角色 `BranchingPlayerChoiceContext` / Hook 选牌未入队与挂起问题。
- **修复篝火 P1 首个选择照料（Mend）时直接跳到 P2 导致照料失效的问题**（`RST-01B`）：将 `RestSiteSynchronizer.ChooseLocalOption` 补丁改为异步等待 `Task<bool>` 真正完成且该槽位无剩余可选篝火选项后再标记完成并切换角色，等待期间锁定防误切，右键取消选项时保持当前槽位可重新选择。

## v1.0.0 (2026-12-07) — 首个正式发布版（适配 STS2 v0.114.0）

### 新增功能
- **核心引擎**：`LoopbackNetService`（非重入 FIFO 派发 + 加载期缓冲）、`SoloSession`、`SlotRegistry`、`ControlAuthority`（9 步切人管线 + INV-1 一致性守护 + 前台化栈 + 事件异常隔离）、`SwitchGuard`（实时探针 + 手牌模式绑定）。
- **选人大厅与首次引导**：Host 子菜单「单人多角色」入口、0 局新存档路由兼容、顶部 `Squad Dock`（2P/3P/4P、重复角色、随机小队、双轨最高进阶继承、自动就绪），以及首次选择 SoloCoop 模式自动弹出的中文操作指南（设置页随时可重看）。
- **原生设置面板自定义快捷键**：将切换角色 1–4（默认 `Z / X / C / V`，避开原版 `F2` 反馈键冲突）与快速 SL（默认 `F6`）无缝接入游戏原生「设置 → 输入」面板，支持冲突自动交换、配置持久化、全局输入防误触守卫与 UI 标签实时刷新。
- **全房间快速 SL**：右上角常驻 `↻ 快速SL` 按钮与快捷键，在先古选项、事件房、商店、篝火、宝箱、地图、战后奖励与战斗中均可一键重载本层存档。
- **同屏多视角战斗 UI**：
  - 友方（含召唤物/宠物）血条常驻 + 四色 `[P1]~[P4]` 徽章 + 主控金环；
  - 右侧 `PartyHudStrip`（对象池快照，原生 Godot Timer 定时刷新，点击切人）；
  - `F8` 可点击幽灵手牌（新回合即时刷新，1 步切人接管打出）；
  - `F9` 2×2 四分战术全景板（完整手牌/牌堆/遗物/药水，点击直接出牌）。
- **全流程联机语义保真**：回合自动流转与双阶段结束回合同步、跨角色选牌/选遗物前台化、战后奖励按角色序列化结算与奖励界面自由切人、一键领全队金币、地图/换幕/共享事件自动合议、个人事件/篝火/宝箱进度条与实时选项重绑、商店钱包页签与按角色货架重绑、侧车无侵入存读档。
- **治理与可维护性**：集中登记 `PatchTargets` + 启动期 `PatchAudit` 自检 + 单项配置回滚开关 + 26 项离线单元测试。
