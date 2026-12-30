# UNOMATA

UNOMATA combines third-person shooting with a real-time, UNO-inspired card chain for hacking enemies.

## Current status

**2026-12-30 — [Defender combat round](Docs/DefenderRound.md) accepted and [archived](openspec/changes/archive/2026-12-30-defender-combat-round/tasks.md).** The one-on-one sandbox supports telegraphed shots, flanking, player damage, victory, defeat and R to retry. Playtesting led to improved foot contact, movement and targeting around cover. [Freight 03](Docs/Art/Freight03.md) remains a static showcase. Both scenes are development sandboxes. [Next](Docs/TODO.md) we will prototype a heavy security unit and an agile hunter. A separate linear level and one final boss are planned. The boss design is still open.

**2026-10-04 — hacking, pause and target connection accepted and archived:** The user confirmed final acceptance, including the cyan line from the active enemy to the floating panel. All 47 tasks are complete and ten capabilities are synced to main specs; see the [archived change](openspec/changes/archive/2026-10-04-unity-hacking-loop/proposal.md) and [evidence record](Docs/HACKING_LOOP.md). Original measurements, including the local 90–96fps result at a 120fps target, remain unchanged. Player resources and Player/IL2CPP remain future work.

Recovery was accepted on **2026-09-18**. The pre-restart baseline was commit `b501cde` (2026-06-01). At that point the prototype lacked a complete combat round.

- Implemented: card types, validation and option generation in the standalone Core; character/model integration, movement, aim cameras, QFramework input and audio bridges in Unity.
- Accepted and archived on **2026-09-18**: [over-shoulder aiming and locomotion repair](openspec/changes/archive/2026-09-18-fix-over-shoulder-aim-locomotion/proposal.md). SampleScene now provides consistent muzzle alignment and two-hand grips, smooth movement blending, forward-only aimed sprint, and continuous jump poses. A/D/S and diagonals walk while aiming even with Shift; ordinary sprint remains available. Automated geometry, movement, input, lifecycle and 30/60/120fps checks are recorded separately from the user's final visual, audio and focus-recovery acceptance. All 47 tasks are complete and four capabilities are synced to main specs. See the [animation record](Docs/AboutTheAnimation.md). The superseded IK change remains historical reference.
- Accepted and archived on **2026-09-19**: [aimed shooting and capsule damage](openspec/changes/archive/2026-09-19-unity-shooting-damage-loop/proposal.md) are connected in SampleScene and Sandbox_Shooting. Hold right mouse to aim and left mouse to fire; hip fire is disabled. The current rifle uses hitscan, infinite ammunition, per-target damage reduction/hack factors, vendor muzzle/tracer/impact effects, gun/impact sounds and light recoil. The full 417-case shooting/aim matrix, 30/120fps action checks and one-minute sustained-fire checks pass; the user has confirmed final visual/audio and physical focus-recovery acceptance. All 33 tasks are complete and five capabilities are synced to main specs. See the [shooting baseline](Docs/SHOOTING_BASELINE.md).
- Accepted and archived on **2026-09-19**: [enemy presentation](openspec/changes/archive/2026-09-19-unity-enemy-presentation/proposal.md). SampleScene now uses mech_defender with idle/hit/death animations, health bars and reduction/vulnerability labels. Enemy runtime checks pass at 30/60/120fps; the capsule baseline remains in Sandbox_Shooting. See the [current evidence and play instructions](Docs/ENEMY_PRESENTATION.md).
- [complete-cardchain-session](openspec/changes/archive/2026-09-19-complete-cardchain-session/proposal.md) is complete and archived, delivering A4–A7: complete standalone sessions, rewards/results, isolated snapshots, generator safeguards and five reproducible Console demonstrations. At archival, all 318 Core tests and Console checks passed; the original compatibility findings remain in the [Core integration record](Docs/CORE_COMPATIBILITY.md).
- **2026-09-20 Core integration**: the same source now builds net8.0 and netstandard2.1. The generated DLL is imported and exercised in Unity 2022.3.62f3 Editor; 333 .NET tests, 16 publishing checks, Edit/Play session and lifecycle checks, and existing combat/input regressions pass. At that milestone, runtime hacking UI/Linking remained future work; it is now accepted in unity-hacking-loop. AI/waves and Player/IL2CPP builds remain future work. See [evidence and limits](Docs/CORE_COMPATIBILITY.md).
- Hacking rules confirmed on **2026-09-19** (Core rewards/results and Unity input/effects now implemented; resource inventory remains future work): reaching the dynamic maximum freezes H; overflow grants healing charges only; interruptions after reaching that maximum carry no hacking penalty; a fresh F press surrenders after the startup input guard. See [gameplay design](Docs/GAME_DESIGN.md) and the [interface contract](Docs/INTERFACE.md).
- Recovery evidence (2026-09-17–18): .NET SDK 8.0.425 is installed; all 139 Core tests pass and Unity MCP/compilation work. The input repair now restores Aim/Fire and lifecycle handling, with 150 automated regression assertions passing. The user has accepted the restored baseline. The serialized runtime helper on Audio has been removed; two independent Play/Stop sessions and audio playback checks pass with no Console errors or warnings. The acceptance record distinguishes automated evidence from the user's overall phase acceptance; it does not invent extra physical-input test logs. See the [input baseline record](Docs/INPUT_BASELINE.md).

Start with the [restart review](Docs/PROJECT_REVIEW.md), [next steps](Docs/TODO.md) and [environment guide](Docs/DEVELOPMENT_SETUP.md).

## Environment and layout

Use **Unity 2022.3.62f3**, **URP 14.0.12** and **.NET 8 SDK** for the independent Core. QFramework is included as source assets, not as a manifest package. See the [dependency register](Docs/DEPENDENCIES.md).

| Path | Responsibility |
|---|---|
| `Assets/_Project/` | Project-owned Unity scripts, scenes, animations and assets |
| `Assets/_Project/Scenes/SampleScene.unity` | Accepted character, shooting, hacking UI/target connection and global pause prototype |
| `Assets/ThirdParty/` | Categorized vendor assets |
| `Assets/QFramework/`, `Assets/QFrameworkData/` | Framework source and configuration; preserve paths |
| `CardChainCore/` | Single Core source, net8.0/netstandard2.1 library, net8.0 tests and Console |
| `Assets/_Project/Plugins/Unomata.Core/` | Generated Unity library, provenance manifest and import metadata |
| `Docs/` | Design, actual architecture, roadmap and verification evidence |
| `Tools/Check-Project.ps1` | Environment and documentation checks; optional Core/spec validation |
| `openspec/` | Existing tracked contracts, active changes and historical archives |

Open the project with the pinned Unity Editor, then open SampleScene. The Editor resolves Build Settings to the correct scene through its GUID; the previously recorded path concern is cleared. For Core, run `dotnet test CardChainCore/CardChainCore.sln`. The console runs five real session demonstrations by default; append `-- --scenario overflow` to inspect frozen H and overflow counts. For explicit Core library staging and read-only verification, use the PowerShell 7.2+ commands in the [environment guide](Docs/DEVELOPMENT_SETUP.md). Personal AI entry files and generated Codex skills stay local; existing tracked OpenSpec history is preserved.

---

# UNOMATA（中文）

UNOMATA 将第三人称射击与受 UNO 启发的实时接龙骇入结合，让玩家在战斗中同时操作两条玩法。

## 当前状态

**2026-12-30 [Defender 战斗实验](Docs/DefenderRound.md)已验收并[归档](openspec/changes/archive/2026-12-30-defender-combat-round/tasks.md)。** 单局已接通蓄力直射、主动换位、玩家受伤、胜负和 R 重试。试玩后修正机甲贴地、步态和柜角锁定。[03 号货运廊](Docs/Art/Freight03.md)保留静态展示，两处均为实验场。[下一步](Docs/TODO.md)分别制作重型安保机与敏捷猎杀机。正式线性关卡另建，关底设一位 Boss，设计待讨论。

**2026-10-04 — 骇入、暂停及目标连线已验收归档**：用户确认包括当前敌人与漂浮面板青色连线在内的最终验收通过，47/47项完成，十份能力已同步正式规格。见[归档change](openspec/changes/archive/2026-10-04-unity-hacking-loop/proposal.md)和[验收记录](Docs/HACKING_LOOP.md)。120fps目标下本机90–96fps等原始实测保持不变。玩家资源及Player/IL2CPP仍留后续。

**2026-09-18** 用户确认恢复阶段完成，项目回到暂停开发时的基线。重启前基线为 `b501cde`（2026-06-01），当时尚未实现单局战斗循环。

- 已实现：独立 Core 的类型、接牌判定、选项生成；Unity 的角色/模型整合、移动、瞄准相机、QFramework 输入与音频桥接。
- **2026-09-18 已验收并归档**：[移动与越肩瞄准修复](openspec/changes/archive/2026-09-18-fix-over-shoulder-aim-locomotion/proposal.md)。SampleScene 已具备一致枪口对齐、双手握枪、平滑运动混合、仅纯向前举枪奔跑及连续跳跃姿态。举枪 A/S/D 与斜向即使 Shift 也走路，普通奔跑保留。几何、动作、输入、生命周期及 30/60/120fps 自动证据与用户最终视觉、听感和失焦恢复验收分别记录；47 项任务全部完成，四项能力已同步主规格。见 [动画记录](Docs/AboutTheAnimation.md)。被替代的旧 IK change 保留历史参考。
- **2026-09-19 已验收并归档**：[瞄准射击与胶囊伤害](openspec/changes/archive/2026-09-19-unity-shooting-damage-loop/proposal.md) 已接入 SampleScene 与 Sandbox_Shooting。右键瞄准、左键连发，取消腰射；当前步枪使用射线命中、无限弹药、单目标减免/骇入系数结算、现有枪口/弹道/命中特效、声音与轻微后坐。完整 417 组射击/瞄准矩阵、30/120fps 动作与一分钟连发检查通过，用户已确认最终视觉/听感和真实切窗验收通过，33 项任务全部完成，五项能力已同步主规格，见 [射击基线](Docs/SHOOTING_BASELINE.md)。
- **2026-09-19 已验收并归档**：[敌人基础表现](openspec/changes/archive/2026-09-19-unity-enemy-presentation/proposal.md)。SampleScene 已接入 mech_defender 的待机/受击/死亡动画、血条和减伤/易伤提示，敌人 30/60/120fps 运行检查通过；Sandbox_Shooting 保留原胶囊基线。试玩方法和本次证据见 [敌人表现记录](Docs/ENEMY_PRESENTATION.md)。
- [complete-cardchain-session](openspec/changes/archive/2026-09-19-complete-cardchain-session/proposal.md) 已完成并归档（A4–A7）：完整独立会话、奖励/结算、数据隔离、发牌器防护及五种可重放 Console 演示。归档时318项 Core 测试及 Console 检查通过，原兼容性诊断保留在 [Core 接入记录](Docs/CORE_COMPATIBILITY.md)。
- **2026-09-20 Core 技术接入**：同一源码构建 net8.0/netstandard2.1，生成 DLL 已在 Unity 2022.3.62f3 Editor 实际导入运行；333项 .NET 测试、16组发布检查、Edit/Play 会话及生命周期验证、既有战斗/输入回归通过。当时后续的正式骇入UI/Linking现已由unity-hacking-loop验收；AI/波次与Player/IL2CPP构建仍留后续。见 [证据与边界](Docs/CORE_COMPATIBILITY.md)。
- **2026-09-19 已确认的骇入设计（Core收益/结果与Unity输入/效果已实现，资源库存留后续）**：达到动态满档后冻结 H，溢出只给回复充能；满档后中断无骇入惩罚；启动防误触窗口后新按下 F 主动弃牌。见 [玩法设计](Docs/GAME_DESIGN.md) 与 [目标接口](Docs/INTERFACE.md)。
- 恢复阶段证据（2026-09-17–18）：已安装 .NET SDK 8.0.425，恢复时 139 项 Core 测试全部通过，Unity MCP 与编译可用。输入修复已补齐 Aim/Fire 和生命周期处理，150 个自动回归断言通过。用户已确认恢复基线可接受；Audio 运行时组件残留已清理，两次独立 Play/Stop 与音频播放复验通过，Console 零错误/警告；验收记录区分自动证据与用户整体阶段确认，不补写未提供的物理输入逐项日志，详见 [输入基线记录](Docs/INPUT_BASELINE.md)。

阅读顺序：[重启回顾](Docs/PROJECT_REVIEW.md) → [近期待办](Docs/TODO.md) → [环境恢复](Docs/DEVELOPMENT_SETUP.md) → [文档索引](Docs/README.md)。

环境固定为 **Unity 2022.3.62f3 + URP 14.0.12**；Core 使用 **.NET 8 SDK**。QFramework 已以源码资产导入。目录职责与上方英文表一致，依赖版本见 [DEPENDENCIES.md](Docs/DEPENDENCIES.md)。

使用指定 Editor 打开工程，再打开 `Assets/_Project/Scenes/SampleScene.unity`。Editor 已通过 GUID 将 Build Settings 解析到正确场景，上轮路径疑点已排除。Core 测试入口是 `dotnet test CardChainCore/CardChainCore.sln`，Console 默认运行五种真实会话；追加 `-- --scenario overflow` 可单独查看 H 冻结和溢出计数。Core 库的显式暂存及只读校验使用 PowerShell 7.2+，命令见 [开发环境](Docs/DEVELOPMENT_SETUP.md)。个人 AI 入口及 Codex skills 本地保留；原有已跟踪的 OpenSpec 历史继续保留。
