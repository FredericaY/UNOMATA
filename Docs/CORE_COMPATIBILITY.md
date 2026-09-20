# Core 编译兼容性预检

> 2026-09-19，complete-cardchain-session 实施期间实际执行。该报告验证编译边界；没有向 Unity 导入 Core、修改场景/包或运行 Unity 骇入联动。

## 结论

当前 Core 在 .NET 8 下可构建和运行完整会话，但**尚不能直接迁入 Unity，也尚未生成可供 Unity 使用的 netstandard2.1 库**。本 change 的预检已完成；两次编译失败均有明确诊断，修复与实际导入属于后续接入 change。

| 项目 | 实测结果 |
|---|---|
| Unity 基线 | 2022.3.62f3 |
| Unity 所带 C# 编译器 | 4.3.1-3.22526.13 (41a5af9d) |
| 项目实际语言参数 | C# 9.0，来自生成的 Assembly-CSharp.rsp |
| 项目 BCL 配置 | NetStandard 2.1 引用及兼容 shim，共 122 个引用 |
| 独立 SDK | 8.0.425 |
| 探测源集合 | CardChainCore/src/Unomata.Core 中 12 份运行时 C#，排除 bin/obj、tests、console |
| Unity 源码探测 | 退出码 1；12 份文件均报告 CS8773，文件作用域 namespace 需要 C# 10 |
| SDK 同源 netstandard2.1 候选库 | 退出码 1；OptionGenerator 的 Enum.GetValues&lt;CardColor&gt; 报 CS0308，目标 API 只有非泛型 Enum.GetValues(Type) |
| Unity 导入 / 运行验收 | 未执行 |

编译器使用的工程响应文件生成于 2026-09-19T12:12:08Z；本次读取其中语言/API 配置，未请求 Editor 重新导入。源码探测的语法诊断不代表已经穷尽后续绑定错误。Core 还依赖 SDK 的 ImplicitUsings；若改走 Unity 直接编译源码，这些 using 也需要处理，不能把 SDK 自动生成文件当作 Unity 现有配置。

最终源集合清单指纹（相对路径 + 每文件 SHA256）：`D55184E459C1D92DE11451557FA65ED3F429EFEF9574333E39A07068060DBB5B`。源码变化后须重新探测，不复用这份结果。

## 复现与证据

在仓库根运行：

```powershell
powershell -NoProfile -File Tools/Test-CoreCompatibility.ps1
```

可通过 `-UnityEditorDirectory` 与 `-DotnetPath` 指定本机工具位置。脚本从 ProjectVersion.txt 选择固定版本，核对工程引用指向同一版本；所有输出限制在项目 .utmp 内，不升级工具、不修改正式三项目配置。

证据位于被忽略的 `.utmp/cardchain-session/compatibility/`：

- `report.json`：实际工具版本、参数来源、命令、源集合指纹和退出码。
- `source-manifest.json`：每份运行源码的相对路径及 SHA256。
- `unity-source.rsp` / `unity-source.log`：原始源集合按 Unity C# 9/BCL 配置的真实诊断。
- `netstandard-probe/` / `netstandard-build.log`：SDK 用 Compile 引用同一批源文件，启用现有语言/implicit using，单独检验 netstandard2.1 API 边界。

脚本返回成功表示两个编译探测已执行并写出报告，**不表示两个编译通过**；具体结果必须读取 UnitySourceExit / CandidateExit。工具或引用缺失则脚本失败，不能算预检完成。

## 后续单一源码接入方案

保留 `CardChainCore/src/Unomata.Core/` 为唯一开发源，后续由同一源集合生成 Unity 消费的 DLL。tests/console 继续使用 .NET 8，不进入 Unity；Unity 端不建立第二份人工维护的 C#。

建议下一份 Core 接入 change 包含：

1. 在独立 Core 构建中增加经过验证的 Unity 库目标，处理当前已定位的 Enum.GetValues 泛型 API 差异，并重跑完整 Core 测试。正式目标框架的变更需要在该 change 更新规格。
2. 用可重复构建与源指纹确认 net8.0 和 Unity 库来自相同代码，登记生成物、版本与导入方式；不通过复制后各自编辑维持两套规则。
3. 通过 Unity Editor/MCP 实际导入该生成库，验证程序集解析、公开 API、一次完整会话及事件清理。DLL 构建成功不能替代此项。
4. 根据随后确认的目标平台执行真实构建/运行验证；当前未重新确认目标平台，不预先宣称 IL2CPP 或具体平台兼容。

直接源码迁入需另处理 C# 9 语言限制与 using；本项目当前优先考虑同源 DLL 路径，避免为迁入复制和维护两套源文件。

## 当前边界

本轮没有修改 Unity Assets、Packages 或 ProjectSettings，没有新增运行时 NuGet 包。可玩的 Unity 骇入 UI、F 输入、防误触、目标关联、回复库存、HP/SyncRate 惩罚及 H 持续时间仍待后续实现；Core 会话与 Console 的完成不代表这些功能已经接通。
