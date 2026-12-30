# 架构与实现边界

> 更新：2026-10-04。正式骇入、目标H期限、世界空间UI/目标连线及全局暂停已接入SampleScene，unity-hacking-loop已通过运行检查与用户最终验收，47/47项完成并归档。所有权与验收边界见[实施记录](HACKING_LOOP.md)。

## 当前部署

| 部分 | 路径 | 实际内容 |
|---|---|---|
| 独立 Core | `CardChainCore/src/Unomata.Core/` | 同源 net8.0/netstandard2.1 纯 C#；完整 HackSession/只读结果；tests/console 为 net8.0 |
| Unity Gameplay | `Assets/_Project/Scripts/Gameplay/` | GameApp、Player、Commands、Events、Audio、Shooting、Enemy 与 Wave 骨架 |
| Unity Core 库 | `Assets/_Project/Plugins/Unomata.Core/` | 同源生成 DLL/来源清单已实际导入并通过 Editor 验收；无源码副本 |
| Unity 骇入 UI / Linking | `Assets/_Project/Scripts/Gameplay/Hacking/`、`Pause/` | HackSystem 唯一 Core 宿主、只读投影、世界面板、独立暂停时钟与引擎适配。首版与面板改版均已验收归档 |
| 原型场景 | `Assets/_Project/Scenes/SampleScene.unity` | 当前角色、机甲射击、骇入面板/连线与全局暂停原型；范围内均已验收归档 |
| 隔离资产验证 | `Assets/_Project/Scenes/Sandbox/` | Audio、BT、MechPack、SciFiArena、SciFiEffects、Shooting |
| 03 号货运廊 | `Assets/_Project/Scenes/Sandbox/Freight03.unity` | 独立试景复用玩家与单个 Defender。Freight03Setup 和 Freight03Run 仅供编辑器组装与验证，场景使用静态模型、URP 材质和实体碰撞，玩法状态仍由既有系统管理 |
| 战斗实验场 | `Assets/_Project/Scenes/Sandbox/DefenderRound.unity` | 只在此副本启用单局、导航、预警、玩家倒地与重试 |

环境版本见 [DEPENDENCIES.md](DEPENDENCIES.md)；项目没有来自 VG2 的 GameArchitecture 或 ShutdownIfInitialized API，不可直接复制其业务生命周期约定。

## 当前 QFramework 组合根

`GameApp : Architecture<GameApp>`，按 Model → Utility → System 注册：

| 层 | 已注册 / 已存在 | 实现边界 |
|---|---|---|
| Model | PlayerModel、PlayerInputModel、WaveModel、AudioModel、AimModel、EnemyModel、ShootingModel、GamePauseModel、GameplayClockModel、HackModel、CombatRoundModel | 值状态、输入epoch、暂停原因、游戏时间、卡牌只读投影、目标H期限/版本；不持有Core会话或场景对象 |
| Utility | IAimWorldQuery、IShotWorldQuery、IHackTargetWorldQuery、IHackSessionFactory | 三条独立物理查询；CoreHackSessionFactory创建正式公开Core会话，Editor验收可注入公开回放 |
| System | PlayerSystem、WaveSystem、AudioSystem、IAimSystem、EnemySystem、ShootingSystem、GamePauseSystem、GameplayClockSystem、HackSystem、GameplayRuntimeSystem、CombatRoundSystem | Enemy/Audio先于Shooting；Pause/Clock/Enemy先于Hack，GameplayRuntime协调期限与会话推进 |
| Command | SetMove/Jump/Sprint/FireInput、SetAimState、PlayFootstep、PlayLand | 输入与音频入口；ResetPlayerInputCommand 统一清理业务输入 |
| 骇入/暂停 Command | StartHack、SelectCard、Configure/Process/EndHacking、Acknowledge/ClearHackPresentation、Begin/Tick/EndGameplay、SetPauseReason、ToggleManualPause | 一次性意图、正式宿主和暂停入口；Heal 仍为骨架 |
| 单局 Command | BeginRound、ChooseDefender、TickRound、DamagePlayer、EndRound | 控制轮次与射击身份、感知、攻击和结算 |
| 表现/适配 | PlayerController、SAInputAdapter、PlayerMotor、PlayerAimPresentation、AudioBridge、ShootingController、EnemyController、EnemyPresentationView、EnemyStatusView、ShootingFeedbackView、CombatAudioView、CombatRoundController、CombatRoundView | 输入/运动/姿态、射击驱动、碰撞注册、效果及独立战斗声音；表现不持有 HP 或重复伤害 |

当前没有正式的跨场景架构启动/关闭和完整重开流程。新增生命周期功能时须先设计，再同步契约。

## 当前数据流和所有权

```text
GameplayControl/Pause + Focus/Pause生命周期 → GameplayRuntimeController (-100)
  → 暂停原因合成/EnginePauseLease → TickGameplayCommand
  → 游戏时钟 → H到期 → Core会话计时（均早于本帧玩法输入消费）
PlayerInput actions → PlayerController (-20) → Command → PlayerInputModel
  Move / Jump / Sprint → SAInputAdapter (-10) → StarterAssetsInputs → PlayerMotor (-5)
  IsAiming → PlayerSystem → PlayerModel 镜像 + AimStateChangedEvent
Look action → SAInputAdapter → StarterAssetsInputs.look → PlayerMotor 轨道意图

PlayerMotor 位移/身体朝向 → PlayerAimPresentation.LateUpdate (500)
  → Cinemachine ManualUpdate（最终混合/碰撞镜头）
  → 手动图推进 dt（基础动画 + 躯干，双臂权重为 0）
  → 采样当帧手/肩 → PrepareAimFrameCommand → AimSystem → AimPoseQuery
  → 独立武器/握把目标 → 同图零时间求值双臂约束
  → CompleteAimFrameCommand（实际枪口、手部可达性）→ AimModel 最终快照
  → HackingController (550) → ProcessHackingFrameCommand → HackSystem
      → 独立相机目标查询 / 一次性F与数字意图 → Core.HackSession
      → 公开Core调用返回 → HackResultLinker → SetEnemyHackFactorCommand
  → ShootingController (600) → TickShootingCommand → ShootingSystem
      → IShotWorldQuery → EnemySystem（HP/减免/增伤/死亡）
      → ShotFiredEvent / EnemyDamagedEvent / EnemyDiedEvent → VFX / 简单提示
      → AudioSystem.Play → SoundPlayedEvent → CombatAudioView（24 声部）
  → HackingPanelView (650) → 读取时间与轮次投影 / 有限惯性 / 完整呈现后确认轮次
    → HackCardView / HackingPanelGraphic → 按投影显示牌值、方向和键帽
  → AudioBridge (750) → Command / AudioSystem / Event → 原两个 AudioSource
  → PauseBackgroundView (900) / URP Feature → 一次捕获、等尺寸双轴模糊、Overlay
  → MagicaCloth AfterLateUpdate
```

移动/瞄准修复已于 2026-09-18 完成验收；射击完整矩阵及用户视听、真实切窗验收已于 2026-09-19 完成。旧 StrafeController / AnimatorAimBridge / CameraAimBridge / AimTargetDriver 不再挂载到交付角色；原脚本/控制器保留历史参考，不能与新方案共同启用。

PlayerInputModel 拥有业务输入；PlayerModel.IsAiming 仍是 PlayerSystem 同步的镜像。Look 仅为相机表现输入。PlayerMotor 是唯一胶囊位移/根朝向消费者；来自 StarterAssets 的项目适配保留 2/5.335m/s、1.2 跳高与 -15 重力，供应商源文件不变。

AimModel/System 只保存值数据和 Utility 接口，不持有场景组件。PlayerAimPresentation 只负责场景采样与表现调度；基础姿态与双臂使用同一个手动图，两遍求值但每帧只推进一次时间，禁用 RigBuilder 自动图。非瞄准枪随当帧基础右手，瞄准枪独立解算，再由双手跟随。正常移动不重开瞄准过渡。

2026-09-18 输入修复已补齐持久化 Aim/Fire，加入绑定校验与生命周期清理，并将 SetAimStateCommand 改为先写 PlayerInputModel；自动回归 150 个断言通过。原故障证据见 [恢复记录](ENVIRONMENT_RECOVERY.md)，当前实现与验收边界见 [INPUT_BASELINE.md](INPUT_BASELINE.md)。

输入自动回归已覆盖重新启用、错误配置、释放及模拟失焦；恢复阶段已获用户整体确认，瞄准修复由 `fix-over-shoulder-aim-locomotion` 完成，并于 2026-09-18 获用户单独验收，正式规格已同步。Look 为适配器直通，主 spec 已同步当前输入与生命周期契约。Jump 的 Model 表示按钮状态，下游 SA 缓冲只接收新按下请求，不能反向改写 Model。

## 射击与目标所有权

ShootingSystem 同时核对 AimModel 的 Solution 与 Snapshot：前者必须是当前帧 Ready，后者允许 Ready 或稳定的 MuzzleObstructed；过渡被遮挡状态覆盖时不会误放行。实际射线从最终枪口出发，命中最近环境/敌人，不以相机目标替代伤害目标。ShotId 由独立射击上下文和单调序号组成；上下文释放后旧请求无效。

EnemyModel 注册表只保存值状态、碰撞体整数 ID 和去重水位；EnemyController 启用注册，禁用/销毁注销，并在死亡或外部注销时关闭碰撞。EnemySystem 提交注册/注销后发布类型事实，EnemyViewBinding 为每个 View 管理订阅、只读快照及身份隔离。EnemyPresentationView 独占 Renderer/Animator，机甲死亡动作结束后隐藏，胶囊使用立即隐藏配置。EnemyStatusView 在最终相机之后显示血量及减伤/易伤并处理遮挡，不拥有权威 HP；显示数值复用 DamageCalculation。系数 H 的设置经过 Command/System，资产只提供初值。当前实现/验收边界见 [敌人表现记录](ENEMY_PRESENTATION.md)。

轻微后坐由 PlayerAimPresentation 接收射击事实，在下一帧最终对齐之前改变枢轴位移，继续由同一图和双臂约束求值。战斗效果与声部拥有独立世界空间运行根对象，命中点不会随角色移动。详细接口见 INTERFACE，运行与素材证据见 SHOOTING_BASELINE。

## Core 的现状与目标

公开类型已有 CardData、各枚举、HackDifficultyConfig、HackSession 和只读 HackResult；SessionState、CardChainRules、OptionGenerator 保持 internal，仅测试拥有内部访问权。Console 只使用正式公开 API。

HackSession 是单次、单线程、外部 Tick 驱动的权威会话，保存配置副本、规则状态、当前轮、计数及生命周期；查询与每个 OnNewRound 订阅者获得独立深复制。状态完整提交后才通知，写重入被拒绝，监听器错误在本批次通知完成后汇总报告。Result 保留全部合法链数，满档后 H 用冻结 MaxPot 计算，额外接牌只增加溢出量。

OptionGenerator 按牌值无放回并保留两份 Reverse 的抽样权重，容量守卫按不同值计数；生成结果不再引用可变共享牌池。没有 CardData.CanFollow，也没有 Combo 或 TargetId 的占位实现。

完整Core与Console已通过自动验证；Unity目标绑定、F/数字UI和H期限已实现并验收。实际库存/回血/惩罚未实现。当前接口见[INTERFACE.md](INTERFACE.md)，证据见[HACKING_LOOP.md](HACKING_LOOP.md)，同源DLL历史验收见[CORE_COMPATIBILITY.md](CORE_COMPATIBILITY.md)。

## Core 的 Unity 技术接入（2026-09-20）

Tools/Build-CoreForUnity.ps1 以唯一运行源码构建 netstandard2.1 并暂存，CoreUnityImport 经只读校验、AssetDatabase/PluginImporter 导入且保留 GUID。生成库只依赖 netstandard；tests/console 仍使用 net8.0。导入后核对已加载 MVID 与来源清单，避免磁盘新库与内存旧库混淆。

CoreUnityValidation 与每次 CoreUnityValidationRun 位于 Editor 隔离范围，显式调用公开 API；会话、输入记录、事件及更新订阅均由一次验证拥有，退出/取消/重载时释放并恢复后台运行设置。它们不调用 GameApp、不注册正式骇入系统、不持有玩家或敌人状态，不在 SampleScene 自动运行。8 个共享会话场景、异常/快照检查和生命周期证据见 CORE_COMPATIBILITY。

## 目标结构（尚未全部实施）

```text
Unity Controller → Command / Query → QFramework System / Model
                                      ├─ HackSystem → Core.HackSession
                                      ├─ Enemy / Wave / Player / SyncRate
                                      └─ Event / BindableProperty → View / UI / Audio

Core.HackSession 原生事件 → Linking → Unity 业务命令与表现事件
```

- HackSystem 拥有会话创建、Tick、订阅、结束与释放；Controller 不再独立持有第二套权威会话。
- Core拥有卡牌规则、发牌、计时、奖励池与结果，不依赖Unity。ChainCount包含溢出；未满档H=ChainCount/BasePot，满档后H=冻结MaxPot/BasePot；额外接牌只增加溢出计数。Unity宿主及H消费已接入，实际回复库存另行实现。
- System/Model 拥有敌人 HP、减免、波次和同步率；场景对象与显示由 Controller / View 管理。
- Linking 负责不同领域之间的解释和转换，在会话结束时把结果 H 应用到指定目标，不能把“骇入削减系数”直接当作“敌人剩余减免率”。Unity 依据 latch / IsMaxReached 执行满档免罚，管理 HP、SyncRate、回复充能及效果持续时间；不能以 H>=1 代替满档状态。
- Unity 输入层在启动防误触窗口内忽略 F，窗口后新按下 F 主动弃牌；Core 不感知按键窗口，计时与系统结束入口照常运行。
- Core同源DLL技术接入已通过Editor验收；正式HackSystem/Linking、空间UI和全局暂停已由[unity-hacking-loop](../openspec/changes/archive/2026-10-04-unity-hacking-loop/proposal.md)接入并验收归档，Player/IL2CPP单独验证。

### unity-hacking-loop 当前实现（已验收归档）

- 追加目标连线由`HackingTargetLinkView`在面板更新后消费活动TargetId和场景显式敌人/Collider绑定，以两份共享材质LineRenderer连接实时躯干位置与面板左边缘。它没有目标/会话权威，不发业务命令；面板仅提供只读几何入口，暂停冻结，结束/身份失效隐藏。

- `Editor/MagicaClothReloadBridge`只协调固定第三方布料版本的脚本重载资源，不进入Gameplay程序集或持有卡牌/敌人权威状态。通过运行根正常停用先释放上下文，用Editor SessionState暂存组件启用状态和引擎原值，布料有效后重建新运行；编译失败恢复原值并结束当前Play。反射边界与版本见DEPENDENCIES。

- Pause Model/System合成手动/失焦/系统挂起原因，独立游戏时钟仅在未暂停时推进；Controller负责引擎时间/音频/布料适配和原值恢复，System不持有场景组件。
- HackSystem拥有唯一Core会话，HackModel仅发布只读投影；输入携带会话/已显示轮次/epoch，Core回调返回后再经Linking应用结果。
- EnemySystem拥有每目标H期限/版本，效果钟独立于会话和面板；同值续期、更低/零值覆盖、重注册和旧到期隔离。
- 最终相机后采集准星目标，启动后不持续要求瞄准/视线/距离；目标死亡/注销结束且不写H。面板准星右侧带微小死区/惯性，暂停模糊包含牌面。
- 受管理场景的失焦路径已改为暂停保留；真正禁用/销毁仍释放。无GameplayRuntime的隔离旧场景维持原输入失焦防护。恢复事件可发生在Update之间，ResumePending由下一真实帧消费；该帧保持引擎冻结到零时间门控完成，防止墙上时间跳变。完整所有权与帧顺序见[设计](../openspec/changes/archive/2026-10-04-unity-hacking-loop/design.md)。

## 单机甲实验场的单局生命周期

[DefenderRound](DefenderRound.md) 复用 GameApp、GameplayRuntime、PlayerModel、EnemySystem 和现有骇入宿主。CombatRoundModel 保存轮次、敌人身份、阶段、感知、时钟余量和射线值。CombatRoundSystem 判定射界稳定性、蓄力、锁向、胜负与一次性命中，PlayerSystem 负责扣血和恢复。行为树按搜索、蓄力、巡移的优先级提交意图。

- CombatRoundController 依据上一帧确认的感知移动。DefenderNavigation 在场景侧检查射线两侧余量，按最后目击点筛选可达射位，保存 NavMesh 路径和当前拐点。路径耗尽或受阻后再选路，未目击时只用场地搜索点。重开清空路径与感知计时。

- ShootingController 在 600 执行，CombatRoundController 在 620 先检查敌人存活再结算直射。遮挡检测和开火使用相同射线起点，锁向后冻结方向。暂停沿用 GameplayGate。
- 结算时关闭玩家输入、运动、骇入和射击组件。保留暂停宿主和结算视图。R 重新注册机甲，复位位置、镜头与运动，生成新轮次、瞄准、射击和骇入宿主身份。重试不重载场景，不重建全局架构。
- 机甲动作由 EnemyPresentationView 驱动，战斗副本在独立上身层播放受击。DefenderFootworkView 仅在动画求值后校正四足步态与外观高度，不写导航根和业务状态。生命、攻击提示、受击、结算和音效由 CombatRoundView 读取状态表现。静态场景不装配战斗控制器。

## 已知架构债与下一步

瞄准/输入和 Build Settings 恢复历史见[PROJECT_REVIEW.md](PROJECT_REVIEW.md)。H 冻结、溢出计数与 F 复用已接入。库存、回血、惩罚、正式敌人分化和整关重开流程仍待实现。Wave 目前仅有骨架，线性关卡是否复用它待设计。当前实现与验收边界见[INTERFACE.md](INTERFACE.md)及[TODO.md](TODO.md)。

## Audio 场景清理补充（2026-09-18）

SampleScene/Audio 已移除误保存的 QFramework.UnRegisterOnDestroyTrigger 及其孤立内嵌 MonoScript。恢复阶段保留 AudioBridge 和两份 AudioSource；当前瞄准修复版改为显式成对订阅/退订，不再依赖该运行辅助组件，两个播放端及原音频保留。两次运行与音频复验通过，详见 [输入基线记录](INPUT_BASELINE.md)；没有修改框架/供应商源码。


## 举枪奔跑方向限制（用户复验修订）

PlayerSystem 以权威 IsAiming / Move 计算当前方向是否允许奔跑，`SprintDirectionQuery` 只读返回；PlayerMotor 结合原始 Sprint 缓冲执行。举枪仅纯前向可跑，A/S/D 与斜向（包括 W+A、W+D）同帧封顶 2m/s；纯前向与非瞄准仍可达 5.335m/s。零输入保留正常制动。原始 Sprint 不被清除，持住 Shift 回到纯 W 或退出瞄准即可恢复奔跑。

表现层在方向受限时清零 Gait，方向本身继续平滑混合；AimLocomotion 仅正前方接 Run，其他方向只接 AimWalk。旧 Run_45…315 已断开，包括旧子树和脚步相位引用。它们作为未采用实验资产保留，配置入口不会重新生成或挂回。

跳跃表现补充：PlayerMotor 只读公开 JumpTakeoffSpeed / VerticalVelocity / JumpTriggered；PlayerAimPresentation 同帧显式 CrossFade 到起跳，并以竖直速度映射 AirPhase，JumpStart/InAir 共用连续 AirR 姿态。Animator Jump 参数已成对移除，改为 AirPhase/VerticalVelocity；物理和落地音的所有权不变。
