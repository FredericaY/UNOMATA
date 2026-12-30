# INTERFACE.md — 底层接口约定

> 本文档定义 `Core` 层（纯C#）与 `Unity` 端之间的所有交互接口。
> 两端开发必须严格遵守此约定，禁止绕过此文档直接跨层调用。
> 接口变更需双方确认后更新本文档，再同步实现。

## 实现状态（2026-12-30，骇入及追加目标连线已验收归档）

| 状态 | 内容 |
|---|---|
| 已实现 | CardData、枚举、HackDifficultyConfig、HackSession、只读 HackResult、8 个正式事件、计时、奖励池、满档与三种结束路径 |
| 已实现的内部逻辑 | SessionState、CardChainRules、OptionGenerator；均为 internal，生成器保留逻辑权重并按牌值去重，返回数据隔离 |
| 已验证 | 同源 net8.0/netstandard2.1 构建、333 项 .NET 测试及 Console；生成库已在 Unity Editor 实际导入，Edit/Play 会话与生命周期验证通过，见 [接入报告](CORE_COMPATIBILITY.md) |
| 已验收归档 | HackSystem/Linking、空间UI/目标连线、F/数字键、H期限及全局暂停；真实证据见[HACKING_LOOP](HACKING_LOOP.md)。SyncRate/回复库存仍为后续 |
| 2026-12-30 实验场 | [单局战斗](DefenderRound.md)接入现有 PlayerModel.HP，未扩展 Core 接口 |
| 后续扩展 | Combo/同时多会话不实现。当前目标身份由Unity宿主管理；TargetId/OnComboTriggered不是HackSession成员 |

运行源码唯一位于 `CardChainCore/src/Unomata.Core/`；Unity 消费 `Assets/_Project/Plugins/Unomata.Core/Unomata.Core.dll` 的 netstandard2.1 产物，公开成员/事件保持。正式Gameplay已消费该库并通过Editor运行验收，Player/IL2CPP仍未验证。没有 CardData.CanFollow。Core 结果已实现：未满档 H=ChainCount/BasePot，满档后 H=冻结 MaxPot/BasePot；溢出不增加 H，三种结束均保留收益。Unity 后续用 IsMaxReached 执行满档免罚，不能以 H>=1 判断是否满档。

[complete-cardchain-session](../openspec/changes/archive/2026-09-19-complete-cardchain-session/proposal.md) 实现下述Core契约。第三、四节的Unity宿主、输入、期限和暂停流程已经实现；SyncRate/库存/惩罚等明确排除项仍是规划。本次骇入范围已获最终用户验收，证据和测量限制见HACKING_LOOP。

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

### 单局战斗的 Unity 内部约定（2026-12-30，开发实验场）

- `GameApp.Interface` 下的 `CombatRoundModel` 提供 Id、Enemy、State、Phase、Remaining、Shots、Origin、Direction、Impact。Playing 期间有效。Won / Lost 只接受新的重试输入。玩家生命只读取 `PlayerModel.HP / MaxHp`。
- `TickRoundCommand` 分别传递可见点和横向射界是否通畅。中心线命中才有可见点。Visible 表示当帧实际可见，LastSeen 只在可见时更新。短暂遮挡期间 Phase 可保持 Track，瞬间露头时也可保持 Search，行为树不能仅凭 Visible 切换分支。
- `DamagePlayerCommand` 的内部构造接收轮次、敌人、射击序号、是否击中玩家和首个交点。命中与未命中均消费一次待结算射击。来源不匹配、非当前帧、重复、暂停、旧局及无参调用均不扣血。伤害取单局配置，PlayerSystem 确保生命不低于零。
- 非致命伤害不触发 Core 结束或惩罚。终局停用骇入宿主，未完成的会话直接释放，重试不继承上一局减抗。Gameplay 时钟上下文可跨轮次保留。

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
难度参数数据类，由 Unity 端从配置生成后传入 `HackSession`。当前使用固定原型配置，是否按关卡进度或 SyncRate 调整由后续设计决定。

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

        // 开局空牌模板；UI 按 Type == Empty 显示，不能依赖引用相等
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

## 三、Unity端职责（unity-hacking-loop已验收归档）

当前范围见[proposal](../openspec/changes/archive/2026-10-04-unity-hacking-loop/proposal.md)与[design](../openspec/changes/archive/2026-10-04-unity-hacking-loop/design.md)。Core公开API和三种EndReason保持；以下Unity职责已由正式Gameplay实现，运行/视觉验收状态另见专项记录。

| 职责 | 当前change约定 |
|---|---|
| 配置 | 固定原型：OptionCount3（覆盖4/5）、TargetChainCount10、TotalTime20、SolvableRate0.95、WildAppearRate0.05；配置副本进入Core |
| 会话所有权 | HackSystem唯一创建/驱动/订阅/释放，HackModel只读投影，View不持有权威会话 |
| 目标 | 启动检查右键瞄准、当前相机准星最近实体、25m角色根到命中点距离；绑定EnemyId值，不修改Core |
| 选牌 | 数字键1…5的新按下映射索引，带会话/已显示轮次/输入epoch；越界和旧输入在Unity侧忽略 |
| 时间 | 统一游戏时钟，每帧一次；暂停/恢复帧不推进，不补算墙上时间 |
| 死局 | 缓存OnNewRound的isDeadlock，2s游戏时间后在回调外Surrender；本次无突破奖励 |
| 结果 | Core调用返回后按会话身份最多消费一次，只向原存活身份应用H；满档不提前应用 |
| 效果 | EnemySystem管理每目标期限/版本；H默认10s后归零，与面板/当前会话无关 |
| 暂停 | 独立Pause Model/System合成Manual/FocusLost/ApplicationSuspended；适配桥冻结并恢复引擎/表现 |
| 表现 | 准星右侧世界空间面板保留死区和惯性，环境不遮牌。敌人头顶 UI 沿用原遮挡规则 |
| 会话时间条 | `HackSystem` 在启动时投影 `HackModel.TotalTime`，释放会话时清零。活动面板用 `TimeRemaining / TotalTime` 显示比例，隐藏与暂停不改变分母 |
| 显示确认 | `HackingPanelView` 按 `ViewRevision` 同步当前牌、`Direction` 与原顺序选项。必要图形缺失时隐藏并通过 `ClearHackPresentationCommand` 清除确认，恢复后只确认当前轮 |
| 活动目标连线 | HackingTargetLinkView只读TargetId并匹配显式场景绑定，连接躯干Collider中心与HackingPanelView.TryGetLinkAnchor返回的面板边缘；不消费候选身份、不写Model，结束/失效隐藏，暂停冻结 |

### 输入顺序和窗口

- F无会话时尝试启动；启动后0.25s内F忽略且不延迟补发，之后新按下即弃牌。持住不重复。
- 多数字只取唯一最早的有效位置，最早时间戳并列时不出牌；其他意图不进入新轮。
- 有效F弃牌优先于数字；窗口内F无效不挡数字。启动F同帧不选首轮，首轮显示后才能接受新按下。
- 暂停优先于尚未执行的玩法输入；计时到期先于本帧选牌/F，本帧结束后的F不启动新会话。
- 总时间和死局截止点按最早者处理，相同截止点为TimeUp；新死局不扣生成它之前的帧时间。
- F/数字/Jump/Fire在暂停后须释放重按，Move/Sprint/Aim/Look只取恢复后的新鲜采样。

### 目标失效与真正释放

启动后移开准星、松右键、目标遮挡/越距不取消连接。目标死亡/注销时以宿主TargetLost来源结束，Core仍用Surrender取得结果，但不写H、不惩罚、不转移，保留已有溢出计数。新身份不继承旧局。

真正宿主禁用/销毁/场景退出退订并丢弃会话，不向销毁中的世界补发成功结算。全局暂停保留会话与效果；只隐藏View不改变业务。Core回调不执行写重入，AggregateException不代表已提交的输入可以重试。

### 敌人效果入口（当前实现）

`SetEnemyHackFactorCommand(Guid,float)`保留无时限调试入口；三参数重载`(Guid,float,float)`使用当前运行上下文，四参数`(Guid,float,float,Guid)`显式校验所属上下文（显式空值拒绝）。全部委托EnemySystem。无时限调试覆盖取消旧期限；限时结果原子更新H/版本/到期，同值续期、更低覆盖、零值清除。

`EnemyHackEffectQuery`返回`EnemyHackEffectSnapshot`（身份、Factor、Revision、HasTimedEffect、SecondsRemaining）；`EnemyHackEffectChangedEvent`包含同值续期事实。旧期限只匹配原身份/版本。到期与新结算同帧时先清旧版本、再应用新结果，随后射击。死亡/注销移除期限，Gameplay运行上下文释放时清理托管效果，独立新局无旧回调。

### 资源和惩罚边界

本change只展示真实满档/溢出结果，不实现HP/SyncRate惩罚、死局奖励、回复库存或回血。未来资源接入必须以IsMaxReached判断满档免罚，不能用H>=1；OnOverflow累计数和最终结果不能重复发放同一收益。完整资源目标仍见GAME_DESIGN，不能把本次固定配置当作SyncRate实现。

## 四、典型调用流程（Unity已验收实现）

```text
早期帧:
  先处理Focus/系统挂起/Esc原因
  暂停或恢复帧 -> 清意图、冻结时间与表现、显示/移除模糊
  正常帧 -> 游戏时间推进 -> 旧H到期 -> 原会话总时间/死局截止

最终相机完成后:
  更新有效目标候选
  无活动会话 + 新F -> 当前相机目标校验 -> 创建/订阅/Start
  活动会话 -> 有效F优先，否则按数字仲裁 -> 公开Core调用
  Core回调 -> 缓存只读事实；调用返回后 -> 一次性结果桥接

射击:
  使用最终枪口与本帧最终H -> 伤害/死亡
  原骇入目标死亡 -> TargetLost结束，不写H

表现:
  读取真实快照 -> 牌面、惯性跟随、目标状态和结果反馈
  暂停保留原状态；真正销毁/退出另行清理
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
| 骇入效果持续时间（秒） | 当前原型10秒游戏时间，可配置，最终平衡另定 |
| 生命回复技能充能缓存上限 | 待定，平衡调整后确认 |
| 未满档接错牌惩罚机制（扣血/掉同步率/两者） | 待定，参见 `GAME_DESIGN.md` 3.7.2；满档免罚已确认 |
| 骇入启动防误触窗口时长 | 当前原型0.25秒游戏时间；窗口后新F主动弃牌 |
| 死局反应窗口时长 / 突破奖励量 | 当前原型2秒游戏时间；突破奖励本次不实现，后续待平衡 |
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
