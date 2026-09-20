## Context

动机与范围见 [proposal.md](proposal.md)。当前 `src/Unomata.Core/CardChain/` 只有 CardData、配置、状态、规则和发牌器，Console 是占位输出，HackSession/HackResult 尚不存在。

实际发现的接入风险：

- CardData、HackDifficultyConfig 为可变字段类型；CardData.Empty 是共享可变对象，OptionGenerator.Deck 的 readonly 只保护引用，选项直接引用池中对象。会话不能把这些对象当作可信的外部只读数据。
- 逻辑池中每色两张 Reverse，当前按对象无放回抽样仍可能取出两个同值 Reverse；既有“不重复”测试只覆盖一般状态的 50 个 seed，不能证明开局、Wild 后和死局分支。
- INTERFACE 是目标 API 示意，尚未明确参数校验、Random 注入、事件顺序和回调重入；本设计将这些实现选择定为可测试契约。
- 正式项目统一 net8.0 / LangVersion=latest / ImplicitUsings=enable；运行源中有文件作用域 namespace 和泛型 Enum.GetValues。尚无证据表明这些源码可由当前 Unity 编译。

## Goals / Non-Goals

**Goals:** 单个会话拥有唯一权威状态，所有公开操作在返回前完成一致的状态转换与通知；Console 仅通过公开契约消费；验收覆盖真实完整会话和错误路径。

**Non-Goals:** Core 不拥有目标敌人、玩家 HP、SyncRate 或回复库存，不引用 QFramework/Unity。完整运行集成、H 时长、F 窗口与场景释放均由后续 Unity change 设计；本次不添加取消原因、异步调度、多线程或存档。

## Decisions

### D1. 单次实例、单线程、同步驱动

保留公开构造 `HackSession(HackDifficultyConfig config)`，增加 `HackSession(HackDifficultyConfig config, Random random)`。默认构造每个实例创建独立随机源；注入 Random 由调用者保证会话期间独占使用。同配置、seed 和操作序列仅承诺在相同运行时/版本下重放，不承诺 .NET 与 Unity 跨运行时随机序列一致。

状态为 Created → Active → Ended；一个实例只启动一次，不支持复用重置。需要重开时创建新实例，避免旧订阅者/结果混入下一局。Core 不读取时钟，不自动调度；推进时间只认调用者传入的 Tick。

| 调用 | Created | Active | Ended |
|---|---|---|---|
| Start | 生成首轮并激活 | 无操作 | 无操作 |
| Tick | 无操作 | 校验后推进；到零结束 | 无操作 |
| SelectOption | 无操作 | 校验当前轮索引并处理 | 无操作 |
| Surrender | 无操作 | 结算 Surrender | 无操作 |

无操作不发事件、不消耗随机数、不重新校验 Tick/索引。事件分发期间的写调用优先由 D5 拒绝。查询在任何状态可用；构造后链数/溢出为 0，方向 Ascending，MaxPot=BasePot，时间为 TotalTime，当前牌为空牌值、选项为空。

不采用可重启 Session：生命周期语义和测试成本更高，现有设计明确每次骇入新建实例。

### D2. 配置与非法输入

构造时复制并校验配置：OptionCount 为 3、4、5；TargetChainCount 为正整数；TotalTime 为有限正数；两概率为 [0,1] 内有限数。null 配置/注入随机源抛 ArgumentNullException，其余非法值抛 ArgumentOutOfRangeException，不启动会话、不取随机数。不调整底层发牌器既有极端配置测试的适用范围；3–5 是新会话的对外边界。

Active 状态下 Tick(0) 无操作，负数/NaN/Infinity 抛 ArgumentOutOfRangeException；大于等于剩余时间时将其置 0 并超时结束。正的极小 dt 采用内部 double 累计，公开 float 不出现负数。调用顺序就是先后关系：Tick 导致结束后同一宿主帧的 SelectOption 无效；不自行定义帧级“选牌优先”。

活动会话索引小于 0 或不在当前选项范围时抛 ArgumentOutOfRangeException，无状态/随机数/事件副作用；合法索引指向非法牌才算 WrongCard。计数和 MaxPot 的整数运算在提交前 checked，溢出抛 OverflowException，不提交半套状态；不静默绕回或新增一个游戏结束原因。

替代方案是夹取非法数值或把越界当选错牌，会隐藏接入错误或施加错误惩罚，因此采用明确异常。

### D3. 状态与对外快照隔离

私有会话保存配置副本、SessionState、当前牌/选项、计数和生命周期。任何外部可改对象都不能成为权威存储：

- CurrentCard 和 CurrentOptions 的每次读取返回按牌值深复制；数组和元素均隔离，修改、重排或置 null 不改变后续判定。
- OnNewRound 为各订阅者提供独立牌/数组副本，先调用的订阅者不能污染后调用者或其他会话。
- 空牌按 Type=Empty/Color=null/Number=null 创建独立快照，不依赖可能被外部改写的 CardData.Empty。保留 CardData.Empty 自身的单例契约；不承诺 Session.CurrentCard 与模板引用相同，主规格也未要求此引用关系。
- HackResult 是 sealed 只读值快照，公开只读属性覆盖现有设计的字段，构造由 Core 控制；DamageReductionFactor 按已确认公式计算。结束事件所有订阅者可共享该不可变结果。
- 会话不新增 CardData.CanFollow、可写状态接口或有效牌标记，规则仍由 CardChainRules 拥有。

不把整个 CardData/HackDifficultyConfig 改成不可变类型，以保留 A1/A3 调用方式；复制成本限于每轮 3–5 张牌及显式查询，可接受，Console 也不按帧高频查询数组。

### D4. 一次选牌的转换顺序

对合法选项，先在临时值中计算：

1. chain +1，按既有规则更新颜色、数字和方向。
2. 若尚未 latch，Reverse 使 MaxPot +1、Wild +4。
3. 若本次 chain >= 更新后的 MaxPot，首次 latch 并冻结 MaxPot；H 此后取 MaxPot/BasePot。
4. 若操作前已经满档且本次 chain > 冻结 MaxPot，overflow +1。恰好满档那张不溢出。
5. 生成下一轮。数据准备成功后一次提交当前牌、下一轮选项及全部计数。

公开通知依次为 OnChainSuccess → 可选 OnDirectionChanged → 可选 OnMaxReached → 可选 OnOverflow → OnNewRound。所有回调查询都看到已提交的最终状态和下一轮选项，不看中间值。满档后特殊牌仍更新接龙状态和方向，不扩张 MaxPot；每张最多一次溢出。

对非法选项不增加链数、MaxPot 或溢出，直接按 D6 结束；不生成下一轮。随机源或发牌失败在提交前向调用者报告，会话不提交半套状态；不承诺回滚外部 Random 已消耗的序列。

不边计算边发事件，以免订阅者读取到新 chain 配旧 MaxPot 的组合。

### D5. 事件重入与订阅者异常

每个公开写操作同步完成一个事件批次。分发期间允许查询与订阅/退订，禁止 Start/Tick/SelectOption/Surrender 重入，调用抛 InvalidOperationException 且无状态变化；宿主需在当前调用返回后提交下一步输入。Console 使用外层驱动循环，不在 OnNewRound 回调中选牌或弃牌。

每次开始分发一种事件时快照其订阅列表；分发期间修改只影响之后的事件分发。通知按注册顺序执行。逐个捕获订阅者异常，继续发送本次已提交转换应有的其余通知；批次全部发送后向原调用者抛 AggregateException。不能空 catch、回滚已提交业务、重试已发送事件或把监听异常变成 WrongCard。

此处采用继续通知再报告，确保 OnChainFailed 监听器抛错也不会阻断 OnSessionEnd 的其他消费者；不引入消息队列、静态事件总线或跨线程支持。

### D6. 终止、结果与满档免罚边界

先置 Ended、IsActive=false 并构造结果，再发送终止事件：WrongCard 为 OnChainFailed → OnSessionEnd；TimeUp 为 OnTimeUp → OnSessionEnd；Surrender 仅 OnSessionEnd。结束后的时间、当前牌和最后选项保留用于诊断，超时剩余时间为 0。后续写操作不重复结果。

结果保留全部合法 ChainCount、BasePot、最终 MaxPot、OverflowCount、IsMaxReached 与 Reason；H=`(IsMaxReached ? MaxPot : ChainCount) / BasePot`，不 clamp 到 1。满档、H=1 和无减免是不同概念；未 latch 时也可能 H>1。

Core 不实现惩罚或真正回血。结果的满档标记让 Unity 能免除已满档骇入的失败惩罚；已产生的溢出量不会被任何结束原因清空。Core 不受 F 防误触约束，也不启动 Unity 的死局反应计时器；死局仅通过 OnNewRound 的 bool 输出。

本次实现 8 个正式事件；TargetId/OnComboTriggered 继续为文档预留，不增加无消费者的占位成员，也不实现 Combo 检测。同步 INTERFACE 时明确区分正式与后续接口。

### D7. 发牌器必要修复

保留 48 张逻辑 deck 和每色 Reverse 的两份权重。按牌值键 (Type, Color, Number) 无放回：每次按剩余逻辑牌权重选一个值，选中后移除该值的全部副本，保留其他候选权重；不简单全池去重后均匀抽样。不同池互斥，Wild 只注入一次，最终仍统一洗牌。

守卫按尚可提供的不同值数量保证配额，不足时转为合法位；合法值也不足时沿用短数组兜底，不能用重复牌或 null 填足。典型 3–5 选项时，开局/Wild 后有 44 种牌值可选，反转后有 11 种合法值和 33 种非法值；48/12/36 是逻辑牌张数，不能混作不同值数。概率二次 roll、Wild 独立通道、有解/死局规则保持。

去除向外泄漏的共享可变 CardData：内部 deck 可使用不可变描述或逐次构造，现有内部 Deck/BuildDeck 测试入口如保留则返回隔离数据；所有 Generate 结果独立。沿用既有极端不足可返回短数组的契约。

补足强制抽到两份同色 Reverse 的确定性用例、开局/Wild/反转/一般/边界状态组合、跨结果污染用例，并保留概率统计。允许 seed 对应的具体牌序因修复变化，但相同新实现中的重放必须一致；不把旧固定种子牌序当作跨版本契约。

### D8. Console 的可复现演示

保持现有第三个项目，仅消费公开会话 API，提供 `--scenario all|timeup|wrong-card|surrender|deadlock|overflow`，默认 all。每个模式使用固定配置、seed、Tick 和选项索引脚本，有明确最大操作步数；不阻塞等待用户输入，不读取真实时钟，也不睡眠。

timeup/wrong-card/surrender 分别确认三种 Reason；deadlock 确认收到 isDeadlock=true 后由宿主调用 Surrender；overflow 展示 BasePot=10、冻结 MaxPot=12、ChainCount=15、H=1.2、OverflowCount=3。选择脚本在测试侧制作/核对后固化，Console 只回放输入，不引用内部判定、不复制规则、不修改会话或返回值。脚本失配、无预期事件、超过步数或异常均明确失败并非零退出，不输出伪造的成功行。

日志包含场景名、seed/配置、事件顺序、轮次牌值与最终结果；记录的是当次实际对象值。订阅在演示结束时释放，不将事件写入静态可变状态。Console 不实现死局窗口/SyncRate/F 防误触，用直接 API 验证 Core。

不公开 IsValidNext 或把 Console 纳入 InternalsVisibleTo 来支撑 FakePlayer，避免演示需求扩大运行 API。

### D9. Unity 兼容性预检与单一源码方案

正式 net8.0 三项目配置不变。开发源继续唯一位于 CardChainCore/src/Unomata.Core；推荐后续同源构建 Unity 可消费的 DLL，Unity 只导入生成产物，不手动复制 C#，tests/console 不迁入。

本次预检读取当前安装 Unity 2022.3.62f3 的实际编译器版本、语言参数和 API 引用配置，在忽略的临时目录对最终 Core 源集合做编译探测；工具不写 Assets/Packages/ProjectSettings、不升级环境。另用独立的临时 SDK 项目链接同一源集合，探测后续 DLL 目标候选 netstandard2.1 的 API 边界；该候选须有实际编译结果，不凭框架名判兼容。即使 DLL 可生成，也不等于已获 Unity 导入或运行验证。

Docs/CORE_COMPATIBILITY.md 记录命令、版本、源码基线、成功/失败诊断、已有语言/API 阻碍及后续同源 DLL 方案。已知失败可作为本次预检的真实结论；报告必须解释诊断、给出具体迁移工作和后续 Unity 导入/调用测试门槛。工具缺失未执行不算预检完成。当前 source 使用较新语法/API，因此不能在报告中保证直接迁入可用；本次不顺带 retarget、搬目录或批量改 A1–A3 语法。

这种前移探测能控制后续返工，同时不把纯 Core 会话交付扩成 Unity 集成。直接复制源码和升级 Unity 均不采用。

### D10. 验证与交付边界

- 实施开始运行现有 build/test 并记录当次基线，不复用历史 139 作为证据。
- 新会话测试覆盖参数矩阵、配置/牌/数组/事件快照污染、多会话隔离、时间边界、特殊牌临界顺序、三种结束、重复调用、事件顺序、重入、监听异常和整数溢出。
- 三种结束原因分别覆盖未满档、H>=1 但未 latch、刚满档和已有溢出；用独立预期值验证结果。
- A3 修复用确定性反例与状态矩阵验证，保留既有测试和概率覆盖。不得为通过测试降低去重、数量或统计要求。
- Console 六个入口（默认、五个单模式）及非法参数均实际运行，核对输出/退出码和有限完成。无 Unity 场景、音效或手感验收。
- 最终 Core build/test、Console 与预检报告完成后同步共享文档、delta/主规格，严格校验；规划文件齐全不代表验收。

## Risks / Trade-offs

- [Risk] 大量快照产生分配 → 限定为 3–5 张和事件/查询边界，先保证隔离；不引入未经测量的缓存优化。
- [Risk] 回调里直接选牌的宿主与重入限制冲突 → API 注释与 Console 展示外层驱动，明确异常而非静默漏输入。
- [Risk] 监听器异常导致宿主重试 → 状态已提交，异常包含失败原因；重试不回放旧结束/收益，文档明确不能将异常解释为业务未执行。
- [Risk] A3 修复改变旧 seed 牌序 → 重放承诺限同版本同运行时；复核测试和 Console 固定脚本，不降低规则。
- [Risk] 兼容性预检发现不兼容 → 报告作为明确后续迁移输入；不对 Unity 可用性作未经导入/运行的结论。

## Migration Plan

本 change 为独立 Core 增量，不触及已验收 Unity 资产。先固定契约与回归基线，再修复生成器边界、实现完整会话、补演示和预检；主规格仅在实际验收后同步。若需回退，按本 change 的代码/文档变更范围处理，保留用户此前的玩法决策与历史归档，不覆盖无关修改。

## Open Questions

无阻塞范围或玩法的问题。未满档惩罚策略、HP/SyncRate/回复数值、H 时长及 F 窗口具体时长属于后续 Unity change；本次不赋值。预检的实际诊断和所需兼容改动属于明确的调查交付物，不是尚未确定的本次运行时迁移任务。
