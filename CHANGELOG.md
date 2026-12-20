# Changelog

## v1.1.3 (2026-12-20) — 撤销结束回合同步、后台抽牌复用池与原版画风封面

### Bug 修复（对齐原版多人模式）
- **修复多人模式下「撤销结束回合（Undo End Turn）」未同步到 `TurnFlowController` 的逻辑漏洞（`CMB-02C`）**：
  - 挂钩 `CombatManager.TryUndoReadyToEndTurn(Player)`，角色撤销结束回合后同步移除已结束标记，确保队友随后结束回合时能正确自动切回该待行动槽位。

### 性能优化（进一步降低切人与 SL 卡顿/黑屏）
- **实现后台槽位抽牌 `NCard` 零销毁复用池**：
  - `NPlayerHand.Add` 拦截后台队友新抽到的卡牌时，不再直接 `QueueFree()` 销毁后切人再重建，而是直接收入 `CombatUiRebindAdapter` 手牌缓存池，大幅消除每回合首次切至队友时的批量 `NCard.Create` 卡顿。
- **快速 SL 早期性能加固**：
  - 在 `QuickSaveLoadController` 调用 `SetUpSavedMultiplayer` 后立即关闭单机回环下冗余的 `CombatStateSynchronizer`、`ChecksumTracker` 与 `CombatReplayWriter`，并将黑幕过渡缩短至 `0.15s`，显著降低读档进房早期卡顿与黑屏时长。
- **消除结束回合按钮切人重排与参数数组分配**：
  - 复用 `EndTurnSetStateMethod` 参数数组，并对 `label.SetTextAutoSize` 增加脏检查，消除切角色时无谓的 `TextServer` 字体重排。

### 美术与发布
- 更新忠于原版《杀戮尖塔 2》2D 手绘漫画风格的全新 Mod 封面图。

## v1.1.2 (2026-12-19) — 回合初选牌跨视角与全面性能优化

### Bug 修复
- **支持回合初选牌效果期间自由切换视角并无损恢复**（`SEL-02`、`ACT-01`、`HandSelectionBridge`）：
  - 当烘焙手套、赌徒筹码、工具箱或放电异虾注能选牌卡等效果在回合开始触发时，允许手动切换至其他角色查看手牌/牌堆/遗物/药水，切回选牌拥有者时自动恢复选牌界面与已选状态；
  - 串行化多角色同帧触发的 `GenericHookGameAction`，避免并发选牌覆盖单例手牌选牌任务；
  - `Hook.BeforeSideTurnStart` 提前切换后，`OnTurnStarted` 不再二次抢夺正在选牌角色的视角。
- **修复选遗物单边加锁未释放与共享事件回切阵亡视角**（`SEL-05`、`EVT-01C`）：
  - 移除 `RelicSelectCmd.ShouldSelectLocalRelic` 中残留的单边 `CardSelectOpen` 手动锁，统一由覆盖层实时探针守卫；
  - 共享事件串行结算完毕后若原主控角色已阵亡，自动回退至首位存活槽位。

### 性能优化
- **大幅消除进房黑屏与卡顿峰值**：在单机回环模式下关闭冗余的 `CombatStateSynchronizer`、`ChecksumTracker` 与 `CombatReplayWriter`，并完善房间退出清理（`RoomExited`）与 `MAP-04` 过渡守卫。
- **降低切角色与战斗主线程开销**：将 `TopBar` 遗物/药水栏、`CombatUi` 结束回合按钮与 `ACT-01` 队列检查的高频反射调用改为缓存强类型委托，并复用 `_relicModelPool` 与 `_existingHandChildren` 等临时集合，显著减少 GC 分配。

## v1.1.1 (2026-12-15) — 战后奖励读档黑屏与商店退房黑屏热修

### Bug 修复
- **修复战后选择奖励界面执行快速 SL 或退出重进（保存并退出后继续游戏）时黑屏卡死的问题**（`RWD-02`、`RWD-05B`、`RWD-07`）：
  - 将战后奖励串行弹窗改为后台异步调度并立即返回，避免阻塞战后存档恢复（`StartPreFinishedCombat` → `LoadRun` → `Transition.FadeIn`）导致黑幕无法消退、ESC 与快速 SL 锁死；
  - 将奖励串行门控升级为会话级可取消实例，在快速 SL、保存退出与对局清理时自动轮换重置，并在离开房间时自动清理全体角色未关闭的奖励栈。
- **修复 `v0.115.0` 下进入商店后无法前往下一个房间（黑屏卡住）的问题**（`SHP-03`）：
  - 适配 `v0.115.0` 新增的 `MerchantRoom.BeforeExit` 多人离开商店同步屏障，离开商店时自动为全体本地角色（含阵亡角色）完成退出确认。
- **加固篝火退房屏障与先古事件读档恢复**（`RST-01C`、`EVT-01A`）：
  - 修复队伍存在阵亡角色或未选完篝火直接点击地图离开时 `AfterAllRestSitesCompleted` 可能挂起黑屏的问题；
  - 修复涅奥/先古事件全员选完后读档恢复（`isPrefinished=true`）时重复启动多角色待办序列的问题。

## v1.1.0 (2026-12-13) — 适配 STS2 v0.115.0、全事件联机同步加固、多愚者扎穿标识与切人性能优化

### Bug 修复与兼容性
- **适配《杀戮尖塔 2》v0.115.0 事件系统签名变更 & 全事件流程加固**（`EVT-01A/B/C`、`EVT-03`、`RWD-02`）：
  - 修复 `v0.115.0` 中 `EventSynchronizer.Events` 签名变更导致滑溜吊桥（`SlipperyBridge`）等独立事件第 2 名角色无法继续决策的问题；
  - 新增独立事件未全员完成前点击“继续”自动跳转至下一位待决策角色的防漏做保护；
  - 串行化共享事件跨角色选牌与自定义奖励弹窗（如变形树林 `MorphicGrove`、互殴 `PunchOff`、战斗假人 `BattlewornDummy`），避免多弹窗同帧叠压。
- **修复商店多名角色无法连续购买删牌服务的问题**：切换角色时完整重绑各自独立的 `MerchantCardRemovalEntry`。
- **修复战斗第 2 回合结束按钮消失及篝火切人悬停越界、奖励标签 `[lb]P2[rb]` 转义问题**。

### 新增功能与体验优化
- **多名愚者“扎穿”同时显示与槽位区分**（`CMB-12A/B/C/D`）：多名愚者同场时敌人身上的扎穿层数全部可见，图标叠加 `P1`/`P2` 槽位色角标、悬浮窗显示 `P1 扎穿的箭` 与剩余拔出攻击次数、实体箭矢按槽位染色并错开角度。
- **贴近原版多人联机呈现与交互**：左侧原版联机头像面板支持直接点击切人与展开手牌/牌组详情；查看右上角牌组或抽弃牌堆时按键切人实时同步刷新对应角色牌堆。
- **大幅降低切人与房间切换卡顿**：复用能量球 `NEnergyCounter` 节点池与幽灵手牌按钮对象池（附带干净中文卡牌悬浮预览），静默投票阶段零 UI 重绘。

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
