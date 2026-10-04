## Context

动机与交付边界见 [proposal](proposal.md)。本方案需要处理独立构建、Unity 导入和宿主生命周期，满足建立 design 的条件。

已核对：Core 三项目通过 Directory.Build.props 统一为 net8.0；12 份运行源码使用文件作用域 namespace，OptionGenerator 调用 Enum.GetValues<CardColor>()。现有 [预检](../../../../Docs/CORE_COMPATIBILITY.md) 已分别记录 C# 9 与 netstandard2.1 API 失败。GameApp 尚无骇入注册，Assets/_Project/Scripts/Core 无运行源码；现有验证集中于 Assets/_Project/Editor/Validation，尚无项目自有 Plugins 目录或 asmdef。既有 Console 脚本使用 System.Random 固定 seed，接口只保证同运行时的重放。

现行 cardchain-core-scaffold 仍要求所有项目 net8.0，并提及源码迁入/asmdef；本次通过 delta 明确替换这些内部约定，不修改 cardchain-session 的规则或 API。2026-09-20 TODO 的三步路线是推进依据。

## Goals / Non-Goals

**Goals:**

- 一套源码、两个构建目标；Unity 内使用可追溯且确认已加载的 netstandard2.1 产物。
- 构建、导入、新鲜度检查有各自可诊断结果，能识别旧产物而不自动污染 Assets。
- Editor 隔离宿主实际消费公开 API，完成 Edit Mode 和 Play Mode 生命周期验证。

**Non-Goals:**

- 不通过本次技术验证创建正式 Gameplay HackSystem，不改变 Model/System 状态所有权。
- 不承诺 Player/IL2CPP 平台兼容；编辑器范围的通过不替代后续平台构建。
- 不为源码迁入全面改写 C# 语法，不建设热更新、包管理服务器或持续自动发布服务。

## Decisions

### D1. 同一 Core 项目增加双目标

Core csproj 设置 TargetFrameworks=net8.0;netstandard2.1。Directory.Build.props 保留共享 Nullable/ImplicitUsings/LangVersion/TreatWarningsAsErrors，对 tests/console 提供 net8.0；Core 排除该默认单目标，避免 TargetFramework 和 TargetFrameworks 互相覆盖。保留三个项目与现有 ProjectReference，让 tests/console 继续消费 net8.0。

OptionGenerator 改用目标 API 可用的 Enum.GetValues(Type)，保留枚举值顺序及原有牌权重/抽样顺序；只修复实际双目标构建诊断，不扩大为规则重构。没有新 NuGet 运行时依赖，不修改公开会话成员。

选择依据：Unity 当前 API profile 支持 .NET Standard 2.1，外部编译库可由 Unity 托管插件消费；语法在 SDK 侧编译，无需让 Unity 编译原始 C# 10+ 文件。仍须实际导入验证。[Unity 2022.3 .NET profile](https://docs.unity3d.com/2022.3/Documentation/Manual/dotnetProfileSupport.html)、[Microsoft 多目标构建](https://learn.microsoft.com/en-us/visualstudio/msbuild/net-sdk-multitargeting?view=vs-2022)

替代方案：直接迁入源码需修改语言/implicit using 并解决唯一来源；另建长期链接项目会维护第二份编译定义。当前同项目双目标最贴合现有三个项目边界。

### D2. 构建暂存与 Unity 导入分开

使用当前已安装的 PowerShell 7.2+（本轮 7.6.5），不新装工具；命令示例使用 pwsh。新增 Tools/Build-CoreForUnity.ps1：默认只执行 Release 的 netstandard2.1 构建、产物检查并暂存到 .utmp/core-unity/staging/；提供 -VerifyOnly 模式，针对已发布 DLL/清单只读核对，不 build、不写 Assets。命令显式选择目标，不用“找到第一个 Unomata.Core.dll”猜测输出。

构建前枚举有效运行源及构建输入，构建后复核未发生变化；纳入 Core csproj、有效 Directory.Build.props/targets、如存在的 SDK/构建配置和发布工具定义。排除 bin/obj、tests/console 和生成清单本身，路径规范化为仓库相对路径，排序后计算内容指纹。SDK 版本和关键评估属性另存，不将机器路径或不稳定时间戳纳入稳定内容指纹。

暂存清单记录：schema version、source/build-input fingerprint、相对文件及哈希、TFM、SDK、configuration、assembly name/version、模块 MVID、DLL SHA256。模块标识用于验证 Unity 真正加载的代码，避免只检查磁盘 DLL 而实际运行旧程序集。构建失败、输入中途变化或元数据不符，均非零退出，不使用旧暂存结果，不触及现有已发布库。

不自动导入的原因是构建成功与 Editor 的编译/重载完成是不同状态，也便于失败诊断和稳定保存资产 GUID。

### D3. 生成资产布局与导入配置

发布位置：Assets/_Project/Plugins/Unomata.Core/Unomata.Core.dll 及 CoreBuildManifest.json，目录和文件 meta 由 Editor 创建并保存。DLL、清单及 meta 成套跟踪，运行源码继续只在 CardChainCore；不跟踪 bin/obj、PDB、deps.json、测试宿主或日志。首次生成时记录 DLL 大小；此小型纯逻辑库按普通 Git 规划，若实际出现需 LFS 的大型产物，先解释原因再处理，不静默改变仓库策略。

新增 Editor/Validation/CoreUnityImport.cs（拟名），只依赖 Editor/BCL，首次导入前不引用 Core 类型，避免“导入工具先依赖尚不存在 DLL”。非 Play/非导入编译忙碌时，以显式传入的 PowerShell 可执行路径调用同一个 -VerifyOnly 入口（30 秒超时，不保存机器路径），先校验暂存清单、重复程序集和目标 TFM，再由 Editor 入口写入生成资产并调用 AssetDatabase.ImportAsset。既有资产仅更新内容，保留 meta/GUID；移动/重命名通过 AssetDatabase。

PluginImporter 显式配置托管 Any CPU、Editor 可用、Auto Reference 开启及引用校验。库作为普通运行时托管插件保持 Any Platform 配置供未来消费，但该标记只控制包含范围，不表示任何 Player 平台已验收。项目暂不新增 Gameplay asmdef；以后业务继续可以引用预编译库。实际 Inspector/API 参数以当前 Editor 核对为准。[Unity 插件导入配置](https://docs.unity3d.com/2022.3/Documentation/Manual/PluginInspector.html)

先保存可恢复的旧 DLL/清单，文件更新和 AssetDatabase 操作在一个显式导入流程中执行；失败记录为失败并恢复原有成套资产。异步编译/重载后由独立校验入口确认已加载 assembly MVID 与清单一致，导入请求返回不等于成功。暂存失败不触发此步骤。

### D4. Editor 验证宿主与所有权

拟新增 Editor/Validation/CoreUnityValidation.cs、CoreUnityValidationRun.cs 和验证用随机输入适配。它们进入 Assembly-CSharp-Editor，不成为正式 MonoBehaviour 业务、不保存到 Scene/Prefab、不新增永久 Sandbox。使用显式 Run/Status/Cancel 入口供菜单或 MCP 调用；入口只协调当前测试运行句柄，每次运行独立创建会话、输入脚本及计数器。

Core.HackSession 独占计时、规则、轮次和结果；宿主按脚本传 Tick、选项索引，订阅原生 C# 事件收集观测。不会访问 GameApp.Interface、创建第二个业务 Architecture、写玩家/敌人 Model 或将测试状态加入 QFramework。未来 HackSystem/Linking 的正式桥接在下一 change 处理。

每次验证启动前检查来源清单、已加载 MVID、Editor 状态及并发运行。Edit Mode 有限步验证，Play Mode 跨实际编辑器帧执行输入脚本；每帧显式传入固定 dt，不以测试调度耗时代替 Core 时间。保留操作上限/超时，Status 只有完成全部断言并清理后才报告 passed。

### D5. 使用可验证的随机输入记录跨运行时重放

保持既有 .NET Console 的 seed 脚本与契约，不要求它在 Mono 得到同一牌序。新增验证数据放 Tools/CoreUnityFixtures/，包含配置、按顺序记录的随机请求种类/范围/返回值、选牌索引、Tick、期望牌值、关键事件和独立预期结果。数据是验证输入，不是第二份规则代码。

在 .NET 测试侧用包装 Random 记录实际 Next(min,max)/NextDouble 请求，驱动已知公开输入脚本并验证预期。Unity 使用验证专用 PlaybackRandom 返回记录值，同时严格核对调用种类、范围和耗尽；不匹配即失败，不静默补随机值。两侧消费同一份 fixture，Unity 不访问 CardChainRules/OptionGenerator internals，也不复制合法性算法。Core 的 InternalsVisibleTo 仍只授予原测试程序集。

除固定输入外，补默认构造 Random 的基本启动/结束验证，确认真实公开默认入口可用。fixture 的稳定性仅属于验证工具，不扩张为生产跨运行时 Random 保证。选择此方案是为区分 BCL 随机实现差异与 Core 接入错误；不为迁入更换生产随机算法。

### D6. 清理与异常

验证宿主保留明确的委托引用，成对订阅/退订 Core 事件、EditorApplication.update、playModeStateChanged、AssemblyReloadEvents.beforeAssemblyReload。完成、异常、Cancel、退出 Play、重载统一幂等清理，放弃未结束的验证会话时仅解除引用/订阅，不伪造 Surrender 收益。清理不调用 GameApp 等惰性入口。

OnNewRound 的死局事实仅记录，回调返回后由脚本 Surrender；遵守 Core 写重入拒绝。AggregateException 表示状态可能已提交，宿主记录异常和已观察结果，不重放上一次输入。故障测试注入监听器异常后仍验证应到达的通知，再清理。

不改变项目 Enter Play Mode 选项；实际记录当前设置。验证宿主在 Play 运行期间临时启用 Application.runInBackground，清理时恢复原值；宿主超时使用墙上时钟，Core 的 Tick 仍由脚本显式传入。实际初次运行复现了未聚焦且 runInBackground=false 时停在 frame=1，该次已取消，不计为通过。至少两个独立 Play/Stop 周期，包含正常完成和中途取消；另以脚本重载验证清理路径，确认旧 Tick/回调不再触发。现有正式 SampleScene 不挂验证脚本，正常启动不会自动跑会话。

### D7. 验收与文档

| 验证层 | 必须执行的证据 |
|---|---|
| SDK | 默认解决方案构建确实生成 Core 两目标；完整原有/新增测试零失败零跳过；Console 五模式与既有错误参数/重放验证 |
| 发布工具 | 成功暂存与只读核对；在 .utmp 测试副本中验证源/配置变化、错误 TFM、缺 SDK/构建失败、缺清单/损坏 DLL；失败不得改变正式发布组合 |
| Unity Edit Mode | 导入后重载、MVID/引用/GUID 核对、公开 API/数据隔离/重入与异常 |
| Unity Play Mode | 三种结束、死局、10/12/15→H1.2/溢出3、刚满档零溢出及满档后特殊牌；独立重跑、取消/退出/重载清理 |
| 正式场景 | 导入后的 SampleScene 短回归：移动、瞄准、射击及敌人受击；无自动验证、副作用、新增错误或未处理警告 |
| 文档 | 记录当次源/库指纹、工具/Editor 版本、断言/状态；区分失败、未执行和历史验收 |

证据在 .utmp/core-unity/，永久结论追加到 Docs/CORE_COMPATIBILITY.md；不覆盖 2026-09-19 失败预检。Tools/Test-CoreCompatibility.ps1 可保留源码路线失败诊断，不能为了“全部绿”改写源码路线的真实结果。

规划期同步 TODO 与 DEVELOPMENT_PLAN 的 change 入口、技术接入前移与尚未实施状态；实施后再更新 ARCHITECTURE、INTERFACE、DEPENDENCIES、DEVELOPMENT_SETUP、README 双语和目标框架的现状，必要时同步 openspec/config.yaml 的稳定目标描述。UI 点击选牌等下游文档对齐由下一 change 承接；rules、历史归档和未验收主规格不改。

## Risks / Trade-offs

- [双目标属性被 props 覆盖] → 检查评估属性与默认 build 两种实际产物，不只看 csproj 文本。
- [生成 DLL 与源码分离后过期] → 成套跟踪清单、只读过期检查、显式导入、重载后核对 MVID；源码改动后的旧库明确失败。
- [发布过程中 Editor 自动编译] → 暂存先校验，Editor 统一导入并等重载完成；失败恢复旧组合，验证记录不冒充成功。
- [默认 Random 的跨运行时差异] → 生产算法保持，验证通过记录/回放输入隔离差异，并保留默认构造 smoke。
- [Editor 代码依赖未导入库而先编译失败] → 先加入无 Core 引用的导入器，DLL 导入成功后再加入类型化验证入口。
- [编辑器通过被扩大为平台保证] → 本次仅验收当前 Editor；Any Platform 导入设置不构成 Player/IL2CPP 证据。
- [验证影响现有场景] → Editor 隔离、显式启动、无持久场景对象，复验正式场景及资产差异。

## Migration Plan

1. 保存当前工作区与当次 Core 回归基线；修改双目标及兼容 API，确认两目标和 .NET 消费者正常。
2. 加入暂存/校验工具、fixture 和其验证；生成成套候选，不直接写 Assets。
3. 通过无 Core 引用的 Editor 导入器导入并核对编译/重载；保存 importer/meta，再加入类型化验证入口。
4. 运行 Edit/Play Mode 验证、失败分支、生命周期及正式场景短回归；汇总当次证据。
5. 完成文档、delta 同步与归档检查。实现任务仅在真实验收后勾选，Git 提交/推送按用户授权。

回退仅针对本 change：导入失败时恢复上一组 DLL/清单且保留其 meta；首次导入无旧资产时先撤下本 change 的类型化验证依赖，再经 AssetDatabase 撤下该发布资产。构建配置与兼容修复可单独按差异恢复，不回滚已有 TODO 或其他用户修改，不改第三方包和正式场景。

## Open Questions

目标发行平台与 Player 后端仍为后续决策；不改变本次 Editor-only 验收或阻塞该技术接入。任何后续平台保证都需要单独真实构建/运行证据。
