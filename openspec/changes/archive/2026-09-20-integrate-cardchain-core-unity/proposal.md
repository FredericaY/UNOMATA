## Why

完整接龙会话已在独立 .NET 8 工程中交付，但 Unity 尚不能使用它：已有编译预检定位到直接源码的 C# 9 语法限制及 netstandard2.1 的泛型 Enum.GetValues API 不兼容。本 change 完成 TODO 三步路线的第一步，让同源 Core 库在当前 Unity 编辑器内真实运行，为后续数字键骇入 UI 和目标联动提供可验收的依赖。

## What Changes

- **BREAKING（内部构建约定）**：Core 从仅 net8.0 调整为同一项目、同一运行源码集合构建 net8.0 与 netstandard2.1；tests/console 继续 net8.0，保留三个项目和零第三方运行时依赖。
- 修复 OptionGenerator 的兼容 API，保持牌池、权重、规则、事件、奖励与公开 API 不变；Unity 消费生成 DLL，不复制一份 C# 源码。
- 建立显式构建、校验、导入与过期检测入口，记录运行源码/构建配置指纹、目标框架、工具版本和 DLL 哈希；构建失败不得部署旧库或报告成功。
- 在项目自有资产目录导入生成库，明确 PluginImporter 配置与程序集引用，保留 GUID；隔离 Editor 验证代码，避免测试/Console 进入运行程序集。
- 用公开 API 在 Unity 内验证三种结束、死局、满档/溢出、数据隔离、异常通知及订阅清理；完成实际 Play Mode 启停和重复运行，核对 Console 与现有正式场景无接入副作用。
- 同步受影响的构建规格、环境入口和进度文档，保留既有预检失败及历史验收记录。

### Scope and Non-Goals

范围限 Core 构建/必要兼容修复、发布与校验工具、生成 DLL/来源清单及其 Unity 导入配置、隔离 Editor 验证入口和共享文档。验收环境是现有 Unity 2022.3.62f3 编辑器；目标平台和 Player 构建后端保持 TBD，本次不把编辑器运行通过表述为独立 Player、IL2CPP 或其他平台通过。

本次不实现正式 HackSystem/Linking、GameApp 新业务注册、F/数字键输入、骇入 UI、目标绑定/H 生效时长、HP/SyncRate/回复库存、敌人 AI/波次、Combo 或多目标，也不升级 Unity、SDK 或包。后续 UI 沿用已确认数字键、横向卡牌与键帽区别牌面数字的方案，不在本 change 重新设计。

### Relationship to Existing Changes

复用已归档 complete-cardchain-session 的真实会话与公开契约；318 项通过属于历史证据，实施时须重跑。旧 aim-ik-rig-constraint 保持历史状态，不作为前置。本次提案不同步 delta 到主 specs、不提前标记实现完成。

## Capabilities

### New Capabilities

- `cardchain-unity-integration`：同源生成库的发布/新鲜度校验、Unity 导入与消费、隔离公开 API 验证、生命周期与验收平台边界。

### Modified Capabilities

- `cardchain-core-scaffold`：统一编译配置支持 Core 双目标与 tests/console 单目标；以同源 DLL 消费替代直接源码迁入的描述，明确历史兼容性预检与正式接入的证据区别。

## Impact

- Core：CardChainCore/Directory.Build.props、src/Unomata.Core/Unomata.Core.csproj、CardChain/OptionGenerator.cs 与必要兼容回归；现有 tests/console 的运行目标及公开契约保持。
- 工具与资产：拟新增 Tools/Build-CoreForUnity.ps1 和 Assets/_Project/Editor/Validation 下的导入/验证入口；生成库与来源清单位于 Assets/_Project/Plugins/Unomata.Core/。无正式 Scene/Prefab 或供应商资产变更，不增加永久 Sandbox 场景。
- 依赖：沿用现有 .NET SDK、Unity 和 Unity Test/Editor 能力，不增加 Core NuGet 包。生成 DLL 的 Git 跟踪、尺寸及 meta 策略在 design 中明确。
- 风险：双目标配置互相覆盖、拿到旧 DLL、程序集重复解析、测试依赖泄漏、.NET/Unity 随机序列差异及事件未清理；须分别验证，不能用一次 SDK 编译代替。
- 文档：规划期只同步 TODO/DEVELOPMENT_PLAN 的入口与计划状态；实施收口同步 CORE_COMPATIBILITY、ARCHITECTURE、INTERFACE、DEPENDENCIES、DEVELOPMENT_SETUP、README 双语及主规格。rules.md 和历史归档不修改。
