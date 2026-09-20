# cardchain-core-scaffold Specification

## Purpose

定义独立 Core 类库、xUnit 测试和控制台项目的目录布局、运行时目标与开发入口，使卡牌逻辑可以脱离 Unity 构建和验证，并为后续会话实现提供基础。

## Requirements

### Requirement: 解决方案与项目布局

`CardChainCore/` 目录 SHALL 包含一个 `CardChainCore.sln` 解决方案文件，并以 `src/` / `tests/` / `console/` 三段式组织三个项目：`src/Unomata.Core/`、`tests/Unomata.Core.Tests/`、`console/Unomata.Core.Console/`。`.gitkeep` 在脚手架建立后 SHALL 被删除。

#### Scenario: 解决方案文件存在且包含三个项目

- **WHEN** 在 `CardChainCore/` 目录下执行 `dotnet sln list`
- **THEN** 输出 SHALL 列出且仅列出 `src/Unomata.Core/Unomata.Core.csproj`、`tests/Unomata.Core.Tests/Unomata.Core.Tests.csproj`、`console/Unomata.Core.Console/Unomata.Core.Console.csproj` 三个项目

#### Scenario: 历史占位文件已清理

- **WHEN** 检查 `CardChainCore/` 目录
- **THEN** 该目录下 SHALL NOT 存在 `.gitkeep` 文件

---

### Requirement: 统一编译配置

`CardChainCore/Directory.Build.props` SHALL 集中声明所有项目共享的核心编译选项，包括 `TargetFramework=net8.0`、`Nullable=enable`、`ImplicitUsings=enable`、`LangVersion=latest`、`TreatWarningsAsErrors=true`。三个 `.csproj` SHALL NOT 重复声明这些属性。

#### Scenario: Directory.Build.props 包含约定属性

- **WHEN** 读取 `CardChainCore/Directory.Build.props`
- **THEN** 文件 SHALL 至少包含 `<TargetFramework>net8.0</TargetFramework>`、`<Nullable>enable</Nullable>`、`<ImplicitUsings>enable</ImplicitUsings>`、`<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` 四个属性

#### Scenario: csproj 不重复声明公共属性

- **WHEN** 检查三个 `.csproj` 文件
- **THEN** 任一 `.csproj` SHALL NOT 显式声明 `<TargetFramework>`、`<Nullable>`、`<ImplicitUsings>` 这三个已由 props 提供的属性

---

### Requirement: Core 项目零运行时第三方依赖

`src/Unomata.Core/Unomata.Core.csproj` SHALL 是默认 SDK 类库（隐式 `OutputType=Library`），SHALL NOT 引用任何 NuGet 包，SHALL NOT 引用同解决方案内的任何其它项目，命名空间根 SHALL 为 `Unomata.Core`。

#### Scenario: Core 项目无 PackageReference

- **WHEN** 读取 `src/Unomata.Core/Unomata.Core.csproj`
- **THEN** 文件 SHALL NOT 包含任何 `<PackageReference>` 元素

#### Scenario: Core 项目无 ProjectReference

- **WHEN** 读取 `src/Unomata.Core/Unomata.Core.csproj`
- **THEN** 文件 SHALL NOT 包含任何 `<ProjectReference>` 元素

---

### Requirement: 测试项目使用 xUnit 且仅引用 Core

`tests/Unomata.Core.Tests/Unomata.Core.Tests.csproj` SHALL 引用 `Unomata.Core` 项目，SHALL 通过 `<PackageReference>` 引入 `xunit`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk` 三个包，且 SHALL NOT 引入其它第三方测试库（FluentAssertions、Moq 等）。`IsPackable` SHALL 为 `false`。

#### Scenario: 测试项目恰好引用三个测试包

- **WHEN** 读取 `tests/Unomata.Core.Tests/Unomata.Core.Tests.csproj` 的 `<PackageReference>` 列表
- **THEN** 列表 SHALL 恰好包含 `xunit`、`xunit.runner.visualstudio`、`Microsoft.NET.Test.Sdk` 三个包名（顺序不限）

#### Scenario: 测试项目引用 Core

- **WHEN** 读取 `tests/Unomata.Core.Tests/Unomata.Core.Tests.csproj`
- **THEN** 文件 SHALL 包含一个指向 `../../src/Unomata.Core/Unomata.Core.csproj` 的 `<ProjectReference>`

---

### Requirement: Console 项目作为可执行入口

console/Unomata.Core.Console/Unomata.Core.Console.csproj SHALL 设置 OutputType=Exe，仅引用 Unomata.Core 项目，不引用任何 NuGet 包。Program SHALL 驱动真实的完整会话，默认运行 all，并支持 --scenario all|timeup|wrong-card|surrender|deadlock|overflow。每个演示 SHALL 使用固定配置、seed、Tick 和选牌脚本，有最大操作步数，无交互等待或真实时间依赖。

#### Scenario: Console 是可执行项目
- **WHEN** 读取 Console 项目文件
- **THEN** SHALL 包含 OutputType=Exe

#### Scenario: Console 引用 Core
- **WHEN** 读取 Console 项目文件
- **THEN** SHALL 包含指向 ../../src/Unomata.Core/Unomata.Core.csproj 的 ProjectReference，无额外运行依赖

#### Scenario: 三种结束原因
- **WHEN** 分别运行 timeup、wrong-card、surrender 模式
- **THEN** SHALL 各驱动真实会话并恰好输出一个匹配原因的最终结果，成功退出码为 0

#### Scenario: 死局演示
- **WHEN** 运行 deadlock 模式
- **THEN** SHALL 实际收到 isDeadlock=true，再由宿主调用 Surrender，输出真实结果；不得修改或伪造死局标志

#### Scenario: 满档溢出演示
- **WHEN** 运行 overflow 模式
- **THEN** SHALL 实际得到 BasePot=10、冻结 MaxPot=12、ChainCount=15、OverflowCount=3、H=1.2、满档=true，终止后只输出一次结果

#### Scenario: 默认运行与失败诊断
- **WHEN** 无参数或使用 --scenario all，或输入未知模式/使脚本失配
- **THEN** 前两者 SHALL 有限完成五种演示；未知参数、失配、超步数或异常 SHALL 给出明确诊断并非零退出，不能挂起或打印伪造成功

### Requirement: 脚手架可构建可测试可运行

整个 Core 解决方案 SHALL 在具备约定 SDK/依赖的干净 clone 中通过标准 build/test/run。build SHALL 零警告成功；test SHALL 实际执行 A1–A3 回归和新会话用例，零失败、零跳过，零测试不得作为成功验收；默认 Console SHALL 有限完成全部实际会话演示。

#### Scenario: 解决方案构建成功
- **WHEN** 在 CardChainCore 下执行 dotnet build CardChainCore.sln
- **THEN** SHALL 退出码 0，三个项目均构建成功，无警告

#### Scenario: 测试套件可运行
- **WHEN** 执行 dotnet test CardChainCore.sln
- **THEN** SHALL 实际运行已有及新增测试，退出码 0、零失败、零跳过；报告不得复用历史通过数

#### Scenario: Console 可运行
- **WHEN** 执行 dotnet run --project console/Unomata.Core.Console
- **THEN** SHALL 退出码 0，输出五种真实会话的事件与结果，包含死局和溢出证据，不能仅输出 scaffold

### Requirement: Core 严禁引用 UnityEngine

`src/Unomata.Core/` 下的所有 `.cs` 源文件 SHALL NOT 出现 `UnityEngine` 命名空间引用，且 `Unomata.Core.csproj` SHALL NOT 引用任何 Unity 相关 DLL 或包。该约束保证 Phase 4 迁移到 Unity 内 `Assembly Definition`（`noEngineReferences=true`）时不会发生符号缺失。

#### Scenario: 源码无 UnityEngine 引用

- **WHEN** 在 `src/Unomata.Core/` 递归搜索 `using UnityEngine` 文本
- **THEN** SHALL 无任何匹配结果

### Requirement: Console 是公开契约消费者

Console SHALL 仅通过 Core 的公开构造、方法、属性和事件驱动演示，不访问内部规则、不复制合法性/奖励算法，也不人为写入会话状态。输出 SHALL 来自当次会话，包含模式、配置、seed、牌值、事件次序和最终结果。

#### Scenario: 不扩大内部可见性
- **WHEN** 检查 Console 的程序集引用与 Core 的 InternalsVisibleTo
- **THEN** Console SHALL 不被授予内部访问权，不以调用内部判定来代替公开输入脚本

#### Scenario: 相同脚本可重放
- **WHEN** 在相同运行时/实现版本下两次运行同一模式
- **THEN** 事件、牌值和结果 SHALL 一致，不依赖人工输入或墙上时钟

### Requirement: Unity 兼容性预检有明确证据边界

本 change SHALL 交付针对最终 Core 源集合的可复现编译预检与单一源码接入方案，记录实际 Unity 编译器/语言/API 环境、候选库目标编译结果、成功或失败诊断和后续迁移项。正式三项目 net8.0 配置 SHALL 保持；预检 SHALL 不修改 Unity 场景/资产/包/项目设置，不建立第二份人工维护源码。

#### Scenario: 源码预检发现不兼容
- **WHEN** 实际编译探测报告语言或 API 不兼容
- **THEN** 报告 SHALL 保留失败证据、解释原因并列出后续修复及 Unity 导入/运行验证任务；不得表述为 Unity 已可使用

#### Scenario: 候选库编译成功
- **WHEN** 临时同源库目标成功生成 DLL
- **THEN** SHALL 仅记录该目标编译通过，仍明确 Unity 导入、调用和生命周期验证未执行

#### Scenario: 工具不可用
- **WHEN** 编译器或引用环境缺失导致无法运行预检
- **THEN** SHALL 记录未执行/阻塞，预检任务不能标完成，也不能用静态推测代替编译结果

#### Scenario: 单一源码维护
- **WHEN** 审查接入方案和预检产物
- **THEN** SHALL 以 CardChainCore/src/Unomata.Core 为唯一开发源，后续 Unity 消费同源生成产物，临时探针/构建不进入正式运行程序集或 Git
