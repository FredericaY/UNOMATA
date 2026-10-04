## Context

动机与交付范围见 [proposal](proposal.md)。本次涉及输入、Core 宿主、敌人效果、渲染及全局暂停，满足跨模块设计条件。下文保留设计时的方案与初值说明；2026-10-04原功能及追加目标连线已获用户最终验收，实际类型、调校与证据见[实施记录](../../../../Docs/HACKING_LOOP.md)，不将原始计划描述当作未完成项。

已核对的实现：GameApp 注册 Player/Input/Wave/Audio/Aim/Enemy/Shooting；StartHackCommand 和 SelectCardCommand 为空。PlayerController(-20) 与 SAInputAdapter(-10)、PlayerMotor(-5) 驱动输入/运动；PlayerAimPresentation(500) 在 LateUpdate 手动更新 Cinemachine 和 PlayableGraph；ShootingController(600) 消费最终枪口，EnemyStatusView(700) 与 AudioBridge(750) 更新表现。AimSnapshot 只有命中点，没有敌人身份；EnemySystem.ReadCollider 可从碰撞体整数 ID 解析身份。敌人重新启用生成新 Guid。

SetEnemyHackFactorCommand(Guid,float) 已可覆盖 H，但没有有效期；同值写入不会发 H 数值变化事件。Core 已是公开 API 可用的同源 DLL，事件同步且拒绝写重入。现有失焦路径会清输入、结束射击、清特效/停声音，因此只设置 Time.timeScale 无法实现此次状态保留。项目有 UGUI/TMP、URP 14.0.12、项目 Renderer 资产和 MagicaCloth2 源码；当前角色布料为 Normal 模式，库还存在独立于 Unity timeScale 的 Unscaled 模式。

## Goals / Non-Goals

**Goals:**

- 让一次渲染所见牌面、一次输入意图、一次 Core 提交和一次目标结算保持身份一致。
- 用一个暂停状态和一致的游戏时间协调所有已接入运行模块，保留状态且不重放输入/时间欠账。
- 明确会话、H 效果、视图各自的生命周期，使关面板、目标重注册、组件停用和场景退出不会互相污染。

**Non-Goals:**

- 不修改 Core 规则、事件和三种 EndReason，不向 Core 加目标或暂停依赖；不创建源码副本或扩大 Editor 验收为 Player 保证。
- 不在这次实现资源、惩罚、AI、波次或通用跨场景游戏重开框架。第三份 change 后续接入本次暂停契约。
- 不用关闭整组业务 GameObject 实现暂停；那会触发注销和清理。真正 teardown 仍走释放路径。

## Decisions

### D1. 状态所有权与依赖方向

| 所有者 | 数据/责任 |
|---|---|
| GamePauseModel / GamePauseSystem | Manual、FocusLost、ApplicationSuspended 原因集合；任一存在即暂停。相同原因重复设置幂等，回焦只移除 FocusLost |
| GameplayClockModel / System | 场景运行上下文、递增的游戏时间和最后推进帧；只在未暂停时推进一次，恢复首帧 dt=0 |
| PlayerInputModel | 原五种持续输入及带输入 epoch、采集帧、事件时间戳、会话/已显示轮次标识的一次性骇入意图；不持有会话规则 |
| HackSystem | 唯一 Core.HackSession、创建/Tick/订阅/退订、死局与 F 窗口、轮次代际及待处理结果 |
| HackModel | 对外只读投影：当前会话/目标身份、牌面快照、计时读数、链数/奖励池/满档/溢出、最终反馈；不成为第二套计时/发牌器 |
| EnemyModel / EnemySystem | 每个敌人的 HP/R/H、限时效果版本/到期游戏时间/所属运行上下文；既有伤害和身份权威保持 |
| Controller / Utility | 采集实际相机、角色位置、物理命中和输入；Command 表达意图，Utility 经接口返回值数据 |
| View / 暂停适配桥 | 卡牌、目标标签、材质、音频、引擎 timeScale、粒子及布料适配；不结算 H、不创建会话 |

注册仍按 Model → Utility → System；Pause/Clock 和 Enemy 先于依赖它们的 HackSystem，保留 Player→Audio→Shooting 既有依赖。Hacking 的 Linking 作为 HackSystem 内的非场景协作者处理结果，委托 Command/System，不另建 MonoBehaviour 业务链。Core 事件先更新缓存/待处理事实，原调用返回后再发布 QF 事件和目标命令，避免监听器写重入及半完成的跨域提交。

实施细化：IHackSessionFactory Utility 负责公开 Core 会话构造，生产使用默认随机源；Editor 验证可注入既有随机输入带并在验证结束后恢复，运行源码不引用验证程序集。宿主每次配置时取得工厂依赖，已创建的会话仍由宿主独占。全局时间/音频/布料适配由 GameplayRuntimeController 内的 EnginePauseLease 持有，等价于下文 PauseRuntimeBridge 的职责，不新增业务状态所有者。

替代方案：让 UI/Controller 各自保存会话或倒计时会产生第二权威；把 H 时效留在单次会话会在切换目标或关面板时丢失，因此不采用。

### D2. 目标获取只在启动时约束

新增独立 IHackTargetWorldQuery / UnityHackTargetWorldQuery，复用现有射线过滤模式而不修改射击 Utility 的可变 ignored 集合。HackingController 在最终相机完成后采集中心射线、角色根位置、场景代际和帧号；System 经 Utility 获取最近实体命中的碰撞体整数 ID，再经 EnemySystem 解析存活目标。忽略玩家自身、Trigger 和诊断层，环境参与最近命中，缓冲满有完整查询兜底；相机起点在实体内、无命中、墙挡住或旧帧均不能启动。

启动要求当前右键瞄准输入有效且有本帧最终相机；骇入按相机中心视线工作，不沿枪口射线，也不把枪口遮挡当作骇入遮挡。距离定义为角色根位置到实际命中点，含边界 25m。此测距点及顶部数字键绑定是工程默认约定。无有效目标的 F 无副作用、不创建会话；候选提示与启动采用同一判定。

启动后保存 EnemyId 值和会话上下文。转头、松右键、遮挡、越距不重查连接条件、不换目标；死亡/注销事实及每帧只读存活复核可结束连接。同一物体重新注册是新身份，不接续旧会话。目标坐标仅由视图适配解析，用于标记，不进入 Core。

替代方案：AimSnapshot 只有位置，不能靠位置猜身份；增加独立目标查询能保持射击几何契约，不引入敌人吸附或穿墙查询。

### D3. 输入事务与帧顺序

项目输入资产保 GUID，在 Player Map 增加 Hack(F)、SelectCard1…5(顶部 1…5)；独立 GameplayControl Map 提供 Pause(Esc)，保证玩法门控时仍能继续。读取 PlayerInput 的当前实例，禁止运行时另造一套键盘监听。Pause Map 由明确的输入绑定持有与释放，不通过 SwitchCurrentActionMap 破坏现有 Player Map。

输入回调只提交值意图。同一帧的选牌携带采集时已经向视图发布并完成显示的 SessionId/RoundRevision；一次轮次最多消费一个索引。新轮最早在下一次玩家可见后的输入批次接收，选择后的其他旧轮输入全部丢弃。暂停、输入源失效、重新绑定会递增 epoch 并清队列。

统一调度如下（执行顺序数值为拟定，实际需验证）：

1. GameplayRuntimeController 的早期 Update(-100)：先处理失焦/系统挂起与 Esc；若本帧暂停或恢复则门控玩法、丢弃未执行意图且 dt=0。暂停判断必须早于运动、计时、动画和射击。
2. 未暂停时先记录该输入批次开始时的会话身份，再推进一次游戏时钟；EnemySystem 清理到期的旧 H；HackSystem 对原活动会话推进时间和死局窗口，记录本帧是否已终止，防止旧 F 被解释为无会话启动。
3. 原输入适配、PlayerMotor 和最终相机/姿态链继续运行。HackingController LateUpdate(550) 取得当前相机，提交候选更新与本帧意图消费；退出结果在公开 Core 调用返回后立即桥接。
4. ShootingController(600) 使用本帧完成的 H 状态及最终枪口结算；若射击杀死正在骇入的目标，目标失效路径在本帧关闭会话。之后 UI 刷新；不得等待死亡动画结束才断开连接。

| 冲突 | 仲裁 |
|---|---|
| Esc 与 F/数字/开火 | 暂停优先，本帧尚未执行的玩法意图丢弃 |
| 多个数字键 | 对存在的选项取唯一最早按下者；最早时间戳并列则全部拒绝，不任选、不按合法性挑选 |
| 有效弃牌 F 与数字 | 弃牌优先；F 在 0.25s 窗口内无效时忽略 F，数字仍可处理 |
| 启动 F 与数字 | 只启动；首轮显示后的新按下才可选牌 |
| 时间到与输入 | 先计时结束；该帧选牌/F 不进入旧局，也不被转成新局启动 |
| 本帧刚结束 | 丢弃属于该批次旧状态的意图；后续新按 F 才重开 |

总时间与死局窗口在一个长帧内都到期时，按较早游戏时间的截止点结束；截止点相同优先 TimeUp。使用分段 Tick 到最近截止点，死局截止后在回调外 Surrender，避免固定全 dt Tick 把更早的死局结束错误标为总时间结束。F 防误触在 elapsed>=0.25s 时结束；死局窗口 elapsed>=2s 时自动退出。新会话/新死局从当前游戏时刻起算，不扣除生成它之前已经过去的帧时间。

新 H 结算和旧 H 到期同帧时先过期旧版本、再应用新版本，随后射击。暂停只冻结时钟，恢复不补算墙上时间或补发旧操作。输入时间戳仅用于批次内先后比较，不成为独立玩法时钟。

### D4. 结束来源与一次性结果

正常 WrongCard/TimeUp/F 弃牌/死局自动弃牌统一消费 Core.HackResult；IsMaxReached 支持满档反馈，OverflowCount 只作为本局已赚取计数。未满档惩罚本次不接入，不宣称已决定未来惩罚方案。

目标失效时先标记宿主结束来源 TargetLost，再在 Core 可写阶段 Surrender 取得只读结果；保留已有溢出，绝不向死目标、替代目标或新身份写 H，不给失败惩罚或死局奖励。宿主来源与 Core.EndReason 分开；不能把一切 Surrender 解释为玩家主动行为。

Core 回调仅暂存结果，公开调用返回后按 SessionId 标记已消费再发结算命令；即使某监听器抛 AggregateException，也检查已经提交的状态并完成最多一次收尾，不盲目重试出牌。死局事件只设置窗口，不在 OnNewRound 内 Surrender。结果 UI 保存值快照，短暂展示不会阻止下一次 F，新会话替换旧反馈。

真正禁用骇入宿主/销毁/退出运行：丢弃输入并退订/释放 Core 引用，不在 teardown 伪造一次成功 H 结算；同一运行中可保留最终计数读数供诊断，独立新运行不继承结果。只隐藏/禁用 View 不改变会话权威；重启 View 后从快照恢复。缺少必需 UI/宿主配置时拒绝启动并一次性报错，不能开启不可操作的新会话。

### D5. H 有效期属于敌人领域

保留 SetEnemyHackFactorCommand(Guid,float) 调试入口，新增带有效期参数的重载，内部统一委托 EnemySystem。带时限更新原子提交 H、效果版本和 ExpireAt；同值 H 也刷新版本/期限，不能依赖现有“数值变化才发事件”判断刷新。无时限调试写入取消已有托管期限，避免旧到期清掉显式调试值。H=0 立即覆盖并移除有效增益/倒计时显示。

EnemyModel.Record 保存效果版本、所属 GameplayContext 和到期游戏时间；常驻 GameplayRuntime 驱动到期，与当前是否存在骇入会话/面板无关。EnemyHackEffectQuery 返回不可变 H/剩余秒数/版本，查询不推进时间；效果变化事实覆盖同值刷新。到期检查读取当前身份和版本，先提交零值/清除期限后通知；事件回调造成注销或再设置时不得继续清新版本。

不同目标独立有效期；A 上的 H 可以与随后骇入 B 并存，仍仅一局接龙。死亡/注销移除其期限，重新注册从配置初值与新身份开始。禁用骇入输入/视图不停止敌人效果钟；整个 GameplayRuntime 被释放而世界仍存活时清除其托管效果，退出场景时移除记录且不向销毁中的对象补发结算。恢复新运行上下文不继承旧期限。

实施细化：到期通知内也可能释放整个运行上下文。EnemySystem在当前到期快照遍历结束前暂存释放请求，随后清除该上下文全部剩余效果；不能因为防重入门控丢弃这次清理。新增回归先复现未到期H残留，再验证延后释放修复。

EnemyStatusView 保留原头顶遮挡和减伤/易伤换算，增加只读剩余时间；禁止在 View 内扣时间或改 H。新的骇入面板忽略环境遮挡与旧头顶 UI 尊重遮挡是两种明确的显示契约。

### D6. 全局暂停与引擎适配

暂停模型持有原因集合，系统不持有场景组件；Controller 将 Focus/Pause 生命周期和 Esc 意图转成命令。Esc 仅在有焦点时切换 Manual，新按下一次只切一次；回焦只解除 FocusLost，系统恢复只解除 ApplicationSuspended。未聚焦启动即暂停，不能先推进一帧玩法。

PauseRuntimeBridge 首次进入暂停时缓存自己要修改的 Time.timeScale、AudioListener.pause 及采用的布料/播放适配状态，然后冻结；最终解除暂停恢复缓存值，释放也幂等恢复。不得恢复成硬编码 1 或 false 覆盖进入前已有状态。正式运行不依赖 Editor 停止更新或 runInBackground=false；即使后台仍有帧也不推进游戏。需要启用后台帧的验证只临时修改并恢复测试状态。

Time.timeScale=0 负责常规时间/物理；手动更新的 PlayerMotor、PlayableGraph/Cinemachine、射击、脚步相位、敌人表现转换和 UI 惯性还要显式读暂停门控。暂停不销毁图、不重绑敌人、不复位冷却；瞄准快照不作为当前可射击 Ready，但冻结画面保持。恢复首帧先采样当前有效输入、重建当帧几何，再放行业务；F/选牌/Jump/Fire 必须先观察释放后新按下，Move/Sprint/Aim/Look 仅取新鲜采样。

恢复门控与订阅恢复分开：最后一个原因解除并由运行时消费ResumePending后，零时间恢复帧可以重建Player/Look订阅，但该帧回调仍被门控；按当前持键状态初始化防重复标志。这样下一个真正可操作帧的新选牌/Jump/Fire/Look事件不会因尚未订阅而丢失。Unscaled布料的局部时间/写入恢复同样等待该零时间帧结束及新姿态可用。

战斗音与原脚步/落地音统一暂停播放进度；已有短尾部恢复后续播，暂停期间不收集新的音效请求。保留 voice 池及相位水位，不因 paused AudioSource.isPlaying=false 抢占或销毁原声音。特效保留粒子/池 slot 与寿命，暂停不执行原 ClearEffects；暂停时也不触发动画结束隐藏。布料通过已安装库的项目适配接口冻结，不修改供应商；Normal/Unscaled 时间路径在运行验证中实测，恢复不积累大步长。

Unscaled实测发现其绕过Magica全局时间缩放。场景运行根因此显式序列化所属布料引用，暂停桥除全局时间外还通过公开SetTimeScale/SetSkipWriting冻结每个有效实例；按Process身份保存/恢复原局部缩放及写入标志，初始异步构建完成后仍处于暂停时补接管。Editor热重载包装在正常释放暂停租约之后保存这些原值，重建后恢复，不能把暂停时的0当成新运行默认。

替代方案：只停 HackSystem 会让 TPS 与 H 期限继续运行；逐对象 SetActive(false) 会注销敌人；仅靠 timeScale 会留下手动图/输入/音频更新，因此均不足。

#### D6.1 Editor脚本热重载适配（2026-10-04用户确认纳入）

已实测MagicaCloth2 2.18.1在Play中脚本热重载时丢失静态管理器与原生资源所有权，现有InitializeOnLoad没有重新初始化。项目新增仅Editor的重载包装：重载前通过组件正常停用路径释放GameplayRuntime，暂存原启用状态与已恢复的引擎时间/音频/布料值，停用输入和布料、完成模拟任务并释放布料实例及管理器；重载后重新建立管理器/PlayerLoop，调用布料公开Initialize/BuildAndRun，待有效后恢复输入和运行根。新运行按真实焦点建立新上下文，不续用旧会话/Manual暂停；整个过程不写Scene/Prefab/配置资产。

供应商管理器未公开完整初始化/释放和主任务完成入口，因此Editor包装在固定2.18.1版本下反射这三个零参数方法及原编译通知方法，集中做版本/签名校验并给出明确失败诊断。在本项目Play期间暂时接管供应商的编译开始回调，使异步布料构建完成后才释放管理器；退出后恢复原订阅。不复制管理器代码，不修改第三方源或引擎/包版本，运行时程序集不依赖Editor包装。布料实例使用公开接口，重新注册前移除旧的MagicaManager PlayerLoop节点，验证每帧只有一次更新。等待构建/重载具备退出清理与有限超时；编译失败未发生重载时恢复原引擎值并停止当前Play，不能留下冻结/静音或半恢复世界。

### D7. 世界空间面板与暂停模糊

#### D7.1 当前目标连线（2026-10-04追加）

HackingTargetLinkView作为面板上的独立View，在面板LateUpdate(650)之后更新。它通过GameApp读取HackModel/暂停/时钟，只用活动TargetId匹配场景显式提供的EnemyController与躯干Collider绑定；不引入业务定位器、不写模型、不重查准星目标，也不改Core。Collider.bounds.center提供随目标移动的稳定躯干点；HackingPanelView仅增加面板左边缘的只读表现坐标入口，连线消费最终惯性位置。

采用两份预置LineRenderer（主线和小端点圈），世界坐标、共享前景材质、青色及屏幕像素近似恒定的细宽，排序低于卡牌面板，不添加Collider或Raycaster。线穿过环境仍可见以识别已绑定对象，但不修改旧头顶UI遮挡。只有活动且面板可见时绘制；目标背后/近裁剪面内隐藏，侧向离屏由相机裁剪，回来恢复。暂停保留最后几何，结束/失效/隐藏即清除；缓存仅用于表现，没有第二份目标或计时权威。场景绑定面向当前三个静止机甲，后续波次生成须显式接入同一表现绑定。

HackingPanelView 在最终相机后读取 HackModel 快照，牌/选项只在轮次更新时建立值缓存，不每帧复制 Core 的整个可变牌数组。当前牌、横向选项、方向、剩余时间、chain、BasePot/MaxPot、满档/溢出、F 提示分区；Empty、Number、Reverse、Wild 有独立图形，键帽位于卡片下方。UI 不高亮合法选项、不重排洗牌结果、不复制接龙判断。死局按现有设计显示红色警告及退出窗口，本阶段无突破奖励。

面板是独立世界空间 Canvas，目标锚点位于准星右侧且靠近角色视觉空间，不挂手臂/躯干骨骼。用最终相机的连续 yaw/pitch 定义角度死区，越界后阻尼追随；位置/朝向平滑与最大偏移分开配置，使用最短角差处理 ±180°，快速转向时受安全区域约束而加快追随。停止转镜头后收稳，不持续大幅摆动；重启/相机瞬移初始化到有效锚点，不从旧场景飞入。暂停冻结惯性状态，恢复不补算离焦时间。

起始工程调校值可用角死区 0.5°、阻尼时间 0.10s、最大角偏移 4°；这些是未验收的可调表现默认，不改变已确认的“极小死区、轻微滞后、空间重量感”。面板轮廓始终在视口安全区域内且不压住准星，3/4/5 张、16:9/16:10/21:9 和窄窗口需实测。外观尺寸/配色/动效通过本次用户观感验收收敛。

采用项目独立 UI/TMP 材质与明确的前景绘制顺序，保留三维透视和惯性但不被墙体/角色遮住；不改供应商或敌人头顶共享材质。所有图形 raycastTarget 关闭，无碰撞体，不抢鼠标或挡射击。首版沿用已有字体可用的短标签、数字和项目图形符号；缺字不得以警告放行，新增字体若确实需要先登记来源/授权。

有效候选显示 F 提示，开始绑定有短促扫描/连接视觉反馈，不建立物理骇入弹丸或额外旅行延迟。绑定标记及目标名称/状态通过当前身份关联；离屏或遮挡时不增加透视追踪箭头，面板仍能表达当前绑定。结束原因、H 与溢出简短显示，默认展示 1.5s 游戏时间，可被新局替换；目标失效明确表达未应用 H。

暂停背景用项目 URP 全屏拷贝/降采样模糊：在世界空间面板和场景透明内容完成后、暂停 Overlay UI 之前捕获当前游戏图像，模糊底图包含骇入牌面；Overlay 只显示简单暂停/继续提示。暂停进入后无需继续模拟场景；分辨率变化重建有限 RenderTexture 并重新捕获，退出/重载释放。接入实际使用的项目 Renderer（含质量档切换），不升级 URP/引入采购包；原 OnGUI 战斗提示在暂停层下统一隐藏。具体渲染 hook 以已安装 URP 源码/API 核对并通过帧捕获验证，不能用纯透明灰层冒充模糊。

### D8. 场景、配置与文档迁移

新增 HackingProfile、HackingPanelProfile、PausePresentationProfile（拟名），运行时复制配置、严禁写回 SO。玩法初值按 proposal 表述，数值合法性在启动前一次验证：距离/总时间/BasePot/H 时长为有限正值、选项 3–5、概率 [0,1]，防误触/死局窗口为有限非负值；0 表示工程测试中的立即可弃/立即自动退出，生产交付使用 0.25/2。视觉配置失败给具体诊断，不留下半创建 UI。

SampleScene 使用已验收角色和静止机甲，正式演示目标初值 H=0；旧 H=0/0.5/1.2 对照保留在既有 Sandbox/显式诊断中。通过 AssetDatabase/Prefab 工作流保存项目引用和 GUID；本次不增加自动重生，重复验证使用显式新运行或隔离目标重置。

| 当前文档/规格冲突 | 本次处理 |
|---|---|
| player-system 要求 StartHack/SelectCard 永远空实现 | delta 替换此骨架约定；Heal/DamagePlayer 继续未实现 |
| player-input-model 固定六动作、失焦表现失效 | 扩充动作并保留旧绑定；输入清理保持，画面改为暂停保留 |
| aimed-shooting / shooting-feedback / audio-system 失焦释放 | delta 区分暂停与真实禁用/销毁，保留原场景并补暂停断言 |
| enemy-damage 无 H 有效期；enemy-status-ui 无剩余时间 | 统一 timed H 写入、按目标计时及只读显示，不改伤害公式 |
| INTERFACE 点击选牌，DEPENDENCIES 固定四张/采购前置，GAME_DESIGN TargetId 占位 | 同步当前规划为键盘 3–5、UGUI/TMP、Unity 目标身份；不宣称已实现 |
| “两条玩法互不暂停” | 表述为骇入不单独暂停 TPS；显式全局暂停冻结两者 |

本次规划同步 Docs/TODO、DEVELOPMENT_PLAN、GAME_DESIGN、INTERFACE、ARCHITECTURE、DEPENDENCIES。实施时新增 Docs/HACKING_LOOP.md 记录真实证据、失败和调校结果，再更新 README 双语/Docs 索引/PROJECT_REVIEW。主 specs 只在验收后同步，不修改前一 change 归档或 rules。

### D9. 验证策略

- 领域：固定可重放输入驱动公开 Core API；测试同帧仲裁、所有截止点先后/相等、一次结算、低/零/同值 H 覆盖、版本与身份隔离、多个敌人独立时效、暂停原因组合、非法配置及回调异常。复用 Tools/CoreUnityFixtures 的输入记录，不复制接龙规则。
- Unity 集成：在真实输入资产/回调路径验证 3/4/5、长按、混合键、未知选项、失焦恢复与 Esc；准星射线覆盖墙/自身/Trigger/密集命中和 25m 边界；完整循环验证射击伤害公式与 H 到期前后。
- 暂停：会话剩余 8s、H 剩余 3s 时暂停墙上 20s 后仍为 8/3；测移动、空中竖速/位置、瞄准图相位、相机、布料、敌人死亡动画、粒子寿命、音频采样和射击冷却冻结/恢复；暂停期间故意继续驱动帧也不得变。验证重复原因、Esc 长按、暂停时退出/禁用、两次独立 Play 和 Domain Reload 的恢复值/订阅清理。
- 视觉与性能：实际达到的 30/60/120fps 下观察面板死区/滞后、快转/±180°/俯仰/瞄准切换和不同画幅；靠墙/角色挡住仍可读；模糊包含牌面。记录 CPU/GPU/分配及池/RT 数量，对照同场景关闭面板/模糊的基线，不预先宣称性能达标。
- 回归：现有 InputBaselineValidation、AimInputSceneValidation、ShootingDomainValidation / ShootingPhysicsValidation / ShootingRuntimeValidation 以及 EnemyPresentationDomainValidation / EnemyPresentationRuntimeValidation 入口执行受影响场景；运行 Core 当前回归并核对发布库新鲜度，不重用历史通过记录。必要的基线调用差异只为适配已批准的暂停契约，不降低准星/手部/伤害验收。
- 用户验收：真实键鼠同时移动、瞄准、射击和选牌，确认 UI 空间感、可读性、暂停模糊与视听恢复。自动断言不能代替观感验收。

## Risks / Trade-offs

- [暂停仍走旧 Stop/Clear/Release] → 修改对应主规格的 delta 与调用门控，保留上下文/声音/池，真实 teardown 单独验证。
- [dt=0 仍执行手动图或状态转换] → 显式门控业务提交与表现推进，恢复首帧零时间并重新完成当帧几何。
- [旧 H 到期清新效果或调试值] → 统一 EnemySystem 写入、版本更新与身份校验；同值刷新独立于数值事件。
- [键盘事件落到尚未显示的新轮] → SessionId/RoundRevision/InputEpoch 校验、每轮单次消费与下一显示批次门控。
- [面板惯性造成读牌困难] → 极小死区/阻尼、偏移上限、安全区域及不同帧率实测，用户确认后保存调校值。
- [模糊漏掉世界 UI 或递归捕获自身] → 捕获位置与 Overlay 分层明确，运行帧捕获/画幅变化/多次启停验证。
- [释放全局暂停后仍静音或时间冻结] → 单一拥有者缓存并恢复原值，暂停中退出/重载/新 Play 专项验证。

## Migration Plan

先验证当前发布库/运行基线；实现纯业务暂停/时钟、宿主及效果所有权，再接输入和各表现暂停适配，最后接世界空间 UI、模糊与场景资产。每步编译并完成针对性验证后继续。所有运行资产修改经 Editor 保存/重载核对；若接入失败，仅撤回本 change 的组件、资源和引用，并恢复其改动前的项目设置，不回滚既有 Core 接入或用户修改。最终真实验收后同步 delta、共享状态与归档；此次 propose 不实施这些步骤。

## Open Questions

没有影响范围或规则的未决产品项。面板精确尺寸、颜色、死区/阻尼强度、模糊半径和轻量反馈节奏在本次原型验收内调校。最终发行平台/后端、资源/惩罚系统和数值平衡属于后续，不阻塞当前 Editor 原型。
