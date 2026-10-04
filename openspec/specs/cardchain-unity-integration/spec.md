# cardchain-unity-integration Specification

## Purpose

定义独立接龙 Core 在 Unity 中的技术接入契约，使后续玩法可以消费来自唯一源码的可追溯生成库，并明确库的新鲜度、失败处理、程序集隔离、真实会话与宿主生命周期验收，区分编辑器可用和未来平台构建能力。

## Requirements

### Requirement: Unity 消费可追溯的同源兼容库

Unity 接入产物 SHALL 为唯一 Core 源码生成的 netstandard2.1 托管库，保持现有公开会话 API 和行为。发布清单 SHALL 标识源码/有效构建输入指纹、目标框架、SDK/构建配置、程序集身份、模块标识与 DLL 内容哈希，使用仓库相对路径，不记录机器绝对路径或凭据。受版本控制的 DLL、清单与 Unity meta SHALL 成套对应。

#### Scenario: 首次发布和重新发布
- **WHEN** 当前源码成功生成兼容库并完成导入
- **THEN** SHALL 能从清单核对源码、构建配置及 DLL 的对应关系，首次导入产生有效 meta，后续更新保留 GUID，不出现第二套 Core 类型

#### Scenario: 只有生成物的消费者
- **WHEN** 打开包含成套发布资产的项目且未在本机重新构建 Core
- **THEN** Unity SHALL 能导入该库并解析公开 API，运行时不依赖仓库外 SDK 路径、bin/obj、测试或 Console 文件

### Requirement: 构建与新鲜度校验不得把旧库当作新结果

工具 SHALL 区分暂存构建、只读校验和显式导入。只读校验 SHALL 不修复或覆盖文件；源码或有效构建输入变化、清单缺失、哈希/框架不符、重复库、加载身份不符均 SHALL 明确失败。构建或校验失败 SHALL 不部署旧输出、不改坏已有发布组合，也不得报告本次接入成功。

#### Scenario: 源码或构建输入发生变化
- **WHEN** 源文件增删改、有效项目配置改变或部署 DLL 被替换，未重新完成发布
- **THEN** 校验 SHALL 非成功并指出过期或不一致；单纯存在 DLL 不能算当前版本通过

#### Scenario: 构建失败且残留旧输出
- **WHEN** SDK 缺失或新构建失败，而旧 DLL 仍在暂存/发布目录
- **THEN** SHALL 非成功退出并保留既有发布资产，不把旧 DLL 作为本次成功产物

#### Scenario: 校验只读
- **WHEN** 对缺失或过期发布库执行校验
- **THEN** SHALL 返回诊断而不重建、不导入、不更改资产或配置

### Requirement: 导入后的程序集与验证依赖隔离

当前 Unity 2022.3.62f3 编辑器 SHALL 在导入完成后实际加载目标兼容库，验证公开 API 消费。工程 SHALL 不同时导入 net8.0 版本或 Core 源码副本。验证宿主 SHALL 位于 Editor 隔离范围，正式 Gameplay/生成库不得引用验证代码或测试依赖。导入配置 SHALL 显式保存并经重载核对，不通过升级包或修改正式场景来掩盖引用问题。

#### Scenario: 真实加载与重载
- **WHEN** 导入完成、脚本重新编译并重载后运行验证入口
- **THEN** 已加载程序集的身份/模块标识 SHALL 与所发布清单一致，公开 API 调用成功，无本次新增的解析错误或未处理导入警告

#### Scenario: 错误框架或重复类型
- **WHEN** 候选库目标为 net8.0 或检测到另一份同名库/Core 定义
- **THEN** 发布校验 SHALL 拒绝并定位冲突，不靠删除无关资产继续、不带着重复定义通过验收

### Requirement: Unity 内完整会话由公开 API 真实驱动

验证 SHALL 在 Unity 内通过公开构造、方法、属性和事件运行有限步会话，覆盖 TimeUp、WrongCard、Surrender、死局和满档溢出，使用独立预期值检查结果与事件；不得复制规则、修改内部状态或给 Unity 验证程序集开放 Core internals。随机输入与选牌脚本 SHALL 可复现且有耗尽/失配诊断，不将 .NET 与 Unity 的默认 Random 同 seed 牌序相同作为契约。

#### Scenario: 三种结束和重复调用
- **WHEN** 分别实际触发三种结束，并在终止后再次调用推进/结束方法
- **THEN** 每局 SHALL 只产生一次对应结果，已有收益保持，后续调用不增加轮次或重复事件

#### Scenario: 满档和溢出
- **WHEN** 会话实际到达 BasePot=10、冻结 MaxPot=12、ChainCount=15 并结束
- **THEN** SHALL 得到 H=1.2、OverflowCount=3、满档=true；满档恰一次且刚满档不产生溢出，满档后特殊牌不再扩大奖励上限

#### Scenario: 死局和公开输入脚本
- **WHEN** 真实轮次发出死局事实
- **THEN** 会话 SHALL 继续 Active，宿主在回调返回后显式弃牌；脚本失配、随机数据耗尽或超过步数上限 SHALL 明确失败，不伪造死局或结果

#### Scenario: 数据隔离与监听器异常
- **WHEN** 消费者修改返回牌面副本，或一个监听器抛异常、尝试写重入
- **THEN** SHALL 保持权威状态隔离及既有异常契约，其余通知仍按契约送达；宿主不因已提交后的异常重试出牌或重复结算

### Requirement: 验证宿主生命周期不污染正式玩法

验证会话和订阅 SHALL 由单次验证宿主独占，时间显式传入；正常结束、失败、中途停止、退出 Play Mode 和脚本重载均 SHALL 清理回调及更新入口。验证 SHALL 仅经显式调用运行，不自动启动正式骇入、不创建或销毁 GameApp 业务状态，不留下 Scene/Prefab 引用或持续 Tick。

#### Scenario: Play Mode 两次独立运行
- **WHEN** 实际进入 Play Mode 完成或中断验证后退出，再次进入并重新运行
- **THEN** SHALL 使用新会话和独立输入，旧订阅/旧 Tick 不再回调，事件不叠加，退出后无验证残留

#### Scenario: 失败与脚本重载清理
- **WHEN** 验证抛出预期异常、主动中止或发生脚本重载
- **THEN** SHALL 释放其会话引用、事件及 Editor 更新订阅；之后显式重跑可正常完成，不依赖惰性业务入口完成清理

#### Scenario: 正式场景回归
- **WHEN** 正常进入现有 SampleScene 而未启动隔离验证
- **THEN** SHALL 无自动会话、测试扣血或新业务输入，原移动/瞄准/射击/敌人表现保持，无本次新增错误或未处理警告，场景资产保持未修改

### Requirement: 接入验收报告区分环境与实际执行结果

验收 SHALL 同时具有当次双目标构建、完整 .NET 回归/Console、已部署库一致性以及 Unity 编辑器 Edit/Play Mode 运行证据。报告 SHALL 区分通过、失败、阻塞和未执行，保存实际断言/场景/错误及产物标识。目标平台与 Player 后端未确认前，独立 Player/IL2CPP 验证 SHALL 标为未执行，不作为编辑器验收已通过的推论。

#### Scenario: 只有 SDK 编译或历史测试
- **WHEN** Unity 尚未导入运行，或仅有历史测试结果
- **THEN** SHALL 不把接入任务标为完成，明确缺失证据

#### Scenario: 编辑器接入验收完成
- **WHEN** 当次全部编辑器范围内验收通过
- **THEN** SHALL 标识实际 Unity 版本、发布指纹及结果，仍保留未执行的平台构建边界；UI、目标联动和资源系统不得标为已实现
