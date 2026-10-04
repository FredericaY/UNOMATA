## MODIFIED Requirements

### Requirement: PlayerController 接管 PlayerInput 回调

`PlayerController` SHALL 保持项目的 QFramework Controller 入口与执行顺序 -20，通过当前 `PlayerInput` 所使用的 **Player** Action Map 接收业务输入，并将 Move、Jump、Sprint、Aim、Fire 分别交给既有输入 Command。业务输入状态 SHALL 由 `PlayerInputModel` 保存；Fire 只表示输入意图，输入回调 SHALL 不直接执行射线、扣血或播放枪声，由独立射击系统在最终当帧姿态就绪后消费。

启用接收前 SHALL 验证 PlayerInput、其动作资产、Player Map 及所需动作存在且类型兼容。验证失败时 SHALL 不留下部分业务订阅，五个业务输入值保持中立，报告含对象、资产/Map 和缺项名称的可操作错误；禁用或销毁 SHALL 不因此抛出空引用。配置恢复后重新启用 SHALL 能恢复输入，每个动作变化只处理一次。

新增 Hack/SelectCard1…5 SHALL 作为带当前会话/已显示轮次标识的新按下意图交给业务仲裁，不在回调内直接推进 Core；Pause SHALL 使用独立可持续接收的控制入口。上述必要动作与原动作一起校验，新增输入失败不得留下半绑定状态。全局暂停时 SHALL 清空玩法输入/待处理意图，保留继续入口。

Move SHALL 反映方向值，Jump/Sprint/Aim/Fire SHALL 反映真实按下或释放状态；SHALL NOT 将所有 performed 回调无条件解释为 true，尤其必须覆盖现有 PassThrough Sprint 的归零事件。

#### Scenario: 禁用 PlayerController 后角色完全无响应
- **WHEN** 在 Play Mode 按住移动/冲刺/瞄准/开火后禁用 PlayerController，再按 WASD / 空格 / 右键 / 左键
- **THEN** 五个业务输入 SHALL 归零并保持中立，不产生新的移动、跳跃、瞄准或开火意图；这里的无响应指这些业务输入，Look 相机直通由其独立适配器生命周期控制，不声称重力或所有动画静止

#### Scenario: Move 输入走 QF 链路
- **WHEN** 正常启用时按 W 并随后释放
- **THEN** Move Command SHALL 使 PlayerInputModel.Move 的 y 为正，并在释放后归零

#### Scenario: 瞄准切换走 QF 链路
- **WHEN** 正常启用时按住并释放鼠标右键
- **THEN** SetAimStateCommand SHALL 使 PlayerInputModel.IsAiming 先为 true 后为 false，后续状态与事件按 player-system 契约变化

#### Scenario: 缺少必要引用或动作
- **WHEN** PlayerInput/动作资产引用缺失、Player Map 不存在，或任一必要动作缺失/类型不兼容
- **THEN** 业务输入 SHALL 保持中立，没有部分输入回调残留，每次失败的绑定尝试只报告一条包含完整缺项的诊断，不每帧刷错；随后禁用/销毁不抛异常

#### Scenario: 冲刺和开火释放
- **WHEN** Shift 按下后释放并产生当前 PassThrough Sprint 的归零回调，或鼠标左键按下后释放
- **THEN** 对应 Sprint/Fire 状态 SHALL 从 true 回到 false，不能因回调仍处于 performed 阶段而卡在 true；Fire 输入回调不直接调用武器或伤害逻辑，射击系统读取释放状态后停止后续发射

#### Scenario: 骇入输入不绕过同帧仲裁
- **WHEN** 同帧收到 F、多个数字键或 Esc
- **THEN** 回调 SHALL 只记录一次性意图，由 hacking-session-host/global-pause 的优先级消费，不在新轮重复提交或先射击后处理暂停

### Requirement: UnomataPlayer.inputactions 资产

`Assets/_Project/Settings/UnomataPlayer.inputactions` SHALL 继续作为项目自有的 StarterAssets 输入副本，保留现有 GUID 和 **Player** Map。该 Map SHALL 持久包含 Move、Look、Jump、Sprint、Aim、Fire；原有动作及绑定 SHALL 保留，新增 Aim/Fire 均为 Button，分别绑定 `<Mouse>/rightButton` / `<Mouse>/leftButton`，参与 KeyboardMouse 控制方案。Player Map SHALL 新增 Button 类型 Hack（F）、SelectCard1…5（顶部数字键1…5）；项目资产另有 GameplayControl Map 的 Button Pause（Esc），暂停时仍可用，不改变 PlayerInput 的当前 Player Map。

PlayerArmature 的 PlayerInput SHALL 使用该项目资产、defaultActionMap=Player、InvokeCSharpEvents。SHALL NOT 为修复旧规格里的 PlayerCharacterControls 名称而重命名实际 Player Map。修改 SHALL 保存至源资产并可经重导入/重新打开工程恢复，不能依赖仅存活于内存的动作实例。第三方输入资产 SHALL 不被修改，本 change 不添加手柄 Aim/Fire、骇入或暂停绑定。

#### Scenario: 副本资产存在
- **WHEN** 检查项目输入资产和它的元数据
- **THEN** 项目副本 SHALL 存在、GUID 与 StarterAssets 原件不同，且保持本次修改前的项目副本 GUID

#### Scenario: Aim 和 Fire Action 可读取
- **WHEN** 从 PlayerInput 当前动作实例查找 Player/Aim 与 Player/Fire
- **THEN** 两者 SHALL 均非 null、为 Button，并分别包含右键和左键绑定且可在 KeyboardMouse 下触发

#### Scenario: 重导入后仍完整
- **WHEN** 保存并强制重导入输入资产，再关闭/重开工程或执行等效的独立 Editor 重载，重新进入场景
- **THEN** 原六个动作、新增骇入/选牌/Pause 动作、绑定和默认 Map SHALL 仍正确，启动与退出均不出现因缺少 Aim/Fire 导致的空引用

#### Scenario: 已有输入配置不回退
- **WHEN** 对比输入资产修复前后
- **THEN** Move/Look/Jump/Sprint 的动作标识、现有绑定和控制方案 SHALL 保留，第三方资产与元数据不变

#### Scenario: 暂停入口独立可用
- **WHEN** 全局暂停门控 Player 的玩法输入
- **THEN** 有焦点时 Esc SHALL 仍可解除手动暂停，恢复后 Player Map 原输入及新增骇入输入正常，未改变第三方资产

### Requirement: 输入生命周期清理与恢复

业务输入接收者在禁用、输入源停用（PlayerInput 或当前 Map）、失焦、销毁或离开当前 Play 会话时 SHALL 释放自己的订阅并将其拥有的业务输入状态清为中立。Look 适配器 SHALL 对相同输入源失效和自身生命周期清理相机缓冲。全局暂停 SHALL 同样清空玩法输入与一次性意图，保留有效的暂停控制订阅；失焦触发的暂停 SHALL 保留业务会话，不能因输入解绑而结束骇入或销毁射击上下文。SHALL NOT 为清理未初始化对象而创建新的 GameApp 或重启架构。

恢复到有效输入源后 SHALL 可重新接收输入而不叠加订阅；Jump/Fire/F/数字选牌不得重放失效前的按下请求，须先观察释放及新的按下；Move/Sprint/Aim/Look 根据恢复后的有效采样处理，不能取用旧缓存。初始化前即禁用的组件也 SHALL 能在首次启用后工作。

#### Scenario: 连续禁用和重新启用
- **WHEN** 对 Controller 与适配器分别执行三次启用/禁用循环，再释放并重新按下各输入
- **THEN** 输入 SHALL 正常工作，一次输入变化只有一次相应处理，不累积回调；每次禁用后无残留业务或相机输入

#### Scenario: 按住输入时停用 PlayerInput 或 Map
- **WHEN** 按住输入时停用 PlayerInput 或 Player Map，随后重新启用
- **THEN** 状态 SHALL 清为中立，停用期间不接收业务输入；恢复后可接收新的操作，Jump/Fire 不重放旧请求

#### Scenario: 失焦与恢复
- **WHEN** 按住移动、瞄准或开火时切走窗口，在窗口外释放，再返回
- **THEN** 失焦时业务和 Look 缓冲 SHALL 归零；返回后不残留移动/瞄准/开火，释放并重新输入可正常响应

#### Scenario: 首次未启用与安全销毁
- **WHEN** 组件在 Start 之前被禁用、绑定失败后销毁，或正常运行后停止 Play Mode
- **THEN** 清理 SHALL 不抛异常、不隐式创建架构；首次真正启用可绑定，后续独立 Play 会话从中立输入开始

#### Scenario: 暂停清队列与恢复门控
- **WHEN** 暂停前采集过选牌、暂停中按住 F 或 Fire，再恢复
- **THEN** 旧意图 SHALL 无效，F/选牌/Jump/Fire 需观察释放再新按下；Move/Sprint/Aim/Look 只取恢复后有效采样

### Requirement: 瞄准表现生命周期与当前状态一致

相机、动画、身体转向和枪口表现接入时 SHALL 读取当前权威瞄准状态并订阅后续变化，不依赖必须先收到一次未来事件。停用/销毁 SHALL 解除本组件订阅并清理其姿态/镜头/输出；重新启用 SHALL 恢复当前状态，不累积订阅。清理 SHALL 不创建架构。失焦或 Esc 引起的全局暂停 SHALL 保留并冻结当前姿态、镜头和动画进度，同时关闭当帧可射击输出；真正输入源停用/组件销毁仍按生命周期清理。恢复后 SHALL 先建立新的当帧几何，不能把冻结期间的旧快照当 Ready。

#### Scenario: 首次启用时已按住瞄准
- **WHEN** 输入先进入瞄准，随后表现组件首次绑定或重新启用
- **THEN** 表现 SHALL 立即读取当前意图并正常进入瞄准，不要求用户先松开再按一次才能同步

#### Scenario: 组件停用不继续切镜头
- **WHEN** 单独停用相机/姿态桥接组件，再改变瞄准输入
- **THEN** 被停用组件 SHALL 不响应旧事件写镜头或姿态；恢复后从当前状态接续，三次循环不叠加回调

#### Scenario: 失焦与场景退出
- **WHEN** 按住瞄准/方向时切走窗口、停用输入源或退出场景
- **THEN** 表现 SHALL 不保持失效瞄准结果，清理不抛异常/创建新架构；返回或新运行后按现有有效采样恢复，Jump/Fire 仍需释放重按

#### Scenario: 暂停中的瞄准画面
- **WHEN** 举枪、转镜头或移动跳落过程中全局暂停
- **THEN** 姿态/镜头 SHALL 冻结在原状态且不可开火，恢复后按当前有效输入接续，无图销毁重建造成的动作归零
