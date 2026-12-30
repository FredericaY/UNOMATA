# 开发阶段规划

> 2026-12-30 [单台 Defender 实验](DefenderRound.md)已通过试玩验收并[归档](../openspec/changes/archive/2026-12-30-defender-combat-round/tasks.md)。下一步分别制作重型安保机和敏捷猎杀机，再测试混编，另建线性关卡。关底一位 Boss，设计留待讨论。原阶段编号用于追踪各模块，实际开发顺序见[近期计划](TODO.md)。无限波次暂缓。
> A/B 沿用历史工作流编号（A=Core，B=Unity），不假定当前仍有原定人员分工。

## 阶段与现状

| 阶段 | 交付标准 | 当前状态 |
|---|---|---|
| Phase 0 环境与资产 | 工程、框架、资产与基础验证入口可用 | 工具环境已恢复；输入修复与场景验证通过，恢复阶段已获用户整体确认 |
| Phase 1 Core | Console 可完整运行一次骇入，规则/事件/结束路径有测试 | A1–A7 已实现并通过独立自动验收；[complete-cardchain-session](../openspec/changes/archive/2026-09-19-complete-cardchain-session/proposal.md) 三份主规格已同步，28/28任务完成并归档 |
| Phase 2 Unity TPS | 玩家与敌人可以相互攻击，战败可重试 | 已验收移动、瞄准、射击和敌人表现。单机甲实验场已验收蓄力直射、柜角换位、玩家受伤、死亡和胜负重试 |
| Phase 3 副线 UI | 移动射击中能迅速辨认当前牌、方向和选项 | 首版数字键、3–5 选项、世界面板及目标连线已验收。新版方向箭头及计时、收益分区已获用户认可并归档 |
| Phase 4 双线联动 | Core 接入 Unity，骇入结果正确作用于目标 | 同源DLL已验收；HackSystem/Linking、目标H期限及暂停已验收；资源系统未实现 |
| 样板间与关卡 | 用工业物流设施体现高空转运站的功能，再串联遭遇、重试和关底战 | [首批五件与独立试景](Art/Freight03.md)试玩反馈良好，已归档并同步[主规格](../openspec/specs/freight-transfer-kit/spec.md)。正式样板间与完整关卡待制作 |
| Phase 5 平衡 | 评估遭遇难度、接牌时长与实战收益 | 已登记短链提前结算问题，调参暂缓 |
| Phase 6 打磨与研究验证 | 回答游戏设计中的双线验证问题 | 未开始 |

## 恢复里程碑 R

恢复运行、输入及移动瞄准里程碑已完成，射击与胶囊受击已于 2026-09-19 验收；当前次序见 [TODO.md](TODO.md)。恢复历史见 [PROJECT_REVIEW.md](PROJECT_REVIEW.md)，射击证据见 [SHOOTING_BASELINE.md](SHOOTING_BASELINE.md)。格式校验通过不替代运行验收。

2026-09-19 用户确认人物与基础战斗表现小阶段完成，随后统一骇入规则并授权创建 complete-cardchain-session。A4–A7 的完整 Core/Console 会话现已实现并通过自动验收；其余未完成阶段保留为后续规划。

## Phase 1 — 独立 Core

A1–A7 已实现；[complete-cardchain-session](../openspec/changes/archive/2026-09-19-complete-cardchain-session/proposal.md) 合并交付 A4–A7，并补齐直接依赖的发牌器防护。

- A1–A3：保留类型和匹配规则，修复同轮反转牌值重复与共享可变牌池；逻辑48张及权重、有解率和洗牌契约保持。
- A4：HackSession 构造/启动、外部计时、当前轮选牌、8个正式事件、数据快照和生命周期边界。
- A5：动态 MaxPot、单向满档、H 冻结、后续溢出计数；刚满档不计溢出。
- A6：TimeUp/WrongCard/Surrender 唯一结束及只读 HackResult；三种原因保留收益，满档标记供 Unity 后续执行免罚。
- A7：默认 all 及五种 Console 场景，固定 seed/输入可重放、有限步完成、异常非零退出；真实演示 10/12/15 对应 H=1.2、溢出3。

实际 build 零警告、完整318项测试通过，Console 默认/单模式/错误参数及失败分支验证通过；证据与边界见 [TODO](TODO.md)。Core 编译预检已执行，直接 Unity 源码及 netstandard2.1 候选构建均定位到不兼容，见 [报告](CORE_COMPATIBILITY.md)；这是当时的兼容调查结论；后续同源DLL技术接入已完成，验收记录见下方Phase 4。

## Phase 2 — Unity TPS

| 编号 | 内容 | 状态 |
|---|---|---|
| B0 | QFramework 骨架 | 历史已归档；Wave/玩家资源仍为占位，骇入已接入 |
| B1a / B1b.1 | 模型、布料、基础动画 | 历史已归档；遗留起跳时序已修复，通过三档帧率检查并获用户认可 |
| B1b.2 | 瞄准动画层与双相机 | 历史已归档 |
| B1b.3 | QFramework 输入桥接与下半身 Strafe | 实现已归档，但 9 项验收未勾选；补验与风险见回顾 |
| B1b.4 | Animation Rigging 上半身瞄准 | 旧 22/37 保留历史；[fix-over-shoulder-aim-locomotion](../openspec/changes/archive/2026-09-18-fix-over-shoulder-aim-locomotion/proposal.md) 承接完整移动瞄准修复，正式场景已接入，自动验证及用户验收通过，47/47 完成并归档 |
| B1c.1 / B1c.2 | 脚步落地音与 Audio QFramework | 已先于 B1b.4 归档，不再作为其未来下游 |
| B2a / B2b + B3a 受击部分 | 瞄准射击、胶囊伤害结算与素材反馈 | unity-shooting-damage-loop 已通过自动验证与用户最终验收，33/33 完成；5 份正式规格已同步，2026-09-19 归档 |
| B3a 资产与表现部分 | 敌人模型、骨架、动画和简单 UI | [unity-enemy-presentation](../openspec/changes/archive/2026-09-19-unity-enemy-presentation/proposal.md) 已实现 mech_defender、三态动画及头顶 UI，自动验证及用户验收全部通过，含 TMP 整理 29/29 项完成并归档 |
| B3b / B3c | 原规划的敌人 AI、波次 | Defender 单机原型已使用 Behavior Designer。WaveSystem 仅有空方法，暂不扩展无限波次 |
| B4 | 骇入目标检测/触发 | 当前相机/25m/存活身份检测、StartHackCommand正式路由已实现并验收归档 |

最小战斗推进时先定义可独立使用的受击契约，再让射击和敌人接入，避免旧清单中 B2a/B3a 互相依赖的表述。HP、减免和死亡规则归 System/Model；Controller 承接碰撞与场景表现。保留 Raycast 射击、Behavior Designer AI 等原设计方向，具体实施通过新 change 明确，不照搬旧伪代码。

当前已确认的两次交付：先由 [unity-shooting-damage-loop](../openspec/changes/archive/2026-09-19-unity-shooting-damage-loop/proposal.md) 完成仅瞄准连发、胶囊 HP/减免/增伤/死亡及现有素材的成套射击反馈，再接入真实敌人外观与简单 UI。第一份使用无限弹药和射线即时命中，曳光只表现；轻微射击动作、枪口/命中特效和声音需要实际运行及用户视听验收。旧清单中的腰射取消，弹匣/换弹、持续压枪、AI/波次和骇入联动不并入第一份。第一份已完成场景接入、领域/物理/输入及完整动作矩阵验证，并于 2026-09-19 获用户整体视听与真实切窗验收确认，33/33 项完成并归档。第二份 [unity-enemy-presentation](../openspec/changes/archive/2026-09-19-unity-enemy-presentation/proposal.md) 已于 2026-09-19 完成自动验证与用户验收并归档：首版采用 mech_defender，接入原配骨架、待机/受击/死亡动画及头顶血条和减伤/易伤提示，复用 HP/R/H、受击及死亡事实；补齐注册/注销的表现同步，死亡立即关闭碰撞而在动作结束后隐藏。AI/波次另行推进。

移动/瞄准修复已完成并获用户验收，后续可进入人物控制与战斗开发。已交付范围覆盖真实枪口几何、双手握枪、八方向行走、纯向前举枪奔跑及移动跳落、自然身体转向、相机碰撞/视差及受影响的音频和生命周期；范围内疑点、缺陷与必要验收已完成闭环。实际射击、换弹、后坐力、敌人和骇入不纳入该 change。

## Phase 3 — 副线 UI

当前牌、3–5横向选项、计时/链数/方向/满档/溢出与结果已接入真实只读投影，数字键新按下直选，独立键帽区分牌面数字；鼠标继续瞄准射击。面板位于准星右侧，已有死区/阻尼和偏移限制，隔离骨骼晃动且环境不遮牌。真实会话、目标H与失焦/Esc暂停已接入；空间感、视听恢复和追加目标连线已获用户最终认可，见[实施记录](HACKING_LOOP.md)。

## Phase 4 — 双线联动

已归档 [integrate-cardchain-core-unity](../openspec/changes/archive/2026-09-20-integrate-cardchain-core-unity/proposal.md)（20/20）与 [unity-hacking-loop](../openspec/changes/archive/2026-10-04-unity-hacking-loop/proposal.md)（47/47）。原拟的 `unity-arena-combat-loop` 未创建，相关工作按[近期计划](TODO.md)拆分。当前仅验收 Unity Editor，发行平台和 Player 后端仍待明确。

- 根据 [Core 预检](CORE_COMPATIBILITY.md) 已完成兼容 API 修复、同源双目标构建及当前 Editor 的 DLL 导入/调用验收；历史复制源码方案已由单一源码 DLL 替代，独立 Player/IL2CPP 验证另行推进。
- HackSystem 管理会话、Tick、订阅与结束；Linking 把 Core 事实转换为 Unity 命令，UI 只表现。
- 复用射击 change 已实现并验收的敌人消费端换算（见 GAME_DESIGN 3.7.3），由 Linking 在会话结束时设置指定目标的 H。Core 的生成规则已确认：未满档用 `ChainCount / BasePot`，满档后用冻结的 `MaxPot / BasePot`；溢出只给回复充能，禁止直接把 H 当剩余减免率。
- 第2份接入弃牌/死局窗口及溢出结果显示，采用已确认固定原型配置，全部期限随全局暂停冻结。实际SyncRate、回复库存/回血及未满档惩罚另行规划；满档免罚和收益保留不变，初值及同帧顺序见TODO和change design。
- 验收正常与失败路径、重复结束、目标消失、场景退出、输入与事件清理。

## 线性关卡与关底战（规划）

03 号货运廊及其战斗副本只做素材展示和敌人开发实验，不并入最终关卡。两种普通敌人分别验证后，另建关卡测试路线、混编遭遇、失败重试和临时终点。关底 Boss 设计另议。

## Phase 5–6 — 平衡、打磨与研究

可玩后再比较短链与长链的总击杀时间及受伤风险，结合关卡节奏评估难度和效果期限。同步率、未满档惩罚与充能缓存另行确认。满档免罚及溢出不再增加 H 是已确认规则。后续处理 VFX、音频、美术和动画手感，并录制游玩结果，回答 [GAME_DESIGN.md](GAME_DESIGN.md) 的验证问题。

详细旧清单保存在 [2026-06-01 快照](Archive/2026-06-01-DEVELOPMENT_PLAN.md)，仅用于追溯当时方案。
