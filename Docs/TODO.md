# 近期计划

> 2026-12-30 更新。[03 号货运廊](Art/Freight03.md)和[单台 Defender 战斗实验](DefenderRound.md)均已验收归档。下一步分别验证重型安保机与敏捷猎杀机，再测试混编。两处场景都只做展示和开发实验，正式关卡另建。

## 近期顺序

无限波次和局内随机能力构筑暂不排期。各阶段具体方案在实施前确认。

- [x] **1. 简化骇入 UI，统一风格。** 当前牌已内置白色方向箭头，计时与收益已分开。见[玩法设计第五章](GAME_DESIGN.md)和[设计稿](Art/HackingPanel.html)。
- [ ] **2. 自制基础建筑模块与样板间。** 正式样板间的路线、临边处理及新增模块待定。
  - [x] Blender 试制重载门框、石墨地板、03 分区墙、低限位器和高设备柜，导入 Unity 独立试景。
  - [x] 用户已试玩 03 号货运廊，整体反馈良好。保留当前工业物流风格。
  - [ ] 正式样板间内结合两类敌人的攻击复核门框进深、掩体高度和可侧移空间。
- [ ] **3. 验证战斗节奏，再分化两种普通敌人。**
  - [x] 单台 Defender 折中原型。缓行、蓄力直射、遮挡后主动换位，接通生命、死亡、胜利和 R 重试。
  - [x] [柜角绕行与射界确认](DefenderRound.md#柜角换位)。实测玩家沿柜面往返时，机甲在两侧分别完成换位和一次完整重新蓄力。
  - [x] [机甲贴地与步态](DefenderRound.md#机甲贴地与走跑)已调整。站桩接牌、横移闪避、绕柜、挡弹与重试通过实机回归，用户确认本轮试玩通过。[11 项任务](../openspec/changes/archive/2026-12-30-defender-combat-round/tasks.md)已完成，四份主规格已同步。
  - [ ] 重型安保机负责慢速推进和强预警火力，敏捷猎杀机负责快速侧移、追近和轻伤骚扰。各自先单独测试，再验证混编时保留躲避路线。
- [ ] **4. 做一关可从头玩到尾的线性关卡。** 用敌人站位、交叉火力、视线和掩体安排递进。先用临时终点验证开场、遭遇、失败重试和通关，为关底战预留空间。
- [ ] **5. 设计并接入一位关底 Boss。** 造型、阶段和招式另行讨论，之后验收从入场、战败重试到通关的完整流程。
- [ ] **6. 实战平衡与打磨。** 复查下方的提前结算问题，再完善光照、特效、音频、性能和整关回归。

## 延后验证的数值问题

- [ ] **只接几张就按 F 结算，可能比继续接牌更划算。** 先记录，暂不改配置。按当前步枪每发 20、每秒 8 发，满血 Defender 100 HP、基础减免 95%、BasePot 10 估算。假设结算后首发立即命中、持续全中，从首发到致死用时为 `(命中数 − 1) / 8` 秒，不含骇入时间。

| 结算系数 H | 单发伤害 | 所需命中数 | 射击用时 |
|---|---:|---:|---:|
| 0（未骇入） | 1 | 100 | 12.375 s |
| 0.3（3 张） | 6.7 | 15 | 1.750 s |
| 0.5（5 张） | 10.5 | 10 | 1.125 s |
| 1.0（10 张） | 20 | 5 | 0.500 s |
| 1.2（例如满档上限为 12） | 24 | 5 | 0.500 s |

从 5 张接到 10 张只节省 0.625 秒射击时间，H 从 1 提高到 1.2 对该目标也没减少命中数。10 张是否满档取决于动态上限。在战斗实验场中，对比短链、长链和满档的总击杀时间（含骇入）、受伤和中断情况。回复功能落地后再计入溢出收益。以上为理论估算，尚未验证最优打法。

## 原 Phase 3 推进路线（2026-09-20，历史对照）

前两份已验收归档。原第 3 份未创建，其中敌人攻击、玩家受伤和重试移到小型敌人阶段，关卡推进按上方新顺序另行设计。阶段对应见[开发规划](DEVELOPMENT_PLAN.md)。

| 顺序 | 拟用 change | 交付目标 | 对应原阶段 |
|---|---|---|---|
| 1 | [integrate-cardchain-core-unity](../openspec/changes/archive/2026-09-20-integrate-cardchain-core-unity/proposal.md) | 同源 Core 库实际导入 Unity，完整会话可运行 | 原 Phase 4 的技术接入前移 |
| 2 | [unity-hacking-loop](../openspec/changes/archive/2026-10-04-unity-hacking-loop/proposal.md) | 数字键选牌、空间UI/目标连线、目标H结算/到期及全局暂停；47/47完成，已验收归档 | 原 B4 + Phase 3 + 部分 Phase 4 |
| 3 | `unity-arena-combat-loop`（搁置） | 原拟合并敌人战斗与小规模波次 | 原 B3b/B3c 与最小战斗闭环 |

### 已确认的交互与 UI 边界

- **数字键直接选牌**：备选牌从左到右横向排列，对应 `1/2/3`；四张、五张时顺延为 `1/2/3/4`、`1/2/3/4/5`。三张起步，布局与输入覆盖 Core 已支持的 3–5 选项，具体难度曲线另定。
- **按下瞬间提交**：一次新按下只选择当前轮的一张牌，持续按住不重复出牌、不作用到下一轮；不采用辅助键加鼠标方向或松开确认。无会话或对应选项不存在时，不向 Core 提交无效索引。
- 鼠标持续控制镜头、右键瞄准和左键射击；选牌不切换鼠标用途、不单独暂停TPS；失焦/Esc全局暂停同时冻结两条玩法。位置对应的键位固定，每轮牌面使用 Core 已洗牌的结果，UI 不按合法性重排。
- F 保持启动/主动弃牌语义：启动防误触窗口内忽略，窗口后新按下 F 弃牌；被忽略或持续按住的输入不延迟触发。
- **快捷键与牌面数字明确区分**：快捷键放卡牌下方的小键帽区域，牌面中央保留接龙数字；特殊牌有独立符号，Empty 显示开局空牌。
- 沿用 [玩法设计](GAME_DESIGN.md) 的世界空间、角色附近、科幻全息面板方向，不附着于敌人。显示当前牌、横向选项、剩余时间、链数、方向、BasePot/MaxPot 进度及满档/溢出/结束反馈；UI 消费真实会话数据，不持有第二套规则或计时。
- **空间表现已确认**：准星右侧世界空间面板，极小死区/轻微惯性形成漂浮感和重量感，不随手臂躯干晃动；墙体和角色不遮牌。精确尺寸/配色/阻尼及不同画幅可读性已在第2份完成运行与用户验收。首版用既有UGUI/TMP，不采购UI包。
- **全局暂停已确认**：失焦自动暂停/回焦继续原局；Esc手动暂停/继续，回焦不解除已有手动暂停。玩法时间、运动/动画/布料/VFX/音频冻结，背景连同牌面模糊；恢复不补发旧输入。

### 1. Core 接入 Unity — `integrate-cardchain-core-unity`

- [x] 完成 [integrate-cardchain-core-unity](../openspec/changes/archive/2026-09-20-integrate-cardchain-core-unity/proposal.md)。技术接入及运行验收已完成并归档；[20 项任务](../openspec/changes/archive/2026-09-20-integrate-cardchain-core-unity/tasks.md) 已全部完成，两份主规格已同步。当前验收范围明确为 Unity 2022.3.62f3 编辑器，独立 Player/IL2CPP 构建另行确认与验证。
- **范围**：保留 `CardChainCore/src/Unomata.Core/` 为唯一开发源，修复 [预检](CORE_COMPATIBILITY.md) 已定位的兼容 API，建立可重复的 Unity 库构建/导入流程；tests/console 保留 .NET 8，不建立两份人工维护源码。
- **验收**：重新运行 Core build/test/Console；由 Unity Editor 实际导入同源生成库，在隔离入口通过公开 API 验证三种结束、满档冻结/溢出、事件清理及重复运行。记录生成物与源码对应关系，DLL 构建成功不替代 Unity 运行验收。目标平台/构建后端仍待确认；本次提案明确仅验收当前 Editor，不能由此宣称独立 Player/IL2CPP 通过。
- **不包含**：正式 HackSystem/Linking、F/选牌输入、骇入 UI、目标绑定与 H 时长、回血/同步率、敌人 AI/波次，以及引擎或包升级。

本次实际验收：Core 两目标零警告构建，333 项测试、10 组 Console、16 组发布检查通过；Unity Edit 127 个断言，独立 Play 周期及重载后每次 8 场景/106 个断言通过；射击 28 项与输入/跳跃/布料 17 项回归通过。最终 SampleScene 非 Play、未修改，Console 零错误/警告。证据、曾遇问题及平台限制见 [Core 接入记录](CORE_COMPATIBILITY.md)。

### 2. 最小骇入操作、目标联动与全局暂停 — unity-hacking-loop

- [x] 完成[unity-hacking-loop](../openspec/changes/archive/2026-10-04-unity-hacking-loop/proposal.md)：用户确认原功能及追加目标连线验收通过，**47/47项完成**，十份正式规格已同步并归档。连线43项专项与保存重载检查通过，最终Console零错误/警告；保留本机90–96fps等原始实测，不补写未提供的测量明细。见[归档任务](../openspec/changes/archive/2026-10-04-unity-hacking-loop/tasks.md)和[实施记录](HACKING_LOOP.md)。
- **范围**：HackSystem拥有会话创建/Tick/订阅/释放，接入准星目标、F/数字键、空间UI与独立全局暂停。启动检查瞄准/视线/距离，之后松右键、转头、遮挡/越距继续绑定原目标；目标死亡/注销则结束、保留溢出、无惩罚、不写或转移H。先用静止机甲，目标身份归Unity，Core没有TargetId。
- **目标效果**：结束时通过现有 `SetEnemyHackFactorCommand` 把结果 H 覆盖到原目标，并按配置计时清零；新结算更新有效期，旧计时不得清除新效果。满档不提前写入新 H，已有 H 在会话期间仍按原有效期运行。
- **验收**：实际完成“瞄准目标 → F → 数字键接牌 → 结束结算 → 射击伤害变化 → 效果到期”；覆盖 3/4/5 选项、长按不连选、三种结束、死局窗口、重复输入、目标死亡/注销/重新注册、失焦/禁用/退出清理，回归移动射击并验收 UI 观感。
- **已确认初值**：25m、默认3选项（验收4/5）、会话20s、BasePot10、SolvableRate0.95、WildAppearRate0.05、F窗口0.25s、死局窗口2s、H期限10s；均集中配置，最终平衡另定。
- **输入顺序**：暂停优先；多数字只取唯一最早者、最早并列不出牌；有效F弃牌优先，窗口内F无效不挡数字；启动同帧不盲选；计时到期先于输入，本帧结束不凭旧F重开。完整顺序与效果版本规则见[设计](../openspec/changes/archive/2026-10-04-unity-hacking-loop/design.md)。
- **阶段边界**：显示 Core 满档/溢出结果，接入死局提示与超时弃牌；真实回复库存/回血、SyncRate/死局突破奖励及未满档 HP/SyncRate 惩罚留后续。固定难度和溢出读数不算资源系统完成。AI/波次、手柄、Combo、多目标、完整菜单和 UI 包采购不并入。

### 文档对齐与后续决策

- 旧 IK 22/37 保留历史，不成为前置。
- 第1份技术接入状态保持；第2份已对齐并实现INTERFACE数字键选牌、DEPENDENCIES的3–5选项/UGUI与TMP、GAME_DESIGN的目标身份/暂停。含追加目标连线的用户验收已通过，十份主规格已同步并归档。
- 旧波次规格只约定 [WaveModel 与 WaveSystem 骨架](../openspec/specs/wave-system-scaffold/spec.md)。关卡推进、重试和敌人生命周期在相应 change 中明确，现有骨架保持原状。
- 真实回复库存/回血、SyncRate/掉落/死局奖励与未满档惩罚另行规划；保留已确认的满档免罚、H 冻结与收益保留规则，其余方案和数值仍为 TBD。

## 本轮已完成

- [x] 回顾代码、工程、历史归档与搁置原因，保留旧计划快照。
- [x] 对照 VG2GroupProject 当前标准核对并补齐规则：QFramework、Unity MCP、文档同步与 Git 纪律；Codex 作为唯一开发客户端。
- [x] 恢复 Unity 2022.3.62f3、MCP 与 .NET SDK 8.0.425；Core 三项目构建成功，恢复阶段实际重跑 139 项测试通过。
- [x] 输入基线修复通过 150 个自动断言、15 种错误配置；真实 TPC 场景注入验证同帧消费及跨落地不连跳。
- [x] 清理 Audio 场景残留，两个独立 Play/Stop 与音频复验通过，最终 Console 零错误/警告。
- [x] 用户对“恢复到暂停前阶段”作出阶段验收确认；保留未逐项记录的物理键鼠日志边界，不宣称瞄准姿态问题已解决。
- [x] restore-player-input-baseline 的 21 项任务收口，三个 delta 同步主规格并归档。见 [归档任务](../openspec/changes/archive/2026-09-18-restore-player-input-baseline/tasks.md) 与 [验收记录](INPUT_BASELINE.md)。

- [x] **完成并验收 [fix-over-shoulder-aim-locomotion](../openspec/changes/archive/2026-09-18-fix-over-shoulder-aim-locomotion/proposal.md)**：47/47 项完成；八方向行走、纯向前举枪奔跑、移动跳落、枪口/双手、相机与音频已修复，用户确认最终验收全部通过。正式规格已同步；见 [归档任务](../openspec/changes/archive/2026-09-18-fix-over-shoulder-aim-locomotion/tasks.md) 和 [验收记录](AboutTheAnimation.md)。
- 新实现替代旧 `aim-ik-rig-constraint`；旧 22/37 及未验收 delta 保留历史，不自动标为完成，也不在本轮另行归档。

- [x] **完成并验收 [unity-shooting-damage-loop](../openspec/changes/archive/2026-09-19-unity-shooting-damage-loop/proposal.md)**：B2a/B2b + B3a 胶囊受击，33/33 项完成。仅右键瞄准时左键连发、无限弹药、真实枪口射线，独立 HP/减免/骇入系数结算与死亡，现有特效/声音及轻微射击动作均已接入。81 项领域、9 项物理、27 项完整输入、21 项反馈边界和 417 组完整矩阵通过；三档帧率、一分钟连发与受影响输入/布料回归已完成。2026-09-19 用户确认最终验收通过，五份正式规格已同步；见 [归档任务](../openspec/changes/archive/2026-09-19-unity-shooting-damage-loop/tasks.md) 与 [射击基线](SHOOTING_BASELINE.md)。


- [x] **完成并验收 [unity-enemy-presentation](../openspec/changes/archive/2026-09-19-unity-enemy-presentation/proposal.md)**：原 26 项与用户追加的 TMP 资源整理 3 项共 **29/29** 完成。mech_defender 待机/受击/死亡、血条/减伤/易伤和身份生命周期均已通过自动验证及用户最终验收；三份主规格已同步归档。TMP 所用资源保 GUID 归入 ThirdParty/UI/TextMeshPro，无引用示例与重复配置已清理并复验。详见 [敌人验收记录](ENEMY_PRESENTATION.md)。
- [x] **当前人物与基础战斗表现小阶段完成**：移动、瞄准、射击、胶囊/机甲受击与表现均已验收；完整游戏循环和后续方向仍待下一次讨论。


## 已确认的骇入设计（Core与Unity宿主/H消费已验收）

- [x] 同步 GAME_DESIGN、INTERFACE 及相关当前文档：满档后 H 冻结为 `MaxPot / BasePot`，后续合法接牌只增加回复充能；接错、超时、弃牌保留已获充能。
- [x] 统一满档免罚：以 latch 判断，满档后不因骇入中断扣血或扣同步率；未满档惩罚方案与数值仍待定。
- [x] 统一 F 语义：启动防误触窗口内忽略，窗口结束后新按下 F 主动弃牌；被忽略或持续按住的输入不延迟触发。

以上勾选记录设计统一；Core的HackSession、H冻结与溢出计数已完成，Unity的F/数字输入、目标H与期限已接入并验收；实际回复库存和惩罚仍未实现。

## 已完成：complete-cardchain-session（28/28，已归档）

- [x] 完成 [complete-cardchain-session](../openspec/changes/archive/2026-09-19-complete-cardchain-session/proposal.md) 的规格同步与归档，28/28任务全部完成；[任务清单](../openspec/changes/archive/2026-09-19-complete-cardchain-session/tasks.md) 保存逐项实施状态。
- A4–A7 已完成：会话/计时/8个事件、配置与数据隔离、动态奖励池、冻结 H、三种唯一结束及只读结果、五种可重放 Console。
- 发牌器原问题已由4个失败反例复现；修复同轮值重复与可变牌泄漏后，原139项及新增179项共318项全部通过，零跳过；最终三项目 build 零警告。
- Console 验证10组通过：默认/all、五种单模式、两种非法参数，以及包含脚本失配/步数上限/重放的编译后宿主检查。实际 overflow 结果为 chain15/base10/max12/H1.2/overflow3。
- [Unity 兼容性预检](CORE_COMPATIBILITY.md) 已执行：C#9 源码探测因文件作用域 namespace 失败，同源 netstandard2.1 候选因泛型 Enum.GetValues 失败；迁移清单和单一源码 DLL 方案已记录，不宣称 Unity 已可运行。
- 证据位于忽略目录 `.utmp/cardchain-session/`，含 baseline/final build/test、generator-before/after、Console 日志/检查 JSON 与 compatibility 报告；没有复用历史测试结果。
- 实际回复库存/回血、HP/SyncRate 惩罚、F 输入与防误触、目标检测/UI/Linking、H 时长、敌人 AI/波次留后续。

2026-09-20 的推进路线保留作历史对照，当前优先级见页首。

此前人物阶段的射击、敌人表现与 TMP 整理统一收口，提交和推送结果以 Git 记录为准。

本轮反馈的非瞄准奔跑穿枪、举枪动作混合、快跑下半身和起跳时序均已修复并获用户最终认可。举枪仅纯 W 可跑；A/S/D 与斜向即使 Shift 也走路。

## 保留的待定项

- 骇入系数 H 与基础减免率 R 已区分，敌人伤害按 `D * (1 - R * (1 - clamp(H, 0, 1))) * (1 + max(H - 1, 0))` 结算，已实现并验收。Core 生成端已实现满档后冻结 H 和溢出计数；Unity实际消费及独立目标期限已接入并验收，当前原型默认H持续10s，最终平衡留后续。
- 原 A/B 分工仅作为工作流编号，人员、时间与目标平台未重新确认。
- 未满档惩罚、同步率/充能库存与最终平衡仍为TBD。当前原型的UGUI/TMP方案、25m/0.25s/2s/H10s已确认；视觉参数已在unity-hacking-loop内实测调校并获用户认可。
- 本次射击采用的 SciFiEffects 素材已完成所需兼容适配及运行/用户验收；其余未使用素材的 Shader 遗留和新增跳跃玩法仍留后续。走跑跳动画衔接、武器挂点和双手 IK 已由瞄准修复完成。

当前“射击 + 骇入接龙”操作与目标效果已验收。战斗实验场已接入敌人攻击、玩家死亡和重试。正式关卡流程与关底 Boss 待开发。阶段规划见 [DEVELOPMENT_PLAN.md](DEVELOPMENT_PLAN.md)。

移动瞄准阶段复验记录（2026-09-18）：侧向/后退举枪跑观感未通过，明确改为举枪仅纯 W 可跑，A/S/D 与斜向即使 Shift 也走路；本轮新规则专项 20 项、30/120fps 各 30 项、实际输入链 17 项、保存引用 82 项均通过；最终规则已获用户认可；旧方向跑录像仅作历史证据。

跳跃阶段反馈记录（2026-09-18）：首帧腿部响应滞后及 AirR→AirL 重播。已改为同帧起跳混合和物理相位驱动的连续动作，30/60/120fps 各 8 项、60fps 动作回归 30 项、输入/布料 17 项及保存引用 79 项通过，保存重载已确认；用户已确认观感验收通过。
