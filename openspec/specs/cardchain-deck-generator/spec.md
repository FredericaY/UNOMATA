# cardchain-deck-generator Specification

## Purpose

定义难度配置和每轮选项生成的契约，覆盖有解概率、独立王牌出现、合法位补足、死局识别、选项去重与顺序随机化，使生成结果能够独立进行规则验证。

## Requirements

### Requirement: HackDifficultyConfig 难度参数数据类

系统 SHALL 提供 `HackDifficultyConfig` 公开数据类，承载单次骇入的难度参数。

字段定义：

| 字段 | 类型 | 含义 |
|------|------|------|
| `OptionCount` | `int` | 每轮选项数量（典型 3 或 5） |
| `TargetChainCount` | `int` | 目标接龙次数（basePot，影响伤害减免计算） |
| `TotalTime` | `float` | 总倒计时秒数 |
| `SolvableRate` | `float` | 本轮选项中至少存在 1 张合法牌的概率（下界语义，0~1） |
| `WildAppearRate` | `float` | 本轮塞 1 张王牌的独立概率（0~1） |

#### Scenario: 创建 config 并读取字段

- **WHEN** 调用 `new HackDifficultyConfig { OptionCount = 5, TargetChainCount = 8, TotalTime = 12f, SolvableRate = 0.7f, WildAppearRate = 0.05f }`
- **THEN** 所有字段读取值与构造时一致

#### Scenario: 公开度

- **WHEN** Unity 端代码引用 `HackDifficultyConfig`
- **THEN** 类型可见（`public`），可在程序集外构造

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

### Requirement: 选项数组随机洗牌

系统 SHALL 在返回前对 `options` 数组使用同一注入 `Random` 进行 Fisher-Yates 洗牌，使合法/非法/王牌的位置不可预测。

#### Scenario: 固定 seed 可重放

- **WHEN** 两次调用 Generate，传入相同 state、config、`new Random(42)`
- **THEN** 返回的 `options` 数组逐元素相等，`isDeadlock` 相同

#### Scenario: 不同 seed 位置变化

- **WHEN** 同一 state + config，分别用 `new Random(1)` 与 `new Random(2)` 多次调用
- **THEN** 在保留合法/非法/Wild 数量分布的前提下，元素位置存在差异（覆盖大样本时位置分布近似均匀）

### Requirement: 大样本概率收敛

系统 SHALL 在固定 seed + N=10000 次采样下，使实际有解率（`!isDeadlock` 占比）收敛于配置的 `SolvableRate`，绝对误差 ≤ 3%。

适用范围：仅一般中盘 state（非法池充裕，守卫不触发）。

#### Scenario: SolvableRate=0.5 收敛

- **WHEN** state=`(Red, 5, Asc)` SolvableRate=0.5 WildAppearRate=0，跑 10000 次（seed=12345）
- **THEN** `isDeadlock=false` 占比 ∈ [0.47, 0.53]

#### Scenario: SolvableRate=0.7 收敛

- **WHEN** 同上 state，SolvableRate=0.7
- **THEN** `isDeadlock=false` 占比 ∈ [0.67, 0.73]

#### Scenario: WildAppearRate=0.05 收敛

- **WHEN** state=任意，WildAppearRate=0.05，SolvableRate=0，跑 10000 次
- **THEN** 含 Wild 的 options 占比 ∈ [0.02, 0.08]

### Requirement: deck 构成与 Wild 隔离

系统 SHALL 使用固定的 48 张逻辑 deck：4 颜色 × 10 数字 = 40 张 Number，每色 2 张 Reverse = 8 张 Reverse，Wild 不进 deck。

#### Scenario: deck 总规模

- **WHEN** state=`(null, null, Asc)`（任意牌合法）
- **THEN** legalPool 规模 == 48（所有 deck 牌都合法），illegalPool 规模 == 0

#### Scenario: 每个 (Color, Number) 组合唯一

- **WHEN** 检查 deck 内的 Number 牌
- **THEN** 任意 `(Color, Number)` 组合恰好出现 1 张（共 40 个唯一组合）

#### Scenario: 每色 2 张 Reverse

- **WHEN** 检查 deck 内的 Reverse 牌
- **THEN** 每个颜色恰好 2 张 Reverse（共 8 张）

### Requirement: 反转牌不强塞

系统 SHALL 不专门为反转牌保留选项位，反转牌仅作为合法/非法池的自然抽样结果出现。

#### Scenario: 反转牌出现概率受 SolvableRate 影响

- **WHEN** SolvableRate=0 一般中盘 state（反转牌大多在非法池，部分同色反转在合法池）
- **THEN** 选项中 Reverse 占比与 deck 中 Reverse 比例（8/48）+ pool 分布相符，不被强塞

### Requirement: 极端兜底——合法池不足

系统 SHALL 在合法位超过可提供的不同合法牌值时返回实际可生成的短数组，不抛抽样越界异常，不用重复或 null 补位。此为底层发牌器对非典型配置的兜底，不扩大正式 HackSession 的 3–5 选项范围。

#### Scenario: 反转后状态合法池规模
- **WHEN** state=(Red,null,Descending)，遍历逻辑 deck
- **THEN** 合法池 SHALL 为 12 张（10 张 Red Number、2 张 Red Reverse），对应 11 个不同牌值；其他颜色全非法

#### Scenario: 合法池规模不足触发兜底
- **WHEN** 使用反转后状态及非典型配置（包括 OptionCount=20 和实际超过不同值容量的配置）
- **THEN** Generate SHALL 正常返回长度不超过 OptionCount 的唯一牌值数组；仅实际容量不足时变短，不无限重抽

### Requirement: 纯函数无副作用

系统 SHALL 使 `OptionGenerator.Generate` 不修改入参 state，不持有任何静态可变状态。

#### Scenario: state 不被修改

- **WHEN** 传入 state 调用 Generate
- **THEN** 调用前后 state 各字段值完全相同

### Requirement: 单元测试覆盖

系统 SHALL 提供 xUnit 测试覆盖以下核心场景：选项数量恒等、不重复、Empty 不出现、Wild 不进 deck、SolvableRate 边界（0/1）、WildAppearRate 边界（0/1）、`(null,null,*)` 守卫、`(C,null,*)` 守卫、一般中盘、固定 seed 重放、大样本概率收敛、纯函数无副作用、极端合法池兜底。

#### Scenario: 测试套件全部通过

- **WHEN** 执行 `dotnet test CardChainCore.sln`
- **THEN** Change 1（17）+ Change 2（92）+ 本 change（30）测试全部通过，0 失败 0 跳过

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
