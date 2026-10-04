# audio-system Specification

## Purpose

定义基于 QFramework 的音频数据、请求事件和 Unity 播放桥接，支持角色脚步与落地音，明确动画相位检测、音频参数和表现组件之间的职责边界。

## Requirements

### Requirement: QF AudioModel 持有音频资产引用

`AudioModel`（`AbstractModel`）SHALL 持有脚步音 `AudioClip[]`、落地音 `AudioClip` 与 `MasterVolume BindableProperty<float>`。音频表现启用绑定时 SHALL 经配置 Command 和 AudioSystem 注入资产，不直接写 Model；Model SHALL NOT 包含播放逻辑。

#### Scenario: AudioBridge 注入后 Model 字段有效
- **WHEN** Play Mode 启动且 AudioBridge 完成启用绑定
- **THEN** `AudioModel.FootstepClips.Length > 0` 且 `AudioModel.LandingClip != null`

#### Scenario: Model 不含播放逻辑
- **WHEN** 阅读 AudioModel.cs 源码
- **THEN** 文件内 SHALL NOT 包含 AudioSource 或任何播放、停止调用

### Requirement: QF AudioSystem 提供 PlayFootstep / PlayLand / Play 接口

`AudioSystem`（`AbstractSystem`）SHALL 暴露 `PlayFootstep(Vector3 pos)` / `PlayLand(Vector3 pos)` / `Play(SoundId id, Vector3 pos)` 三个公开方法，内部通过 `this.SendEvent` 发送对应 QF Event，不直接持有 `AudioSource` 或任何 MonoBehaviour 引用。

#### Scenario: PlayFootstep 发送 FootstepPlayedEvent

- **WHEN** `AudioSystem.PlayFootstep(pos)` 被调用
- **THEN** QF 总线广播 `FootstepPlayedEvent { Position = pos }`

#### Scenario: PlayLand 发送 LandPlayedEvent

- **WHEN** `AudioSystem.PlayLand(pos)` 被调用
- **THEN** QF 总线广播 `LandPlayedEvent { Position = pos }`

#### Scenario: AudioSystem 不持有 MonoBehaviour 引用

- **WHEN** 阅读 AudioSystem.cs 源码
- **THEN** 类内 SHALL NOT 声明任何 `AudioSource`、`MonoBehaviour`、`GameObject` 类型字段或属性

---

### Requirement: SoundId 枚举预留所有音效类型

`SoundId` enum SHALL 保留 `Footstep`、`Land`、`GunShot`、`HitSurface`、`HitEnemy`、`UIClick`。脚步/落地与枪声、表面/敌人命中音 SHALL 实装；`UIClick` 保持预留。新增射击音效 SHALL 不改变既有枚举值的对应关系。

#### Scenario: 枚举值齐全
- **WHEN** 阅读 SoundId.cs 源码
- **THEN** 存在 `Footstep`、`Land`、`GunShot`、`HitSurface`、`HitEnemy`、`UIClick` 六个枚举值

#### Scenario: 射击相关音效可播放
- **WHEN** 有效射击或表面/敌人命中事实请求对应音效
- **THEN** SHALL 播放配置声音，枪声位于枪口，命中音位于实际命中点；同一事实不重复请求

---

### Requirement: QF Event 定义为 struct 放 Audio 目录

`FootstepPlayedEvent`、`LandPlayedEvent`、`SoundPlayedEvent` SHALL 定义为 `struct`，放置于 `Assets/_Project/Scripts/Gameplay/Audio/AudioEvents.cs`，位于 `Unomata.Gameplay` 命名空间下。

#### Scenario: Event 文件存在且为 struct

- **WHEN** 检查 `AudioEvents.cs` 源码
- **THEN** 三个类型均以 `public struct` 声明，无任何继承，无字段以外的逻辑

---

### Requirement: AudioBridge 用 Update 相位驱动出声

角色脚步/落地播放 SHALL 由实际动画相位和接地/落地状态驱动，不依赖供应商 AnimationEvent SendMessage。SHALL 支持非瞄准及瞄准方向运动、速度混合与状态过渡，不再只接受旧状态名、Walk/Run 白名单或单一 clip 权重超过一半的条件。

现有脚步/落地资产、两个播放端、音频 Model 与外部 Command/Event 契约 SHALL 保留。脚步采样 SHALL 按实际使用动作标定，使用独立相位去重，保持每个有效落脚事件一声；脚步播放可中断前段避免重叠，落地每次一次。旧 Walk/Run 相位和短音筛选仅作现有动作的基线，不假定自动适用于新动作/速率。

组件接入 SHALL 初始化当前相位，停用/销毁 SHALL 清理订阅、停止本组件播放并重置检测状态，重新启用不补播停用期间的事件。SHALL 不把运行时辅助组件写回场景。

#### Scenario: 脚步音链路端到端
- **WHEN** 非瞄准或瞄准时按任一方向行走并出现有效落脚
- **THEN** SHALL 每步一声，声音与实际脚部接触相位协调，不因动画名称变化失声

#### Scenario: 跑步音均匀无重叠
- **WHEN** 非瞄准向前后、侧向、斜向奔跑，或举枪纯向前奔跑并切换到其他方向行走
- **THEN** SHALL 按当前动作节奏播放，无重复叠播或与脚步明显错拍，不沿用旧固定间距假定

#### Scenario: 落地音链路端到端
- **WHEN** 原地跳或移动跳结束并发生实际落地
- **THEN** SHALL 每次落地只播放一声，不因多个过渡状态重复触发，也不因新状态名称漏播

#### Scenario: 禁用 AudioBridge 后音效消失
- **WHEN** 禁用音频桥接组件
- **THEN** 本组件的脚步/落地 SHALL 停止且不再触发，没有旧角色或动画事件播放端继续重复出声

#### Scenario: 静止站立无杂音
- **WHEN** 角色静止、被阻挡停住或处于无脚部接触的空中状态
- **THEN** SHALL 不产生无实际落脚的移动脚步音；原地转身仅在存在真实踏步动作时按接触相位出声

#### Scenario: 落地后回到静止无杂音
- **WHEN** 落地后回到静止，或重新启用音频组件
- **THEN** 相位 SHALL 从当前动作初始化，不补播跨越状态或停用期间的假脚步音

#### Scenario: 事件订阅不泄漏
- **WHEN** 反复禁用/启用、销毁音频对象或退出运行
- **THEN** 订阅 SHALL 成对清理，一次请求最多一次播放，无销毁后回调和场景持久化运行辅助组件

#### Scenario: 多动作混合中仍有脚步
- **WHEN** 方向或速度混合时没有任一 clip 的权重超过 0.5
- **THEN** 有效落脚 SHALL 仍得到单次播放，不因主导权重门槛静音，不因多个参与 clip 重复出声

### Requirement: GameApp 注册 AudioModel 和 AudioSystem

唯一业务入口 GameApp SHALL 按 Model → Utility → System 的依赖顺序注册，AudioModel 先于 AudioSystem，AudioSystem 保持在 PlayerSystem 之后。运行时 SHALL 能获取已初始化的音频 Model。

#### Scenario: AudioModel 先于 AudioSystem 注册
- **WHEN** 阅读 GameApp.cs 源码
- **THEN** AudioModel SHALL 在 Model 阶段注册，早于 AudioSystem 及 System 阶段

#### Scenario: AudioSystem 可在运行时获取 AudioModel
- **WHEN** Play Mode 下经 GameApp 获取 AudioModel
- **THEN** SHALL 返回非 null 的实例

### Requirement: PlayFootstepCommand / PlayLandCommand 封装音频调用

脚步与落地 Command SHALL 将位置参数转交 AudioSystem 对应播放请求，无返回值，不复制领域规则或直接操作 AudioSource。动画相位及实际落地检测 SHALL 经同一 Command → System → Event 链路触发音频，保留外部显式调用能力。

#### Scenario: PlayFootstepCommand 路由正确
- **WHEN** 发出 PlayFootstepCommand(pos)
- **THEN** AudioSystem.PlayFootstep(pos) SHALL 被触发一次

#### Scenario: PlayLandCommand 路由正确
- **WHEN** 发出 PlayLandCommand(pos)
- **THEN** AudioSystem.PlayLand(pos) SHALL 被触发一次

### Requirement: SampleScene 音频生命周期辅助组件只在运行时创建

SampleScene 的 Audio 对象 SHALL 保留 AudioBridge、两份 AudioSource 和有效音频引用，Animator/姿态引用 SHALL 指向当前项目角色。SHALL NOT 持久化运行时退订辅助组件、内嵌临时 MonoScript 或缺失脚本槽。订阅 SHALL 成对释放；不再需要的辅助组件无需创建，也不得依赖失效的场景保存项。

#### Scenario: 场景保存与重载后无残留
- **WHEN** 保存 SampleScene 并重新加载
- **THEN** Audio SHALL 不含保存的 UnRegisterOnDestroyTrigger 或缺失脚本槽，两个播放端、原音频与当前角色引用保持有效

#### Scenario: 多次启动与退出不报缺失脚本
- **WHEN** 正式场景至少完成两次独立 Play Mode 启动和退出
- **THEN** SHALL 无音频 Missing Script 日志，所需运行辅助对象只在运行时创建且正常释放，不写回场景

#### Scenario: 音频能力不回退
- **WHEN** 检查音频资源并触发脚步和落地播放路径
- **THEN** 音频 Model 与两个播放端 SHALL 有效、可播放原音频且无新增异常；整体听感另经用户运行验收

### Requirement: 战斗声音有独立配置和有界播放

系统 SHALL 从项目配置接入实际枪声及表面/敌人命中音，复用音频请求链并由场景播放端出声。枪声 SHALL 使用已导入武器音效；音量和空间衰减可配置并响应总音量。连发播放 SHALL 使用有界并发/明确替换策略，不能误用脚步短片段筛选或与脚步/落地共用截断通道。

#### Scenario: 连发同时移动和落地
- **WHEN** 持续射击期间行走、跳跃并落地
- **THEN** SHALL 保持枪声节奏和空间位置，脚步/落地继续按其原有相位规则各自播放，不被枪声停止或重复叠加

#### Scenario: 总音量和并发上限
- **WHEN** 调整总音量至零/恢复，或持续开火超过单段声音长度并触及配置并发上限
- **THEN** 所有战斗音 SHALL 响应总音量，播放实例不无限增长，超限按明确策略处理，实际连发听感无明显削波或失控堆叠

#### Scenario: 缺失音效引用
- **WHEN** 必需战斗声音配置为空、缺失或无可播放片段
- **THEN** SHALL 给出一次具体缺项诊断，无空引用/每帧刷错；射击结算仍仅一次，配置未修好不通过视听验收

### Requirement: 战斗声音启停与场景隔离

战斗播放端 SHALL 成对订阅/退订并持有自身的有界播放资源；真正停用、销毁或场景退出 SHALL 停止并释放本上下文声音。失焦或 Esc 全局暂停 SHALL 冻结播放进度并保留原声部，恢复后接续；暂停的声部不能被误认为空闲并覆盖。重新启用 SHALL 不重放停用期间请求。原 Audio 对象的两个脚步/落地播放端及配置 SHALL 保留，新增战斗播放资源不能把运行辅助对象写回场景。

#### Scenario: 连发中失焦和重新启用
- **WHEN** 连发中失焦、停用/启用三次或退出运行
- **THEN** SHALL 在失焦暂停期间无持续出声且保留播放位置；真正停用/退出释放声音，无重复回调或自动补播，恢复后的每次请求只有一次播放

#### Scenario: 保存重载正式场景
- **WHEN** 保存重载 SampleScene 并执行两次独立 Play/Stop
- **THEN** 脚步/落地与战斗引用 SHALL 完整，无缺失脚本、运行临时 AudioSource 残留或范围内未解释警告

### Requirement: 全局暂停同时冻结脚步落地与战斗声音
全局暂停 SHALL 同时冻结原脚步/落地播放端和战斗声音的播放进度及相位检测，不收集暂停期间的新播放请求，不把暂停当成组件重启。解除最后暂停原因后 SHALL 接续原播放，不能重复触发落脚/落地；真正退出仍停止并清理。所接管的全局音频设置 SHALL 恢复原值。

#### Scenario: 多种声音中途暂停
- **WHEN** 脚步、落地或枪声/命中声音正在播放时暂停再恢复
- **THEN** 播放位置 SHALL 冻结后继续，不重播起点、不产生假脚步/落地，音量与有界声部策略保持

#### Scenario: 暂停中退出
- **WHEN** 暂停时退出 Play 或销毁运行上下文后再次运行
- **THEN** SHALL 无全局静音残留、旧声部或旧订阅，原脚步/落地引用保持
