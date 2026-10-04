## 1. 当次基线与环境

- [x] 1.1 保存工作区起点并保留已有 TODO 路线修改，实际运行当前 Core build/test/Console，记录退出码、当次测试数与失败；核对只有本 change 的后续差异进入交付。
- [x] 1.2 发现 Unity MCP、核对目标工程/2022.3.62f3、编译导入和非 Play 状态，读取基线 Console、SampleScene 与 Enter Play Mode 设置；记录证据，不将本次 Editor 验收扩大为 Player/IL2CPP。

## 2. 同源双目标构建

- [x] 2.1 调整 Directory.Build.props 与 Core csproj，使 Core 默认构建 net8.0/netstandard2.1、tests/console 仍 net8.0；检查评估属性、项目数量和两种真实产物，确认没有单目标覆盖双目标或重复共享选项。
- [x] 2.2 修复 OptionGenerator 已定位的泛型 Enum.GetValues 兼容问题及实际构建诊断；通过两目标零警告构建、牌池/权重/去重/固定输入回归与公开 API/引用清单对照，确认无规则变化、无新增运行时依赖。

## 3. 暂存发布与只读校验

- [x] 3.1 实现 Tools/Build-CoreForUnity.ps1 的显式 Release/netstandard2.1 暂存流程及来源清单；验证源码/有效构建输入指纹、TFM、工具版本、程序集/MVID 与 DLL 哈希正确，构建前后输入一致，默认不写 Assets。
- [x] 3.2 实现 -VerifyOnly 对已发布组合的新鲜度/完整性检查；通过文件内容与时间戳前后对照验证此模式只读，识别缺失、源文件增删改、构建配置变化、清单/DLL 不符和错误框架，给出明确非零退出与原因。
- [x] 3.3 在 .utmp 隔离副本中执行构建失败/缺 SDK、旧暂存残留、错误 TFM、损坏 DLL、缺清单与构建输入变化的失败用例；记录非成功结果，并验证失败前后正式发布资产未被覆盖、旧产物未冒充本次成功。

## 4. 公开 API 验证数据

- [x] 4.1 制作 Tools/CoreUnityFixtures 的单源配置、随机请求/返回值记录、Tick/索引脚本与独立期望值；在 .NET 测试中实际驱动公开 API 验证三种结束、死局、刚满档/溢出与满档后特殊牌，包含 10/12/15→H1.2/溢出3，记录不足或输入失配不得生成通过结果。
- [x] 4.2 为随机输入回放、脚本耗尽/范围错误/步数上限和默认构造入口增加定向验证；确认 fixture 可重放、原 Console seed 契约保持，Core 未新增 Unity internals 授权，验证代码不复制规则。

## 5. Unity 导入与消费入口

- [x] 5.1 先加入不引用 Core 类型的 Editor 导入/校验工具，通过 Unity 编译；验证它只在有效编辑器状态接受已经校验的暂存组合，重复库或错误框架明确拒绝，导入失败有可恢复的旧 DLL/清单组合。
- [x] 5.2 经 Editor/AssetDatabase 导入 Assets/_Project/Plugins/Unomata.Core 的 DLL、来源清单及 meta，设置并保存托管 Any CPU、Editor/Any Platform、Auto Reference 与引用校验；等待导入/重载结束后核对当前加载 MVID、哈希、TFM 和公开 API 解析。
- [x] 5.3 导入成功后加入 Editor 隔离的类型化验证宿主与 Run/Status/Cancel 入口；通过程序集/依赖检查和显式调用确认它只消费公开 API，不调用 GameApp、不保存 Scene/Prefab 组件、不随正式游戏启动自动执行。
- [x] 5.4 实际重新发布同源库并重载，核对 GUID 和成套清单保持一致、已加载模块与发布版本一致、无重复 Core 类型；记录 DLL 大小/跟踪清单，确认 tests/console、日志和临时产物未进入 Assets 或 Git。

## 6. Unity 真实会话与生命周期

- [x] 6.1 在 Edit Mode 执行公开 API、返回数据隔离、正式事件顺序、监听器异常/写重入和结束后幂等验证；核对真实状态/通知与独立期望，已提交异常不重试输入，报告只有断言及清理完成后才 passed。
- [x] 6.2 在 Play Mode 跨实际编辑器帧驱动三种结束、死局退出及满档/溢出脚本；保存实际牌值、事件与结果，确认时间来自显式 Tick、死局由回调返回后的宿主操作结束，不能只记录请求启动成功。
- [x] 6.3 完成至少两个独立 Play/Stop 周期，覆盖正常完成、中途 Cancel/退出和脚本重载；验证更新/事件订阅成对清理、旧 Tick 不再运行、重跑无重复回调，清理不访问惰性业务入口。
- [x] 6.4 未启动验证时实际运行 SampleScene 的移动/瞄准/射击/敌人受击短回归；比较基线 Console 与场景差异，确认无自动会话、测试扣血、新业务输入、本次新增错误或未处理警告，正式 Scene/Prefab 保持未修改。

## 7. 综合验收与文档收口

- [x] 7.1 对最终源码/构建输入实际运行完整 Core build/test、既有 Console 集成检查和发布库只读核对；确认两目标零警告、测试零失败零跳过、公开 API/依赖未漂移，Unity 证据对应同一已部署指纹，汇总 .utmp/core-unity 报告。
- [x] 7.2 在 CORE_COMPATIBILITY 追加当次接入证据并保留历史失败，同步 ARCHITECTURE、INTERFACE、DEPENDENCIES、DEVELOPMENT_SETUP、TODO、DEVELOPMENT_PLAN、README 双语及必要的 OpenSpec 稳定背景；验证链接、命令、目标框架、资产路径及已实现/未实现边界一致，不改 rules 或历史归档。
- [x] 7.3 核对 proposal/design/两份 delta/tasks 与实际交付，运行严格 OpenSpec 校验、差异格式及 meta/范围检查；全部真实验收满足后同步主规格并按归档流程收口，保留 Player/IL2CPP 未验证边界，Git 提交/推送另按用户授权。

## Acceptance record — 2026-09-20

- 起点：Core build 零警告，318 项测试零失败/跳过，Console 五场景实际完成。保留既有 TODO/阶段计划与本 change 提案改动。
- 最终 SDK：Core 同源 net8.0/netstandard2.1 均构建，tests/console 仍 net8.0；333 项测试（含 15 项新 fixture/失败边界）、10 组 Console 检查通过，公开 API 105 条目相同。
- 发布/导入：16 组工具检查通过；另在真实 Editor 拒绝 net8.0 候选，发布 DLL/清单/meta 哈希不变。17,408 字节库完成导入、重导入和实际重载，GUID/MVID 与清单匹配。
- Unity：Edit Mode 8 场景/127 断言；两个独立 Play 周期及脚本重载后的重跑各 8 场景/106 断言。取消、退出 Play、Domain Reload 均清理订阅/更新入口，恢复后台运行设置；首次因未聚焦停在 frame=1 的尝试已取消，不计通过。
- 正式场景回归：既有 shooting full/60fps 的 28 项检查通过（110 发、2 次死亡）；输入/跳跃/布料 17 项通过。旧输出先备份，本次另存后恢复历史文件；正式场景/Prefab、供应商、Packages/ProjectSettings 无差异。
- 最终状态：SampleScene 非 Play、isDirty=false，Console 零错误/警告；没有自动 Core 会话或验证残留。
- 当前预检：netstandard2.1 候选退出 0，直接 C#9 源码仍因语言限制退出 1；未采用源码迁入，历史失败保留。独立 Player/IL2CPP 未执行。
- 证据在 .utmp/core-unity；公开说明见 Docs/CORE_COMPATIBILITY.md。主规格同步和归档核对见最后任务，Git 提交/推送不包含在本次授权中。
