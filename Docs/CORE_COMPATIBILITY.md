# Core 兼容性与 Unity 接入

## 2026-09-20 同源 DLL 接入验收

[integrate-cardchain-core-unity](../openspec/changes/archive/2026-09-20-integrate-cardchain-core-unity/proposal.md) 的技术接入已实现并通过当前 Unity 2022.3.62f3 编辑器验收。运行源码仍唯一位于 `CardChainCore/src/Unomata.Core/`，同一项目生成 net8.0 与 netstandard2.1；tests/console 继续 net8.0。正式 HackSystem/Linking、F/数字键、骇入 UI、目标 H 时长和资源系统仍未接入。

| 验证 | 2026-09-20 当次结果 |
|---|---|
| SDK 8.0.425 构建 | 三项目成功，Core 两种目标均生成，零错误/警告 |
| 完整 .NET 测试 | 333/333 通过，零跳过；包含新增 15 项 fixture/回放/失败边界测试 |
| Console | 五种模式、默认/all、非法参数及编译后宿主故障/重放共 10 组通过 |
| 发布工具 | 16 组通过；过期、缺失、损坏、错误框架、重复库、缺 SDK/构建失败不覆盖已发布组合 |
| 双目标 API | 105 个公开类型/成员条目一致；Unity 库仅引用 netstandard |
| Unity 导入/重导入 | 真实加载的 MVID 与清单一致，重导入后 GUID 不变，验证代码仅在 Editor 程序集 |
| Unity Edit Mode | 8 个会话场景与契约检查共 127 个断言通过 |
| Unity Play Mode | 两个独立周期及实际脚本重载后的重跑，每次 8 场景、106 个断言通过 |
| 生命周期 | 主动取消、退出 Play、Domain Reload 均解除会话/更新订阅并恢复后台运行设置；重载后没有自动恢复旧会话 |
| SampleScene 回归 | 射击 28 项、110 发/2 次死亡，实测约 60fps；输入/跳跃/布料 17 项通过 |
| 最终 Editor | SampleScene、非 Play、isDirty=false；Console 零错误/警告；正式 Scene/Prefab、供应商、Packages/ProjectSettings 无修改 |
| 当前编译预检 | 同源 netstandard2.1 候选构建退出 0；直接 C#9 源码探测仍退出 1（未采用该路线） |
| 独立 Player / IL2CPP | 未执行；目标发行平台/后端仍待明确，不由 Any Platform 导入标记推断兼容 |

生成资产：`Assets/_Project/Plugins/Unomata.Core/Unomata.Core.dll` 与同目录 `CoreBuildManifest.json`，17,408 字节 DLL，按普通 Git 与 meta 成套跟踪。无 Core 源码副本、PDB、测试宿主或 bin/obj 进入 Assets。

- DLL SHA256：`97CDEF33CFD9376CBE82B74327839D4FD3F916E548AF62BCA96889980E03DE67`
- 模块 MVID：`d156f882-b62c-4e1a-a4f1-d223fbfa4d9a`
- DLL GUID：`b78622341cade314f96b952d925194b9`
- 源码/构建输入指纹：`D081A7AED6D2EA9197074EE8464B9F56CAE3A5EF681ECB3D3E2BBD6076CF4F80`

发布清单包含仓库相对路径、内容哈希、TFM、SDK/构建配置及程序集信息，不保存机器路径。构建只暂存，Editor 显式导入前调用同一只读校验；加载后再核对模块标识。源码或构建输入变化后必须重新发布，不能把已有 DLL 当作最新源码。

操作入口见 [开发环境](DEVELOPMENT_SETUP.md)。新工具使用现有 PowerShell 7.2+（本轮 7.6.5），未安装/升级引擎、包或 SDK。

### 诊断与证据边界

初次 Play 验证在编辑器未聚焦且 runInBackground=false 时停在 frame=1，已明确取消，不计为通过；验证宿主现临时开启后台运行，所有结束路径恢复原值。新增 Editor 验证代码的编译问题已修复后重新导入并运行。重导入曾重现依赖文档已登记的 3 条 QFramework CS0618 警告，供应商源码未变；最终回归 Console 无错误/警告，不宣称消除了供应商的弃用 API。

本次证据位于忽略目录 `.utmp/core-unity/`：baseline、final-build.log、final.trx、console/、publishing-final/checks.json、api-parity.json、edit-final.json、play-complete-1/2.json、play-after-reload.json、play-cancel/reload/exit.json、scene-shooting.json、scene-input.json、final-unity-audit.json、final-console.json 与 compatibility/report.json。旧射击/输入验证器输出先备份，本次结果另存后恢复旧文件；未改写历史验收。

---

## 历史预检（2026-09-19，下文保留原记录）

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
