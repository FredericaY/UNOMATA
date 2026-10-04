## MODIFIED Requirements

### Requirement: 统一编译配置

CardChainCore SHALL 保留三个项目及集中编译选项。Directory.Build.props SHALL 统一提供 Nullable=enable、ImplicitUsings=enable、LangVersion=latest、TreatWarningsAsErrors=true，并为 tests/console 提供 net8.0 目标。Core 项目 SHALL 声明 net8.0 与 netstandard2.1 双目标，使用相同运行源码集合；评估后不得因继承的单目标属性而漏构建其中之一。各项目 SHALL 不重复声明共享编译选项。

#### Scenario: Directory.Build.props 包含约定属性
- **WHEN** 读取共享构建配置及三个项目的评估属性
- **THEN** SHALL 存在约定的共享编译选项，tests/console 目标为 net8.0，Core 默认构建覆盖 net8.0 和 netstandard2.1

#### Scenario: csproj 不重复声明公共属性
- **WHEN** 检查三个项目文件
- **THEN** SHALL 仅由 Core 声明其双目标例外；tests/console 不重复声明 TargetFramework，各项目不重复声明共享 Nullable/ImplicitUsings 等选项

#### Scenario: 同源双目标保持既有行为
- **WHEN** 构建两种 Core 产物并执行原有测试与 Console
- **THEN** 两个目标 SHALL 均零警告构建，运行源码集合一致，原有公开 API、规则和 Console 场景保持；测试 SHALL 实际执行且零失败零跳过，不以零测试或历史记录代替

### Requirement: Core 严禁引用 UnityEngine

src/Unomata.Core 下的运行源码 SHALL 不引用 UnityEngine/UnityEditor，Core 项目及两种产物 SHALL 不引用 Unity、QFramework、测试或 Console 程序集。Unity SHALL 消费由该唯一开发源生成的兼容库，不以在 Assets 内维护另一份 Core 源码作为迁入方式。

#### Scenario: 源码无 UnityEngine 引用
- **WHEN** 检查 Core 运行源码及项目引用
- **THEN** SHALL 无 UnityEngine/UnityEditor 命名空间和 Unity 相关 DLL/包引用

#### Scenario: 两种产物不引入宿主依赖
- **WHEN** 检查 net8.0 与 netstandard2.1 产物的程序集引用及 Unity 内 Core 类型来源
- **THEN** SHALL 无 Unity/QFramework/测试/Console 依赖，Unity 中仅由一个生成库提供 Core 类型

### Requirement: Unity 兼容性预检有明确证据边界

兼容性预检 SHALL 针对当次 Core 源集合，记录实际 Unity 编译器/语言/API 环境、源码探测与候选库构建结果、诊断及单一源码接入方案。正式目标 SHALL 遵守当前统一编译配置；预检自身 SHALL 不修改正式项目目标、Unity 场景/资产/包/设置，不建立另一份人工维护源码。历史预检失败记录 SHALL 保留，新接入验收单独记录，不因选用 DLL 而要求直接源码探测必须通过。

#### Scenario: 源码预检发现不兼容
- **WHEN** 实际编译探测报告语言或 API 不兼容
- **THEN** SHALL 保留失败证据和原因；若选择同源 DLL 接入，说明源码路线未采用及替代验证，不把源码失败改写为成功或据此宣称 Unity 已可用

#### Scenario: 候选库编译成功
- **WHEN** 临时同源库目标成功生成 DLL
- **THEN** SHALL 仅记录目标编译通过，Unity 导入、调用与生命周期验收仍需各自真实执行并记录

#### Scenario: 工具不可用
- **WHEN** 编译器或引用环境缺失导致无法运行预检
- **THEN** SHALL 记录未执行/阻塞，预检任务不能标完成，也不能用静态推测代替编译结果

#### Scenario: 单一源码维护
- **WHEN** 审查接入方案和预检产物
- **THEN** SHALL 以 CardChainCore/src/Unomata.Core 为唯一开发源，Unity 消费同源生成产物；临时探针、日志和 bin/obj 不进入正式运行程序集或 Git，正式发布库另按接入契约管理
