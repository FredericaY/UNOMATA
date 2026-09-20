# INTERFACE.md — 底层接口约定

> 本文档定义 `Core` 层（纯C#）与 `Unity` 端之间的所有交互接口。
> 两端开发必须严格遵守此约定，禁止绕过此文档直接跨层调用。
> 接口变更需双方确认后更新本文档，再同步实现。

## 实现状态（2026-09-19）

| 状态 | 内容 |
|---|---|
| 已实现 | CardData、枚举、HackDifficultyConfig、HackSession、只读 HackResult、8 个正式事件、计时、奖励池、满档与三种结束路径 |
| 已实现的内部逻辑 | SessionState、CardChainRules、OptionGenerator；均为 internal，生成器保留逻辑权重并按牌值去重，返回数据隔离 |
| 已验证 | 独立 .NET 8 build/test 与五种真实 Console 会话；Unity 编译预检已执行并定位不兼容，见 [预检报告](CORE_COMPATIBILITY.md) |
| 尚未接入 | Unity Core、HackSystem、Linking、骇入 UI、F 输入/防误触、实际 HP/SyncRate/回复库存与 H 时长 |
| 后续扩展 | TargetId / OnComboTriggered 仍只是设计预留，不是当前 HackSession 的成员 |

运行源码唯一位于 `CardChainCore/src/Unomata.Core/`，没有 CardData.CanFollow。Core 结果已实现：未满档 H=ChainCount/BasePot，满档后 H=冻结 MaxPot/BasePot；溢出不增加 H，三种结束均保留收益。Unity 后续用 IsMaxReached 执行满档免罚，不能以 H>=1 判断是否满档。

[complete-cardchain-session](../openspec/changes/archive/2026-09-19-complete-cardchain-session/proposal.md) 实现下述 Core 契约。本文第三、四节的 Unity 消费流程仍属规划，不能当作 Unity 已接通的证据；历史“接口冻结”不替代实际 API 与验证。

---

## 一、架构边界

```
┌─────────────────────────────────────────────┐
│              Unity 端（Unomata.Gameplay）      │
│  TPS主线 / 骇入触发 / 敌人管理 / UI表现         │
│                                              │
│  调用 Core 公开方法 ──→  监听 Core 事件        │
└───────────────────┬──────────────────────────┘
                    │ 接口边界（本文档范围）
┌───────────────────▼──────────────────────────┐
│              Core 层（Unomata.Core）           │
│  接龙规则 / 牌组生成 / 方向状态机 / 计时 / 得分 │
│  严禁引用 UnityEngine                          │
└─────────────────────────────────────────────┘
```

---

## 二、Core 层对外暴露的类

### `HackSession`

已实现的单次会话 API（签名摘要）：

```csharp
public sealed class HackSession
{
    public HackSession(HackDifficultyConfig config);
    public HackSession(HackDifficultyConfig config, Random random);
    public void Start();
    public void Tick(float deltaTime);
    public void SelectOption(int optionIndex);
    public void Surrender();

    public bool IsActive { get; }
    public int ChainCount { get; }       // 全部合法接牌，包含溢出
    public int BasePot { get; }
    public int MaxPot { get; }           // 动态，满档后冻结
    public int OverflowCount { get; }
    public bool IsMaxLatched { get; }
    public float TimeRemaining { get; }
    public CardData CurrentCard { get; } // 按值深复制；开局 Empty/null/null
    public CardData[] CurrentOptions { get; } // 数组与元素均为防御副本
    public ChainDirection CurrentDirection { get; }

    public event Action<CardData, CardData[], bool>? OnNewRound;
    public event Action<int>? OnChainSuccess;
    public event Action<int>? OnChainFailed;
    public event Action<int>? OnTimeUp;
    public event Action<int>? OnMaxReached; // 冻结 MaxPot
    public event Action<int>? OnOverflow;   // 累计溢出数
    public event Action<ChainDirection>? OnDirectionChanged;
    public event Action<HackResult>? OnSessionEnd;
}
```

- 构造复制配置；OptionCount 必须为 3–5，BasePot 正整数，TotalTime 有限正数，两概率为 [0,1] 内有限数。null 配置/Random 抛 ArgumentNullException；其他非法配置抛 ArgumentOutOfRangeException。
- 一个实例只 Start 一次。再次 Start、未启动或已结束时的 Tick/SelectOption/Surrender 均无操作，不产生事件或随机抽样。重开使用新实例。
- Active 状态下 Tick(0) 无操作；负数/NaN/Infinity 抛参数异常；到期归零并结束。同一宿主帧按调用顺序处理，已经 Tick 到期后不能再选牌。
- 活动会话的越界索引是参数异常，不算 WrongCard；合法索引指向非法牌才结束为 WrongCard。
- 时间只由 Tick 传入；注入 Random 由调用者独占。同版本、同运行时的配置/seed/输入可重放，不承诺跨运行时或算法版本的同牌序。
- 查询和 OnNewRound 返回隔离副本；每个订阅者获得自己的可变牌/数组。修改返回值不能影响会话或其他监听器。CardData.Empty 本身保留旧单例契约，Session 不依赖其可变内容或承诺相同引用。
- 合法接牌先完整提交牌效、计数、满档/溢出及新轮选项，再依次通知 Success → 可选 DirectionChanged → 可选 MaxReached → 可选 Overflow → NewRound。回调查询可读到同一提交状态。
- 终止先提交 IsActive=false 和只读结果，再发送 WrongCard 的 Failed→End、TimeUp 的 TimeUp→End，或 Surrender 的 End。结束只一次，最后牌面及已有收益保留。
- 回调中可查询、订阅或退订；Start/Tick/SelectOption/Surrender 重入抛 InvalidOperationException。每类事件的订阅列表在该次发送开始时固定。
- 监听器异常不阻断本批次其余通知，最后通过 AggregateException 报给原调用者；业务已提交，宿主不能将异常视为“操作未执行”而盲目重试。计数溢出/下一轮准备失败在提交前报告，不产生半状态；外部随机源已消耗的序列不回滚。

Core 仅提供满档状态、溢出事实与结束结果。满档不提前修改敌人 H；实际充能发放、免罚、F 防误触与死局窗口均由后续 Unity 消费。TargetId / OnComboTriggered 不在当前成员中。

---

### `HackDifficultyConfig`
难度参数数据类，由 Unity 端根据当前波次生成后传入 `HackSession`。

```csharp
namespace Unomata.Core
{
    public class HackDifficultyConfig
    {
        public int   OptionCount;        // 会话支持 3、4、5；构造时复制并校验
        public int   TargetChainCount;   // basePot：满档基线（达到 100% 伤害去除所需接龙数）
        public float TotalTime;          // 本次骇入总倒计时（秒）
        public float SolvableRate;       // 本轮"有解"概率（0~1），由 Unity 端按 SyncRate 计算后传入
        public float WildAppearRate;     // 本轮王牌出现概率（0~1，独立判定，与 SolvableRate 解耦），建议默认 0.05
    }
}
```

> `TargetChainCount` 即文档中所称的 `basePot`，是 `DamageReductionFactor` 计算的分母。
> `MaxPot` 由会话内部根据玩家接到的反转/王牌数量动态计算，不在 config 中。
>
> `SolvableRate` 与旧字段 `ValidCardRatio` 不同：
> - 旧字段表示"每张选项独立合法的概率"（按张计算）
> - 新字段表示"本轮选项内至少存在一张合法牌的概率"（按轮计算）
> - 一般状态下 `isSolvable=true` 贡献 1 张普通合法牌；独立 Wild 或合法位扩展可增加合法选项，详见第五节"发牌算法"
>
> `WildAppearRate` 只控制发牌时是否塞入王牌，不改变 `SolvableRate` 的抽样；玩家实际接出王牌后，仍按玩法规则重置接龙基准，并在未满档时使 MaxPot +4。
> 王牌出现时会占用一个选项位（即非法牌位减少 1）。

---

### `CardData`
单张牌的既有可变数据载体；合法性由会话内部的 CardChainRules 判定，不提供 CanFollow。会话对外返回深复制，调用者修改 CardData 不等于向会话提交输入。

```csharp
namespace Unomata.Core
{
    public class CardData
    {
        public CardType   Type;     // Number / Reverse / Wild / Empty
        public CardColor? Color;    // Number/Reverse 有颜色；Wild/Empty 为 null
        public int?       Number;   // 仅 Number 类型有值（0~9）；其它类型为 null

        // 开局占位空牌的静态实例，UI 可识别此实例显示空白卡
        public static readonly CardData Empty;
    }

    public enum CardType
    {
        Number,    // 有色有数字（0~9）
        Reverse,   // 有色无数字，作为 next 时切换接龙方向
        Wild,      // 无色无数字，作为 next 永远合法，作为 prev 重置颜色和数字基准
        Empty      // 仅作开局 CurrentCard 占位，不出现在选项中
    }

    public enum CardColor { Red, Blue, Green, Yellow }

    public enum ChainDirection { Ascending, Descending }
}
```

#### 合法性判定（`HackSession` 内部，不暴露为 CardData 方法）

会话维护内部状态：

```csharp
// 伪代码（实现细节属 Core 层私有）
class SessionState
{
    public CardColor?    LastColor;     // 当前牌颜色（Wild/Empty 后为 null）
    public int?          LastNumber;    // 当前牌数字（Reverse/Wild/Empty 后为 null）
    public ChainDirection Direction;    // 初始 Ascending，反转牌切换
}

bool IsValidNext(CardData next, SessionState s)
{
    if (next.Type == CardType.Wild)    return true;       // 王牌永远合法
    if (next.Type == CardType.Empty)   return false;      // Empty 不应出现在选项中
    if (next.Type == CardType.Reverse) return s.LastColor == null
                                           || next.Color == s.LastColor;
    // Number
    if (s.LastColor == null)       return true;            // 开局 / 王牌后任意合法
    if (next.Color == s.LastColor) return true;            // 同色任意数字合法
    if (s.LastNumber == null)      return false;           // 反转后异色全非法（lastColor!=null + lastNumber==null）
    return s.Direction == ChainDirection.Ascending
        ? next.Number == s.LastNumber + 1                  // 严格 +1
        : next.Number == s.LastNumber - 1;                 // 严格 -1
}

void ApplyPrev(CardData prev, SessionState s)
{
    switch (prev.Type)
    {
        case CardType.Number:
            s.LastColor = prev.Color; s.LastNumber = prev.Number; break;
        case CardType.Reverse:
            s.LastColor = prev.Color; s.LastNumber = null;
            s.Direction = s.Direction == ChainDirection.Ascending
                ? ChainDirection.Descending : ChainDirection.Ascending;
            break;
        case CardType.Wild:
            s.LastColor = null; s.LastNumber = null; break;
        case CardType.Empty:
            // 开局占位，不会作为玩家打出的 prev
            break;
    }
}
```

---

### `HackResult`

已实现的不可变结算快照，由 OnSessionEnd 携带；构造由 Core 控制，外部仅可读取：

```csharp
public sealed class HackResult
{
    public int ChainCount { get; }       // 包含溢出
    public int BasePot { get; }
    public int MaxPot { get; }           // 未满档为当前值，满档后为冻结值
    public int OverflowCount { get; }
    public bool IsMaxReached { get; }
    public EndReason Reason { get; }
    public float DamageReductionFactor =>
        BasePot > 0
            ? System.Math.Max(0f, (float)(IsMaxReached ? MaxPot : ChainCount) / BasePot)
            : 0f;
}
public enum EndReason { TimeUp, WrongCard, Surrender }
```

三种结束原因使用同一 H 公式。H 可大于 1，但不能替代满档状态：BasePot=10、MaxPot=12、ChainCount=11 时 H=1.1、未满档、溢出0；ChainCount=15 且已满档时 H=1.2、溢出3。刚满档那张牌不计溢出，后续任何合法牌只增加一次溢出，不再扩展 MaxPot。

OnMaxReached 只锁定本次收益，实际敌人 H 在后续 Unity 的 OnSessionEnd 消费中覆盖。满档免罚由 IsMaxReached 支持；Core 不直接扣血、扣同步率或回血，终止不清空已获溢出量。

---

### `ComboType`（预留枚举，v1不实现）

```csharp
namespace Unomata.Core
{
    public enum ComboType
    {
        None,
        SameColorTwice,        // 连续两次同色 → 时间延长
        SameDirectionTwice,    // 连续两次符合方向数字 → 额外伤害加成
    }
}
```

---

## 三、Unity 端职责（规划，尚未接入）

Unity 端**不实现任何接龙规则逻辑**，只负责：

| 职责 | 说明 |
|------|------|
| 生成 `HackDifficultyConfig` | 根据当前波次数计算参数 |
| 创建 `HackSession` | 骇入命中目标后 `new HackSession(config)` |
| 调用 `Start()` | 命中确认后启动会话 |
| 每帧调用 `Tick(deltaTime)` | 驱动计时 |
| 调用 `SelectOption(index)` | 将玩家UI点击转为索引传入 |
| 调用 `Surrender()` | 活动会话中 F 通过启动防误触检查后主动弃牌，或死局反应窗口超时；后者不受 F 窗口限制 |
| 监听所有事件 | 驱动UI表现、扣血、结算伤害减免、充能 |
| 维护 `SyncRate` 状态 | 战术资源（详见 `GAME_DESIGN.md` 同步率章节），用于计算 `SolvableRate` 传入 config |
| 死局反应窗口管理 | 收到 `OnNewRound(..., isDeadlock=true)` 后启动倒计时；玩家窗口内 `Surrender()` 给奖励，超时则 Unity 主动 `Surrender()` 不奖励 |
| 将 `HackResult` 应用到目标敌人 | 仅在会话结束时应用结果 H，覆盖旧值并按配置计时清零；满档事件不提前写入 H |

### 扣血判定（Unity 端基于事件）

```
OnChainFailed 触发时：
  若 session.IsMaxLatched：
    不扣血、不扣 SyncRate，保留已获得的溢出充能
  否则：
    原 Phase 1 固定扣血占位仅适用于此分支，由 Unity 处理
    最终扣血/扣 SyncRate 方案与数值待 GAME_DESIGN.md 3.7.2 确认
  不以 chain >= BasePot 或 H>=1 判断免罚；错误牌不增加链数或充能

OnTimeUp 触发时：
  → 永远不扣血

OnSessionEnd 携带的 HackResult.Reason 区分原因：
  - WrongCard: 接错；扣血与否依上面规则
  - TimeUp:    超时；不扣血
  - Surrender: 主动弃牌（玩家按键或死局超时强退）；不扣血、不扣 SyncRate
  - 任意 Reason + IsMaxReached=true：无骇入中断惩罚，H 使用冻结 MaxPot，已有充能保留
```

满档免罚不影响 TPS 敌人造成的伤害及其同步率变化。惩罚只结算一次，不能在 `OnChainFailed` 与 `OnSessionEnd` 各扣一次；`OnOverflow` 已发放的充能也不能在结果汇总时重复发放。

### F 键分派与启动防误触（Unity 端）

- 无活动会话：新按下 F 尝试骇入目标。
- 有活动会话、仍在启动防误触窗口：忽略 F，不排队、不延迟补发弃牌。
- 有活动会话、窗口已结束：新按下 F 调用 `Surrender()`；不创建第二个会话、不切换目标。
- 持住启动用的 F 跨过窗口不会自动弃牌，需释放后重新按下；同一次按下只分派一次，不在弃牌后立即重开。
- 窗口暂定 0.2~0.3 秒，具体时长仍待配置；Core 不感知该窗口，Tick 超时及 Unity 死局超时退出照常生效。

### 死局反应窗口（Unity 端）

```
OnNewRound(card, options, isDeadlock):
  if isDeadlock:
      deadlockStartTime = Time.time
      启动 UI 警告（红色边框 / 闪烁）
  else:
      deadlockStartTime = -1

通过上述 F 防误触检查的主动弃牌:
  if deadlockStartTime > 0 && Time.time - deadlockStartTime <= DEADLOCK_WINDOW_SEC:
      → SyncRate 奖励（数值由 Unity 端常量决定）
  session.Surrender()

每帧:
  if deadlockStartTime > 0 && 已超 DEADLOCK_WINDOW_SEC:
      session.Surrender()    // 不奖励
      deadlockStartTime = -1
```

**反应窗口时长 `DEADLOCK_WINDOW_SEC`、奖励量 `DEADLOCK_BREAKTHROUGH_REWARD` 全部由 Unity 端配置，Core 不可见。**

---

## 四、典型调用流程（Unity 侧为规划）

```
[无活动会话时新按下 F]
    → Unity端 Raycast 检测目标
    → 命中 → 按 SyncRate 生成 HackDifficultyConfig
       SolvableRate = 0.5 + 0.45 × syncRate
       WildAppearRate = 0.05 (常量, 后续可调)
    → new HackSession(config)
    → 订阅所有事件
    → session.Start()
        → 触发 OnNewRound(CardData.Empty, options[], isDeadlock=false)
        → CurrentCard 初始为 Empty，CurrentDirection = Ascending

[每帧]
    → session.Tick(Time.deltaTime)
    → 检查死局窗口超时 → 必要时 session.Surrender()

[玩家点击选项卡]
    → session.SelectOption(index)

[活动会话中新按下 F]
    → 启动防误触窗口内忽略；窗口外继续
    → 判断是否在死局窗口内 → 决定 SyncRate 奖励
    → session.Surrender()

[监听事件]
    → OnNewRound          → 刷新UI显示当前牌 / 选项 / 方向箭头 / 死局警告
    → OnChainSuccess      → 更新接龙计数UI
    → OnDirectionChanged  → UI 播放方向切换动画
    → OnMaxReached        → 播放满档特效，UI 标记免罚；H 已冻结但尚不写入敌人
    → OnOverflow          → 每新增一次溢出，回复技能充能 +1；不提高 H
    → OnChainFailed       → 已满档免罚；未满档按待定惩罚方案处理，关闭UI
    → OnTimeUp            → 关闭UI（不扣血）
    → OnSessionEnd        → 将 result.DamageReductionFactor 写入目标敌人
                            （满档后使用冻结 MaxPot 的 H，factor > 1 时附加受击加成）
```

---

## 五、发牌算法（Core 内部约定）

每轮选项生成的伪代码（**Option F：合法位扩展守卫版**）：

```
generate_options(state, config):
    # 王牌走独立通道，不进 deck
    deck        = 40 张 Number + 8 张 Reverse        // 共 48 张逻辑牌池
    legalPool   = [c in deck if IsValidNext(c, state)]
    illegalPool = [c in deck if not IsValidNext(c, state)]

    isSolvable = roll(config.SolvableRate)      // 本轮是否有解（下界）
    hasWild    = roll(config.WildAppearRate)    // 本轮是否塞王牌

    options = []
    if hasWild:
        options.append(Wild)                    // Wild 占 1 个选项位

    # 计算合法位 / 非法位
    legalSlot   = isSolvable ? 1 : 0
    illegalSlot = config.OptionCount - len(options) - legalSlot

    # 守卫按不同牌值容量判断，逻辑副本仅保留抽样权重
    legalCapacity   = count_distinct_values(legalPool)
    illegalCapacity = count_distinct_values(illegalPool)
    if illegalSlot > illegalCapacity:
        deficit      = illegalSlot - illegalCapacity
        illegalSlot -= deficit
        legalSlot   += deficit                  // 用合法池补齐

    # 守卫：合法池也不够（极端罕见，例如 deck 异常小）
    legalSlot = min(legalSlot, legalCapacity)

    options += sample_weighted_unique_values(legalPool,   legalSlot)
    options += sample_weighted_unique_values(illegalPool, illegalSlot)

    shuffle(options)
    isDeadlock = (options 中无任一 IsValidNext(opt, state) == true)
    return (options, isDeadlock)
```

`sample_weighted_unique_values` 先按剩余逻辑副本数抽一个牌值，再移除该值的所有副本；同色 Reverse 初次被选前保留双份权重，但一轮只显示一次。每轮牌池独立，跨轮可重。生成结果和牌池查询均不泄漏共享可变 CardData。

逻辑张数不等于不同值容量：开局/Wild 后为48张/44种合法值；反转后为12张/11种合法值、36张/33种非法值。正常3–5选项始终足额；非典型配置超过值容量才允许短数组。

四种轮次组合（一般情形，非法池充裕）：

| isSolvable | hasWild | 实际有解？ | isDeadlock | 选项构成（OptionCount=3 示例） |
|------------|---------|-----------|------------|------------------------------|
| true  | true  | 是 | false | 1 王牌 + 1 合法 + 1 非法 |
| true  | false | 是 | false | 1 合法 + 2 非法 |
| false | true  | 是 | false | 1 王牌 + 2 非法 |
| false | false | 否 | **true** | 3 非法 |

**合法位扩展守卫触发情形**（非法池规模不足时）：

| state 形态 | 非法池规模 | 行为 |
|-----------|-----------|------|
| `(null, null, *)` 开局 / Wild 后 | 0 张 | 全部位用合法池补，`isSolvable` 强制为下界，`isDeadlock = false` |
| `(C, null, *)` 反转牌后 | 36 张（30 张异色 Number + 6 张异色 Reverse） | OptionCount=3~5 时非法池充裕，守卫不触发；无合法牌且无 Wild 时可死局 |
| `(C, N, *)` 一般中盘 | ~33 张 | 充足，标准算法正常运行 |
| `(C, 9, Asc)` / `(C, 0, Desc)` 边界 | ~36 张 | 充足，标准算法正常运行 |

> **isSolvable 语义为下界**：实际有解率 ≥ 配置 `SolvableRate`。
> 在 `lastColor == null` 状态下实际有解率被强制提升到 100%。

约束：
- 选项内**不重复**（同一轮 5 张选项必须两两不同；跨轮可重）
- 反转牌**不强塞**，只在合法/非法池抽样时自然出现
- 王牌**只通过 `WildAppearRate` 强塞**，不进入 deck，也不进入 `legalPool/illegalPool`
- `Empty` 牌仅作 `CurrentCard` 占位，**永不出现在选项中**

> 概率示例（`SyncRate → SolvableRate` 假设线性 0.5~0.95 + WildAppearRate=0.05）：
>
> | SyncRate | SolvableRate | 上界死局率 | 含义 |
> |----------|--------------|-----------|------|
> | 1.0      | 0.95         | 5% × 95% = 4.75% | 满同步率几乎稳过 |
> | 0.5      | 0.725        | 27.5% × 95% ≈ 26% | 中位偶尔卡死 |
> | 0.0      | 0.50         | 50% × 95% ≈ 47.5% | 零同步率每轮约一半概率死局 |
>
> 表中"死局率"为**上界**估计——在典型 OptionCount=3~5 下，`(null,null,*)` 因合法位扩展而恒不死局；反转后的 `(C,null,*)` 非法池充裕，不触发该守卫。混合各状态统计的死局率可能低于表中数值。

---

## 六、待确认事项

| 事项 | 状态 |
|------|------|
| 骇入效果持续时间（秒） | 待定，暂用常量占位 |
| 生命回复技能充能缓存上限 | 待定，平衡调整后确认 |
| 未满档接错牌惩罚机制（扣血/掉同步率/两者） | 待定，参见 `GAME_DESIGN.md` 3.7.2；满档免罚已确认 |
| 骇入启动防误触窗口时长 | 暂定 0.2~0.3 秒；窗口结束后 F 主动弃牌已确认 |
| 死局反应窗口时长 / 突破奖励量 | Unity 端常量，待 Phase 5 平衡 |
| `WildAppearRate` 默认值 | 暂定 0.05，Phase 5 平衡 |
| `SyncRate → SolvableRate` 映射公式 | 暂定 `0.5 + 0.45 × syncRate`，Phase 5 平衡 |


## Unity 越肩瞄准输出（2026-09-18 已验收，非 Core 契约）

`Unomata.Gameplay.AimSnapshot` 已实现并接入 SampleScene，整体验收状态见 [动画记录](AboutTheAnimation.md)。不会改变本文前述规划中的 Core/HackSession 接口。

读取入口：`GameApp.Interface.SendQuery(new AimSnapshotQuery(sceneContext, frame))`。消费者必须在该帧 `PlayerAimPresentation` 完成之后读取；未完成、过期帧或旧场景代际不返回 Ready。Query 没有射线、事件或场景写入副作用。本次 ShootingController 已在最终姿态之后接入射线射击消费，运行证据与用户验收记录见 SHOOTING_BASELINE；没有物理弹丸。

| 字段 | 语义 |
| --- | --- |
| SceneGeneration / FrameId | 场景表现会话 Guid / 最终姿态帧 |
| Status | Inactive、Transition、Ready、Blocked、Invalid |
| Failure | 明确的失效/遮挡原因；内部起点、不可达近点、非法配置、过期或不可达手部均可区分 |
| MuzzlePosition / BarrelDirection | 最终实际枪口世界位置 / 单位枪管方向，不是相机方向或预期方向 |
| DesiredTarget | 最终渲染相机中心最近有效命中；无命中为配置远点，默认 200m |
| HasObstruction / ObstructionPoint | 枪口路径受阻及较近阻挡点，与期望目标分开 |
| AimErrorDegrees | 实际枪管与目标连线的角误差 |

写入流程由表现协调者发出 BeginAimContext、PrepareAimFrame、CompleteAimFrame、InvalidateAim Command，领域判断在 IAimSystem。Complete 提交最终枪口和握把可达性，不进行射击；普通走跑跳保持连续 Ready，只有实际举放枪处于 Transition。失焦、停用或退出使会话失效，清理不访问惰性入口创建新架构。

## Unity 射击与敌人受击（2026-09-19 已验收归档）

交付范围见 [unity-shooting-damage-loop](../openspec/changes/archive/2026-09-19-unity-shooting-damage-loop/proposal.md)；具体新类型和时序见其 [设计](../openspec/changes/archive/2026-09-19-unity-shooting-damage-loop/design.md)，代码已由 Unity 导入并接入正式/独立验证场景，领域、物理、完整输入回归与动作矩阵已有本次运行证据；用户已确认最终视听与真实切窗验收通过，见 [射击基线](SHOOTING_BASELINE.md)。

- Fire Command 继续只写输入。射击系统在最终当帧姿态后消费右键瞄准与左键开火状态；已完成举枪时左键保持按下可连发，无腰射，无限弹药。
- 实际枪口射线取得环境或敌人最近命中。稳定的枪口路径受阻仍可打在阻挡物上；过渡、内部起点、不可达、失效或旧帧不得开火，不能仅按 Blocked 状态统一放行。
- 敌人状态独立保存基础减免率 R、骇入系数 H 和 HP；伤害 D 按 `D * (1 - R * (1 - clamp(H, 0, 1))) * (1 + max(H - 1, 0))` 结算。H>1 不 clamp，实际扣血不超过当前 HP，死亡仅一次。
- 本阶段通过配置/调试命令覆盖指定胶囊的 H，后续 Linking 复用同一业务入口。Core 仍负责未来 H 的生成，消费端不计算接龙规则、不实现 H 的持续时间。
- `ShotFiredEvent` 包含 ShotId、AimContext、Frame、起点/方向/终点/法线、HitKind、EnemyId 和 Damage。`EnemyDamageResult` 包含 D/R/H、RemainingReduction、ResolvedDamage、AppliedDamage、前后 HP；`EnemyDamagedEvent` 与 `EnemyDiedEvent` 携带该结果，死亡状态在事件之前提交。
- `RegisterEnemyCommand(Guid, EnemySettings, int[])` / `UnregisterEnemyCommand(Guid)` 管理胶囊注册；`SetEnemyHackFactorCommand(Guid, float)` 覆盖 H；`EnemySnapshotQuery(Guid)` 返回只读 HP/R/H/存活状态。目标重新启用使用新 Guid，旧目标与已释放射击上下文的请求无效。
- `BeginShootingCommand` / `TickShootingCommand` / `EndShootingCommand` 管理射击上下文，Command 无返回值；`SetFireInputCommand` 始终只写输入。新射击 Query/事件不会把 Collider/GameObject 送入权威 Model。
- `ConfigureCombatAudioCommand` 提交声音配置快照，`SetMasterVolumeCommand` 经 AudioSystem 更新总音量。CombatAudioView 使用独立世界空间声部，原脚步/落地链路保留。
- 已同步正式主规格：aimed-shooting、enemy-damage、shooting-feedback、audio-system、player-input-model；原 delta 随 change 归档保留。

## Unity 敌人表现与生命周期（2026-09-19，已验收归档）

本次 change 的运行与验收边界见 [敌人表现记录](ENEMY_PRESENTATION.md)。`EnemyRegisteredEvent(EnemySnapshot)` 在注册状态/碰撞映射提交后发布；`EnemyUnregisteredEvent(Guid)` 在实际移除后发布，失败注册和重复注销不产生成功事实。View 采用先订阅、后查询并匹配当前身份，旧事件不影响新实例。

EnemyController 只处理注册和碰撞；EnemyPresentationView 管理模型动作与隐藏，EnemyStatusView 只显示当前 HP 及剩余减伤/额外易伤。死亡立即关闭碰撞和 UI，机甲播完动画后隐藏，胶囊仍立即隐藏。伤害公式、H 的覆盖接口及射击事实保持；本 change 的 enemy-damage、enemy-presentation、enemy-status-ui 三份 delta 已同步正式主规格并归档。
