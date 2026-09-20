# cardchain-session Specification

## Purpose

定义独立骇入接龙会话从创建、启动、选牌和时间推进到奖励结算的完整契约，明确满档与溢出的收益、终止一致性及对外数据隔离，使控制台和后续 Unity 消费者能够在不复制接龙规则的前提下可靠驱动与验证同一份 Core 实现。

## Requirements

### Requirement: 会话构造与配置快照

系统 SHALL 提供公开的 HackSession，支持配置构造和配置加 Random 构造。构造时 SHALL 校验并复制配置：OptionCount 为 3–5 的整数，TargetChainCount 为正整数，TotalTime 为有限正数，SolvableRate/WildAppearRate 为 [0,1] 内有限数。null 配置或显式 null Random SHALL 抛 ArgumentNullException，其余非法值 SHALL 抛 ArgumentOutOfRangeException；失败 SHALL 不取随机数、不触发事件。

#### Scenario: 配置在构造后被外部修改
- **WHEN** 用合法配置创建会话后，调用者改写原配置的选项数、时间或目标链数，再启动
- **THEN** 会话 SHALL 使用构造时的值，外部修改不影响该局

#### Scenario: 非法配置
- **WHEN** 传入选项数 2/6、非正目标链数、非正或非有限时间、越界或非有限概率，或 null 入参
- **THEN** 构造 SHALL 抛约定异常，不能产生可启动的半初始化会话

### Requirement: 单次会话生命周期

会话 SHALL 单线程同步驱动并只使用一次。构造后 IsActive=false、ChainCount/OverflowCount=0、MaxPot=BasePot、方向 Ascending、TimeRemaining=TotalTime、CurrentCard 为空牌值、选项为空。首次 Start SHALL 生成首轮、提交 Active 并发送一次 OnNewRound。再次 Start SHALL 无操作；Created/Ended 状态的 Tick、SelectOption、Surrender SHALL 无操作，不取随机数、不发事件。

#### Scenario: 开局
- **WHEN** 首次 Start
- **THEN** OnNewRound 回调 SHALL 读取到 IsActive=true、空当前牌、配置数量的合法首轮选项，isDeadlock=false

#### Scenario: 重复启动与结束后调用
- **WHEN** 重复 Start，或会话结束后再调用 Start/Tick/SelectOption/Surrender
- **THEN** 会话 SHALL 不重开、不重发事件、不产生新收益或随机抽样

#### Scenario: 未启动调用
- **WHEN** Created 状态收到 Tick、SelectOption 或 Surrender
- **THEN** 会话 SHALL 保持初值且无事件，不将这些调用视为游戏失败

### Requirement: 注入随机源与重放

会话 SHALL 将随机决策交给所属 Random，默认构造 SHALL 使用独立实例。同运行时与实现版本下，相同配置、seed 和公开操作序列 SHALL 产生相同牌值、事件顺序与结果。消费者在会话期间 MUST 独占所注入随机源；系统不承诺跨运行时或跨算法版本的相同牌序。

#### Scenario: 完整序列重放
- **WHEN** 两个独立会话分别使用同 seed 的 Random 并收到同一输入脚本
- **THEN** 每轮选项顺序、死局标志、方向、事件及结算结果 SHALL 一致

### Requirement: 公开数据与事件快照隔离

会话 SHALL 拥有权威配置和牌面。CurrentCard/CurrentOptions 的可变返回值 SHALL 与内部状态、其他读取和其他会话隔离；OnNewRound 的可变载荷 SHALL 对各订阅者隔离。空牌状态 SHALL 不依赖外部可改模板的当前内容。结果 SHALL 为只读快照，外部不能修改结算收益。

#### Scenario: 修改查询结果
- **WHEN** 调用者修改牌值、替换/重排/清空返回选项，或改写已取得的当前牌
- **THEN** 会话合法性、方向、收益及下一次查询 SHALL 不受影响

#### Scenario: 前一个监听器污染载荷
- **WHEN** 首个 OnNewRound 监听器改写数组及牌对象
- **THEN** 后续监听器与会话 SHALL 仍观察到原始提交数据

#### Scenario: 空牌模板与跨局隔离
- **WHEN** 外部改写 CardData.Empty，或改写另一会话的选项快照
- **THEN** 本会话开局 SHALL 仍为 Empty/null/null，运行规则和牌面不受污染；CardData.Empty 自身的既有单例身份契约保持

### Requirement: 外部时间推进

只有 Active 状态的合法 Tick SHALL 推进会话时间。Active 状态下 Tick(0) SHALL 无操作，负值、NaN、正负 Infinity SHALL 抛 ArgumentOutOfRangeException 且不改变状态；非活动状态按生命周期要求无操作。到期 SHALL 将剩余时间置 0 并结束为 TimeUp，不产生负时间。时间与选牌优先级 SHALL 由外部调用顺序决定。

#### Scenario: 恰好到期与过量时间
- **WHEN** Tick 等于或大于 TimeRemaining
- **THEN** SHALL 先提交结束状态，再依次发送 OnTimeUp、OnSessionEnd，后续 Tick 不重复发送

#### Scenario: 非法与零时间
- **WHEN** Active 状态收到零、负数或非有限 dt
- **THEN** 零值 SHALL 无操作；非法值 SHALL 抛异常，链数、时间、选项、随机数和事件均不变化

#### Scenario: 同一宿主帧先到期再选牌
- **WHEN** 宿主先调用导致到期的 Tick，再调用 SelectOption
- **THEN** 选牌 SHALL 无效，不在已经结束的会话中增加链数

### Requirement: 当前轮选牌与错误输入

Active 状态下 SelectOption SHALL 只消费当前权威选项。合法牌 SHALL 更新当前牌和接龙状态、链数加一并生成下一轮；不得在宿主层重复实现规则。越界索引 SHALL 抛 ArgumentOutOfRangeException 且无任何会话/随机副作用；索引有效但牌非法 SHALL 结束为 WrongCard，不增加链数或溢出，也不生成新轮。

#### Scenario: 正常接牌
- **WHEN** 选择当前轮的合法牌
- **THEN** 当前牌、颜色/数字/方向与下一轮 SHALL 符合已有接龙规则，链数恰加一

#### Scenario: 越界不是选错
- **WHEN** 选择负索引或大于等于选项长度的索引
- **THEN** SHALL 抛参数异常且会话仍 Active，不发送 OnChainFailed 或结束事件

#### Scenario: 选中非法牌
- **WHEN** 有效索引指向非法牌
- **THEN** SHALL 结束为 WrongCard，保留此前收益，依次发送 OnChainFailed 和 OnSessionEnd，无下一轮

### Requirement: 动态奖励池与满档锁定

MaxPot SHALL 初始等于 BasePot；未满档时合法 Reverse 使其加 1，Wild 加 4。单次接牌 SHALL 先增加链数并应用牌效，再以更新后的 MaxPot 判满档。首次达到门槛 SHALL 锁定满档并冻结 MaxPot，OnMaxReached SHALL 仅一次。H>=1 SHALL NOT 代替满档标记。

#### Scenario: 临界反转推迟满档
- **WHEN** BasePot=10、chain=9、MaxPot=10 且未满档时合法接出 Reverse
- **THEN** SHALL 得到 chain=10、MaxPot=11、方向翻转、未满档，不发 OnMaxReached/OnOverflow

#### Scenario: 临界王牌推迟满档
- **WHEN** 同一临界状态合法接出 Wild
- **THEN** SHALL 得到 chain=10、MaxPot=14、颜色/数字基准清空、未满档

#### Scenario: 恰好达到动态门槛
- **WHEN** chain=11、MaxPot=12、未满档时接出合法 Number
- **THEN** SHALL 得到 chain=12、MaxPot=12 并 latch，OnMaxReached(12) 恰一次，OverflowCount=0

### Requirement: 满档后溢出只增加充能对应计数

满档后每张合法牌 SHALL 使 ChainCount 和 OverflowCount 各加一，OnOverflow 携带累计溢出量；冻结的 MaxPot 与 H SHALL 不再增长。Reverse/Wild 的颜色、数字和方向规则 SHALL 继续生效。Core SHALL 只提供充能对应计数/事实，不维护玩家库存或回血。

#### Scenario: 满档后接特殊牌
- **WHEN** 已满档且 MaxPot=12 后合法接出 Reverse 或 Wild
- **THEN** SHALL 更新相应接龙状态、OverflowCount 加一并通知；MaxPot 仍为 12，H 不变，不再次 OnMaxReached

#### Scenario: 满档后选错或退出
- **WHEN** 已有 3 次溢出时选错、超时或主动弃牌
- **THEN** 结果 SHALL 保留 OverflowCount=3，错误牌或结束本身不再增加充能

### Requirement: 三种结束与只读结果

TimeUp、WrongCard、Surrender SHALL 各产生且仅产生一次只读 HackResult，包含 ChainCount、BasePot、MaxPot、OverflowCount、IsMaxReached、Reason 与 DamageReductionFactor。H SHALL 为 `(IsMaxReached ? MaxPot : ChainCount) / BasePot`，不 clamp 到 1。所有终止事件回调 SHALL 观察到 IsActive=false 和最终数据，终止不得清空已获收益。

#### Scenario: 标准满档溢出结果
- **WHEN** BasePot=10、冻结 MaxPot=12、ChainCount=15 的会话分别由三种原因结束
- **THEN** 每个结果 SHALL 为 H=1.2、OverflowCount=3、IsMaxReached=true，Reason 区分正确，每局只发送一次结束

#### Scenario: H 超过 1 但未满档
- **WHEN** BasePot=10、MaxPot=12、ChainCount=11 且未 latch 时结束
- **THEN** SHALL 返回 H=1.1、IsMaxReached=false、OverflowCount=0，消费者不得从 H 误判满档免罚

#### Scenario: 刚满档与零接牌
- **WHEN** 刚好满档后结束，或零接牌时超时/弃牌
- **THEN** 前者 SHALL 返回满档=true、溢出=0；后者 SHALL 返回 H=0、满档=false、溢出=0

### Requirement: 正式事件顺序与状态一致性

系统 SHALL 提供 OnNewRound、OnChainSuccess、OnChainFailed、OnTimeUp、OnMaxReached、OnOverflow、OnDirectionChanged、OnSessionEnd。合法转换 SHALL 完整提交后依次发送 OnChainSuccess、可选方向变化、可选首次满档、可选溢出、OnNewRound；所有回调查询 SHALL 看到相同提交状态及新轮选项。终止顺序 SHALL 为对应原因事件后 OnSessionEnd，Surrender 只有 OnSessionEnd。

#### Scenario: 成功回调查询下一轮
- **WHEN** OnChainSuccess 中查询当前牌、选项、MaxPot 与满档标记
- **THEN** SHALL 已是该次操作完整提交的数据，与随后 OnNewRound 一致

#### Scenario: 三类终止通知
- **WHEN** 分别发生错误、超时、弃牌
- **THEN** SHALL 分别观察 Failed→End、TimeUp→End、End，不发额外 NewRound

### Requirement: 同步事件的重入与异常报告

事件分发期间写调用 SHALL 抛 InvalidOperationException 且不改变状态，查询 SHALL 可用。每一种事件开始发送时 SHALL 固定当前订阅列表并按注册顺序通知。监听器异常 SHALL 不阻断本批次其他已应发送通知，分发结束后 SHALL 以 AggregateException 报告给原调用者；状态仍为已提交结果，不回滚或重发收益。

#### Scenario: 回调尝试写入
- **WHEN** 监听器尝试 Start/Tick/SelectOption/Surrender
- **THEN** SHALL 收到重入异常；若监听器未处理，则随批次异常报告，原会话转换不被再次推进

#### Scenario: 失败监听器抛异常
- **WHEN** 首个 OnChainFailed 监听器抛异常，仍有其他失败/结束监听器
- **THEN** 其余通知 SHALL 各执行一次，所有结束监听器读取已结束状态，最后报告 AggregateException

#### Scenario: 分发中订阅变化
- **WHEN** 某事件监听器新增或移除同一事件的监听器
- **THEN** 当前该事件发送 SHALL 使用开始时的列表，下次发送使用更新后的列表

### Requirement: 计数失败不得留下半状态

计数与 MaxPot 超出所用整数范围时系统 SHALL 抛 OverflowException，不能绕回、产生负收益或提交部分牌效。计算/生成下一轮在提交前失败时 SHALL 不发布成功转换事件；不承诺撤销外部随机源已发生的消耗。

#### Scenario: MaxPot 扩展溢出
- **WHEN** 未满档 MaxPot 接近 int 上界，合法特殊牌使扩展越界
- **THEN** SHALL 抛 OverflowException，牌、链数、方向、MaxPot、溢出和状态保持原值，无成功/满档/结束事件

### Requirement: Core 与 Unity 业务职责分离

Core SHALL 不持有目标敌人、HP、SyncRate、回复库存、输入键或真实时钟。满档免罚 SHALL 由真实满档结果支持，Core 不直接扣血/回血；F 防误触与死局反应计时 SHALL 不阻止宿主显式调用 Surrender。正式 API 不增加未使用的 Combo 或多目标实现。

#### Scenario: 死局由宿主结束
- **WHEN** 生成无合法选项的轮次
- **THEN** SHALL 通知 isDeadlock=true 并保持 Active，直到宿主 Surrender、选错或总时间到期；不启动隐含 2 秒计时

#### Scenario: 独立控制台驱动
- **WHEN** 仅引用 Core 的消费者驱动完整会话
- **THEN** SHALL 无需 Unity/QFramework、场景对象、输入设备或玩家血量模型
