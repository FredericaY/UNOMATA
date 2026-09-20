## Why

Core 已完成 A1–A3 的卡牌类型、合法性与选项生成，但缺少可从启动推进到结束的骇入会话，Console 仍仅输出 scaffold。满档后 H 冻结、溢出只给回复充能及满档免罚已经确认，现在将 A4–A7 合为一个可独立验收的交付，为后续 Unity 骇入接入提供真实契约。

## What Changes

- 实现单次使用的 `HackSession`：配置快照、随机源注入、Start、外部 Tick、选牌、轮次刷新、方向变化与 8 个正式 C# 事件。
- 实现动态 MaxPot、满档单向 latch、H 冻结与溢出计数。接牌先更新牌效和 MaxPot，再判满档；满档那张不计溢出，后续任何合法牌只增加一次回复充能对应的溢出量。
- 实现 TimeUp / WrongCard / Surrender 三种幂等结束路径及只读 `HackResult`：未满档 H=ChainCount/BasePot，满档后 H=冻结 MaxPot/BasePot，保留全部合法链数及已获溢出量。
- 明确非法配置/输入、调用时机、事件顺序、事件重入、订阅者异常和可变数据隔离，防止外部修改配置或牌面改变权威会话。
- 对直接依赖的 A3 增加定向防护：按牌值保证同轮选项唯一，避免两张同色 Reverse 同时出现；生成结果不泄漏可变共享牌池。保持 48 张逻辑池、Reverse 权重、独立 Wild、有解概率与匹配规则。
- 将 Console 替换为有限步、固定 seed 可重放的真实会话演示，覆盖三种结束原因、死局、满档及溢出；它是 Core 的外部消费者，不访问内部规则或伪造结算。
- 交付 Unity 编译兼容性预检报告与后续单一源码接入方案；本次不迁入 Unity、不改变正式运行目标或包版本。

### Scope and Non-Goals

实施范围限 `CardChainCore/src`、`tests`、`console`、必要的预检工具与相关文档。A4–A7 在同一 change 内分阶段实现并验证。

Core 只输出溢出量、事件及满档/结束状态；实际充能库存、回血、HP/SyncRate 惩罚均属 Unity 后续工作。F 的防误触与弃牌语义已确认，本次只实现 Surrender API，不接输入动作。骇入目标检测、UI、HackSystem/Linking、H 生效时长、敌人 AI/波次、场景/Prefab、Combo 与多目标均不实施。Console 不建设完整交互 UI、实时键盘循环或平衡模拟平台。

未满档惩罚方案、各项数值、充能上限及 F 窗口具体时长继续 TBD，均不阻塞纯 Core 会话。兼容性预检允许输出明确的不兼容项和后续处理清单，不把“报告完成”表述为“Unity 已可运行”。

## Capabilities

### New Capabilities

- `cardchain-session`：单次会话生命周期、计时与轮次、奖励池/溢出、事件一致性、完整结果、边界与数据所有权。

### Modified Capabilities

- `cardchain-deck-generator`：补充同轮按牌值去重、保留逻辑牌权重及生成结果隔离的可验证要求。
- `cardchain-core-scaffold`：Console 从占位升级为完整会话演示，验收必须运行真实测试和会话；增加有明确证据边界的兼容性预检要求。

## Impact

- 新增 Core 会话/结果及内部辅助类型；复用 CardChainRules、SessionState、OptionGenerator，不复制接龙规则。允许修复本次会话直接依赖的 A3 缺陷，范围不扩展为全面 Core 重构。
- 保留已有 CardData/HackDifficultyConfig 数据载体的调用方式；会话边界使用防御性复制，结果使用只读快照。INTERFACE 的未实施示意接口补充 Random 构造重载、边界及事件契约。
- Console 保持只引用 Core；测试继续使用现有 xUnit 依赖，Core 无新增运行时依赖。正式三项目保持 net8.0，临时预检产物不加入运行时程序集或 Git。
- 风险：事件回调重复结算、特殊牌抬高满档门槛的处理顺序、共享可变牌泄漏、重复 Reverse 绕过现有小样本测试，以及现代 C#/.NET API 的 Unity 兼容性。设计分别约束并安排定向验证。
- 当前 139 项通过是历史记录，本 change 必须重跑 A1–A3 与新增测试；没有 Unity 场景或视觉验收要求，不把规划完成视为实现完成。
- 同步 Docs/INTERFACE、GAME_DESIGN（仅必要澄清）、ARCHITECTURE、DEVELOPMENT_PLAN、TODO、DEPENDENCIES、DEVELOPMENT_SETUP 与 README 双语；预检证据集中记录于 Docs/CORE_COMPATIBILITY.md。本轮提案仅更新规划入口；主 specs 在实现和验收后再同步。历史归档和已被替代的旧 IK 任务不改写。
