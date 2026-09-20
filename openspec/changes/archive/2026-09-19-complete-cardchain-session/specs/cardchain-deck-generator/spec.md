## MODIFIED Requirements

### Requirement: OptionGenerator 单轮选项生成

系统 SHALL 提供 OptionGenerator.Generate(SessionState state, HackDifficultyConfig config, Random random) 静态方法，返回 (CardData[] options, bool isDeadlock) 元组。生成结果 SHALL 保留以下可观察契约：

- 使用 48 张逻辑 deck（40 Number + 8 Reverse），Wild 不进入 deck；合法性由现有会话状态规则决定。
- SolvableRate 与 WildAppearRate SHALL 独立判定；有解 roll 提供一个普通合法位，Wild 若出现占一个选项位，其余初始为非法位。
- 抽样 SHALL 按 (Type, Color, Number) 区分牌值。同池尚未选中的不同牌值保留其剩余逻辑张数作为权重；一个牌值一旦进入选项，该值本轮不可再次出现。两张同色 Reverse 保留抽中前的双份权重，但不允许同时显示。
- 可提供的不同非法牌值不足时，缺口 SHALL 转为合法位；不同合法值仍不足时 SHALL 返回实际可生成的短数组，不补重复牌或 null。逻辑牌张数与不同牌值容量 MUST 区分。
- 最终选项 SHALL 使用同一个 Random 洗牌，isDeadlock SHALL 根据最终内容判断，不依赖位置。正常 OptionCount=3–5 SHALL 保证长度、不重复和合法/非法构成。

#### Scenario: 选项数量恒等
- **WHEN** 任意合法 state 与 config（OptionCount 为 3、4、5）调用 Generate
- **THEN** options 长度 SHALL 等于 OptionCount；不同值极端不足的非典型配置另按短数组兜底

#### Scenario: 选项内不重复
- **WHEN** 调用 Generate
- **THEN** 任意两个选项的牌值 SHALL 不同，同色同号 Number、同色 Reverse、Wild 均不重复

#### Scenario: Empty 永不出现
- **WHEN** 调用 Generate
- **THEN** options SHALL 无 Empty

#### Scenario: Wild 不进入 deck
- **WHEN** WildAppearRate=0 的多次调用
- **THEN** options SHALL 永不出现 Wild

#### Scenario: SolvableRate=1 + WildAppearRate=0 一般 state
- **WHEN** state=(Red,5,Ascending)，SolvableRate=1、WildAppearRate=0
- **THEN** SHALL 至少包含一张合法牌，无 Wild，isDeadlock=false

#### Scenario: SolvableRate=0 + WildAppearRate=0 一般 state
- **WHEN** state=(Red,5,Ascending)，SolvableRate=0、WildAppearRate=0
- **THEN** options SHALL 全非法且 isDeadlock=true

#### Scenario: WildAppearRate=1 永远塞王牌
- **WHEN** 任意正常配置且 WildAppearRate=1
- **THEN** SHALL 恰有一张 Wild，isDeadlock=false

#### Scenario: 开局与死局分支中的反转去重
- **WHEN** 分别在开局/Wild 后、反转后及一般状态抽样，随机序列会先后指向同色 Reverse 的两个逻辑副本
- **THEN** 该色 Reverse SHALL 最多出现一次，正常配置的空缺继续由同类可用不同值补足；不通过删除最终重复项造成选项数不足

### Requirement: 合法位扩展守卫触发

系统 SHALL 在可提供的不同非法牌值不足时，将缺口选项位转为合法位；容量按牌值计数，逻辑张数仍保留用于权重和牌池构成。开局/Wild 后的空非法池 SHALL 保证实际有解，不因 SolvableRate=0 产生死局。

#### Scenario: (null, null, *) 状态恒不死局
- **WHEN** state=(null,null,Ascending)，任意 SolvableRate，WildAppearRate=0
- **THEN** SHALL 从 48 张/44 种合法值补足正常选项，非法池为空，isDeadlock=false

#### Scenario: (C, null, *) 反转后状态守卫边界
- **WHEN** state=(Red,null,Descending)，OptionCount=5，SolvableRate=0，WildAppearRate=0
- **THEN** 非法池 SHALL 有 36 张/33 种值，容量充裕，五个选项全非法且唯一，守卫不触发

#### Scenario: 反转后 OptionCount=5 SolvableRate=1
- **WHEN** 同一反转后状态，OptionCount=5，SolvableRate=1，WildAppearRate=0
- **THEN** SHALL 产生一个普通合法位和四个非法位，值唯一且 isDeadlock=false

#### Scenario: 一般中盘标准算法
- **WHEN** state=(Red,5,Ascending)，OptionCount=3，SolvableRate=0.7，WildAppearRate=0.05
- **THEN** 非法池 SHALL 保持原逻辑构成，容量充裕，标准合法/非法/Wild 组合和死局判断成立

### Requirement: 极端兜底——合法池不足

系统 SHALL 在合法位超过可提供的不同合法牌值时返回实际可生成的短数组，不抛抽样越界异常，不用重复或 null 补位。此为底层发牌器对非典型配置的兜底，不扩大正式 HackSession 的 3–5 选项范围。

#### Scenario: 反转后状态合法池规模
- **WHEN** state=(Red,null,Descending)，遍历逻辑 deck
- **THEN** 合法池 SHALL 为 12 张（10 张 Red Number、2 张 Red Reverse），对应 11 个不同牌值；其他颜色全非法

#### Scenario: 合法池规模不足触发兜底
- **WHEN** 使用反转后状态及非典型配置（包括 OptionCount=20 和实际超过不同值容量的配置）
- **THEN** Generate SHALL 正常返回长度不超过 OptionCount 的唯一牌值数组；仅实际容量不足时变短，不无限重抽

## ADDED Requirements

### Requirement: 按不同牌值容量守卫并保留权重

选项去重 SHALL 不将逻辑 deck 从 48 张改成均匀的 44 值池。容量守卫 SHALL 以不同牌值可提供数量决定是否足额，既有 48/12/36 逻辑张数及规则合法性保持。

#### Scenario: 一般状态保持 Reverse 权重
- **WHEN** 从包含一张某 Number 与两张某色 Reverse 的候选逻辑池进行第一次选择
- **THEN** 两个牌值的抽中概率 SHALL 保持逻辑权重 1:2；选择 Reverse 后同值的第二副本本轮不可选

#### Scenario: 状态容量区分
- **WHEN** 检查开局或 Wild 后，以及 (Red,null,Descending) 状态
- **THEN** 前者 SHALL 有 48 张/44 种合法值；后者有 12 张/11 种合法值和 36 张/33 种非法值，正常 3–5 个选项不因混淆张数和值数产生重复

#### Scenario: 极端不足
- **WHEN** 非典型配置要求超过可提供的不同牌值数量
- **THEN** SHALL 返回无重复、无 null 的短数组，不无限重抽，不取消既有不足兜底

### Requirement: 发牌结果不泄漏共享可变牌池

生成结果和用于查询/测试的牌池数据 SHALL 与后续生成的权威牌池隔离。外部修改某次返回数组或 CardData SHALL 不影响其他结果、后续死局判断、逻辑池构成或其他会话。

#### Scenario: 污染一次结果再生成
- **WHEN** 改写或替换一次返回牌的类型、颜色、数字，再以相同状态/配置和新建同 seed Random 生成
- **THEN** 新结果 SHALL 与污染前的同 seed 基线按值一致，池中仍有原有 40 Number/8 Reverse，无非法牌值

#### Scenario: 两个结果之间隔离
- **WHEN** 两次生成返回相同牌值，随后修改其中一个结果的 CardData
- **THEN** 另一个结果 SHALL 保持原值

### Requirement: 去重修复的完整回归

系统 SHALL 保留并重跑原数量、规则、死局、洗牌、同版本重放、概率统计与极端兜底测试，并覆盖各类状态中的重复 Reverse 与可变结果污染。修复 SHALL 不以减少选项、移除逻辑 Reverse 权重或弱化统计门槛达成。

#### Scenario: 状态矩阵
- **WHEN** 检查开局、Wild 后、反转后、一般中盘、0/9 方向边界，组合正常选项数和两概率的 0/1 边界
- **THEN** SHALL 同时满足数量、牌值唯一、Wild/Empty、死局和原有合法性要求

#### Scenario: 统计与重放保持
- **WHEN** 执行既有固定 seed 大样本概率检查及同版本重复生成
- **THEN** SHALL 通过既有统计容差和逐值重放；不要求恢复修复前某个 seed 的旧牌序
