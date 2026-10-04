# 骇入联动与全局暂停实施记录

> 2026-10-04，change：[unity-hacking-loop](../openspec/changes/archive/2026-10-04-unity-hacking-loop/proposal.md)。用户已确认原功能及追加目标连线验收通过，**47/47项完成**，十份主规格已同步并归档。任务见[归档清单](../openspec/changes/archive/2026-10-04-unity-hacking-loop/tasks.md)。下文保留各阶段的原始结果和当时待验收状态，最终结论见文末。

## 追加目标连线（2026-10-04）

用户对原功能的整体认可已记录，9.3/9.5据用户验收确认收口；下方本机自动测试的90–96fps等原始结果仍保留，不补写用户未提供的帧率测量明细。

HackingTargetLinkView已接入原HackingPanel Prefab与SampleScene，Prefab GUID保持。它只读取活动会话TargetId，按显式的敌人/躯干Collider绑定显示青色细线和小端点圈；终点使用面板真实惯性位置的左侧边缘。仅活动会话显示，转头/松瞄准不换目标，目标背后暂时隐藏，结束/死亡/注销/隐藏清除，暂停保持几何并进入模糊背景。两份预置LineRenderer复用原HologramPanel材质，无运行时对象/材质生成、碰撞体或输入拦截。参数集中在Settings/Hacking/TargetLink.asset，当前线宽1.8px、端点半径6px。

本次真实InputSystem/F启动专项**43项通过**，涵盖移动目标、跟随面板惯性、原身份保持、另一敌人新会话、暂停、背后/返回、遮挡、800×900和1680×720、三次启停、隐藏恢复、死亡/注销/重注册和结果界面无残留；本次实测58.3522fps，源配置未写回，清理成功。证据为`.utmp/hacking-loop/link-60.json`及captures/target-link系列截图，Console零错误/警告。最初Editor接线工具使用`??`处理原生LineRenderer的Unity假空值导致创建失败，已改用Unity空值判断，保存重载成功；该失败不涉及玩法规则。Core、输入与H结算未修改。

## 本次基线

- 起点包含前一Core接入和本次规划的未提交修改，已在忽略目录 `.utmp/hacking-loop/baseline/` 保存Git状态、跟踪差异与65份变更文件SHA256清单；不覆盖原工作。
- Core SDK 8.0.425 双目标构建零错误/警告；333项测试通过、零跳过，TRX及构建日志保存在本次基线目录。
- Console五模式/默认与all/非法参数/编译后宿主共10组通过；发布DLL只读校验通过，MVID与前次已发布产物一致。本次未修改或重新发布Core。
- Unity MCP原生客户端启动失败后通过标准 HTTP MCP 会话恢复；最初只有 SINK，之后两个编辑器均已注册。本任务每次操作都绑定 UNOMATA 并复核工程根目录，未向 SINK 发出编辑操作。

## 实施过程（阶段记录）

MCP后续已同时连接UNOMATA与SINK，本任务固定到UNOMATA@6f24a1574a1a1ae5并确认工程路径、2022.3.62f3和SampleScene。开始Unity验证前场景未修改，Console零错误/警告；timeScale=1、AudioListener.pause=false、runInBackground=false，使用HighFidelity管线/质量档2。

暂停、时钟、H期限和正式 Core 宿主均已由 Unity 实际编译。最新 HackingFoundationValidation **49项**、HackingHostValidation **174项**通过，覆盖原因叠加、帧间恢复零时间、旧上下文/版本、八份公开 Core 回放、输入仲裁、死局截止点、监听器异常不重试、回调中 teardown、10/12/15→H1.2/溢出3。8条非法期限警告、2次注入的监听器异常和1条非法配置警告均有预期记录；不是正式场景运行错误。证据在`.utmp/hacking-loop/foundation.json`和`host-domain.json`。

本次实施前基线：ShootingDomainValidation **81项**、ShootingPhysicsValidation **9项**、EnemyPresentationDomainValidation **25项**通过。ShootingRuntimeValidation 完整场景 **28项**、116发/2次死亡，目标60fps、实测56.7879fps；AimInputSceneValidation **17项**、627份有效布料/最终姿态样本；EnemyPresentationRuntimeValidation **66项**通过。完整证据保存在`.utmp/hacking-loop/baseline/`，旧报告已备份并恢复，不能当作新功能完成后的回归。

输入资产已加入 F、顶部1–5和独立Esc动作，保留原GUID。项目内建立世界空间面板、前景UI/TMP材质、暂停Overlay/模糊Shader和配置，三个质量档 Renderer 均接入模糊Feature；SampleScene已保存，三个正式目标从H=0开始，原玩家/敌人Prefab GUID保持。新Shader实际编译支持且无诊断。首次Play确认宿主/面板接线有效、自动暂停生效、背景捕获1次、Console零错误/警告；真实输入、模糊内容与手感仍待下面的集成验证，不能据接线成功宣称完成视觉验收。

## 真实场景集成（2026-10-04）

HackingRuntimeValidation在正式SampleScene通过InputSystem虚拟键鼠事件驱动现有PlayerInput回调，临时配置/设备/控制方案均在结束后恢复；不是直接修改HackModel造结果。最新完整运行 **172项通过**，Console零错误/警告，覆盖3/4/5位置键、长按、F与数字冲突、七份公开Core回放、10/12/15→H1.2/溢出3、真实射击伤害、10秒效果自然到期、同值续期/低值/零值及多目标期限、视图隐藏、三次宿主启停与非默认引擎原值恢复。独立物理验证 **13项通过**，覆盖25m表面边界、相机偏移/内部起点、最近墙体、自身/Trigger、饱和查询及枪口遮挡与骇入射线隔离。

8秒配置会话和3秒效果在按Esc的实际帧进入暂停后，记录剩余 **7.885734s / 2.9274528s**；等待 **20.0052秒墙上时间、1114个后台帧**后，两者完全不变。位置/竖速/相机/面板、刚体、声音采样4096、3个粒子系统、死亡动画与角色/布料顶点均保持，顶点最大漂移0。恢复无墙上时间追赶，持住F/数字/Fire不触发，释放重按有效；死亡动作接续后隐藏。该记录的Focus/Pause是显式生命周期注入，**不冒充用户真实切窗验收**。

修正记录：第一轮验收脚本错误地在人物根部寻找脚步AudioBridge（实际在独立Audio对象）；第二轮过早在死亡动作恢复2.2秒时要求隐藏，改为按既有动作长度等待4.2秒。二者为测试假设错误，失败报告保存在runtime-60-attempt1/2.json。实际截图发现模糊两轴分别使用全尺寸/降采样尺寸导致方向不均和条纹，已改为先降采样再等尺寸双轴9采样模糊，重新截图确认牌面和场景一起柔化且提示清晰。窄窗口辅助文字已加最小屏幕字号。

## 视觉、性能与当时验收边界

最终审查补获期限重入缺陷：在某目标的到期通知中释放GameplayRuntime，原防重入门控会丢弃清理，使另一未到期H残留。已用新增用例实际复现，改为遍历后处理暂存的上下文释放请求；基础验证增至 **50项通过**，宿主174/伤害81/敌人领域25再次通过。失败与修复证据为foundation-reentrant-release-red.json和最新foundation.json。

运行轨迹覆盖1280×720（16:9）、1280×800（16:10）、1680×720（21:9）、800×900窄窗，以及±180°、快速转向、俯仰、移动、遮挡和三个质量档暂停/尺寸变化。每个帧率档含621项检查；资源检查确认重复暂停/改尺寸后仅有一份所属背景RT。实际截图在忽略目录captures中。用户对最终空间感/操作/视听恢复的认可仍待取得。

30fps档显示HUD时实测29.8306fps；120fps档实测89.8346fps（关闭HUD为90.3176fps），因此**实际120fps验收尚未满足**。记录了Editor整体主线程/GC和GPU采样，不将包含Editor、输入注入与测试驱动的分配归因于HUD。CPU均值示例：30fps开/关HUD为12.4011/12.3371ms，120fps为10.3042/10.4676ms；GPU为单帧采样，非稳定平均或Player性能结论。最终三档结果与边界以visual-30/60/120.json为准。

补测：60fps档最新显示HUD为57.7295fps；临时Performant档的120目标复验为95.7475fps，仍未达到实际120。已恢复原High Fidelity档；两份120结果分别存为visual-120-highfidelity.json和visual-120-performant.json，不能把当前主报告的passed（几何/资源断言通过）解读成目标帧率已达成。

## 最终回归与阻塞处理记录

- 当前Core双目标build零错误/警告、333测试通过且零跳过；发布库VerifyOnly保持原MVID/SHA，未修改Core或重新发布DLL。
- 新增真实输入边界最终 **29项通过**：不同事件时间戳唯一最早、Esc同帧优先/长按、真实TimeUp、移开准星/松瞄准保持原局、目标注销保留溢出且UI报告未应用H、原射击冷却/上下文冻结，以及恢复第一有效帧的新选牌/Jump/Look/Fire。
- 受影响旧玩法最终复验：InputBaselineValidation **234项/29种故障配置**，输入/移动/跳跃/布料 **17项**且628份样本均有效；射击/音频 **28项**、128发/2次死亡、实测51.7281fps（满足该旧检查的目标60±15%门槛，不写成实际60）；敌人表现 **66项**。最终枪口误差0.000008433°、握把位置误差0.00007882m、角误差0°，当帧/方向错误均0。旧回归在隔离的无GameplayRuntime模式保持原失焦停止契约，新暂停保留语义由Normal174/Unscaled175及边界29项集成覆盖。全部清理成功，报告在final/。
- 两个旧验收假设已修正：原“六动作”断言更新到十二Player动作及独立Pause；旧输入测试会改变相机轨道，顺序跑射击时未对准靶。编排器现保存/恢复轨道与Look，原失败报告保留在regressions-attempt1/2.json，最终regressions.json通过。
- 最终串行回归曾有一次侧向奔跑速度断言失败，原报告未记录当时输入/碰撞细节，无法确定其根因。新增诊断且改为等待落盘结果（避免运行中反复编译状态查询代码）后，同一速度门槛复验通过：5.334996m/s、aim=false、sprint=true、方向允许、碰撞仅Below。失败单列为regressions-final-sprint-failure.json，没有降低速度阈值或把旧失败删除。
- 正常独立Play/Stop、三次启停及暂停中销毁已验证；销毁恢复非默认时间0.65/布料0.45及原音频值，撤销上下文且释放RT，不重建GameApp。退出后timeScale=1、AudioListener.pause=false、runInBackground=false。
- **热重载缺陷与修复**：直接Play内重载曾使MagicaCloth2管理器未初始化，并报告Persistent/MeshDataArray/TransformAccessArray泄漏。用户于2026-10-04明确要求在本change补项目兼容、保留验收要求，已新增Editor包装和任务9.7。固定2.18.1版本/签名检查、原生释放/重建、PlayerLoop重注册及原引擎值恢复已实现。连续三次重载（含真实脚本编译、0.7时间/0.4布料/原音频暂停true）均恢复有效布料且循环仍为8节点，Console无错误/泄漏；随后120帧中120次有效布料、最终姿态和AfterLateUpdate，重复回调0。证据为reload-fixed-cycle1/2/3、nondefault-reload-after和reload-sample.json。
- 实際注入临时编译错误后，兼容层在没有发生重载时停止Play并恢复timeScale=1、AudioListener.pause=false、runInBackground=false，仅有预期的编译错误与明确恢复诊断。临时脚本和meta已通过Unity专用资产工具删除，重新编译后Console清零；证据为expected-compile-failure-state/console和compile-probe-removed.json。供应商源码/包版本未修改。
- 补测Unscaled模式发现其忽略供应商全局时间缩放，20秒暂停出现顶点漂移0.0833045；项目暂停桥已改为显式场景布料引用、逐实例局部时间及写入冻结，并保存/恢复原值，异步构建完成时即时接管，恢复等待零时间帧之后。修正后独立完整复验：**Normal 174项、Unscaled 175项通过**，最大顶点漂移均为0，局部时间及原写入禁用标志也正确恢复。Normal暂停20.0064秒/937帧，剩余7.86116028s/2.9123428s不变；Unscaled暂停20.0160秒/904帧，剩余7.784351s/2.8307021s不变。旧失败保留为unscaled-pause-before-fix.json，新证据为final/normal.json、final/unscaled.json；测试中实际总帧率约46.81/43.99，不当作实际60fps验收。
- 恢复输入增加准确帧探针：原绑定在零时间恢复帧仍保持退订，确实丢失下一有效帧的新输入（resume-first-eligible-red.json，恢复帧418/观察帧421，chain仍为0）。修正后在零时间帧重绑但继续门控回调，选牌/跳跃/鼠标/开火的新输入均在第一有效帧生效。探针明确等待ResumePending被消费；另修正冷却检查以区别零时间恢复帧保留原期限与后续正常到期推进，不要求已过期截止值永久不变。
- 最新输入边界 **29项通过**（final/edges.json），恢复帧253，观察帧256已接1张；四类新输入及零时间帧的原冷却均通过。场景重载审计随布料引用扩展至 **65项通过**。
- 材质所有权终检发现5份PauseBlur材质中有2份早期无所有者临时材质；URP基类没有OnDisable释放入口，项目Feature已补上禁用/重载时Dispose。旧残留只按核对后的实例ID、独立Shader、HideAndDontSave及无持有者条件清理一次；后续重载数量另行实测，不将手动清理当成生命周期通过。
- 最终复验确认：后续两次热重载仍只有3份PauseBlur材质，分别由三个RendererFeature持有，暂停后实际捕获480×270背景；停止Play后RT为0、材质3、timeScale=1、AudioListener.pause=false、runInBackground=false、High Fidelity档2、场景干净，Console零错误/警告。最后一次热重载还恢复了局部布料时间0.3及原写入禁用true；9份场景/输入/配置/Prefab文件hash前后相同。证据为final/editor-cleanup.json、final/console.json、final/capture-after-reload.json、final/materials-after-reload.json、nondefault-local-reload-after.json和final/reload-assets-after.json。
- 文件审计：39份受保护的前一Core交付文件hash全部保持；新增资产meta配对完整，运行时不依赖Editor/Sandbox，供应商/Packages/ProjectSettings/rules未变。OpenSpec严格检查22/22，项目文档链接检查零阻塞。普通diff-check仅报Unity新序列化空字段尾随空格，保留Editor输出；忽略该自动格式后通过，不手改YAML。

## 试玩入口

打开SampleScene并Play：右键瞄准存活机甲，准星对准25m内目标时按F；顶部1–3选择对应位置，启动0.25秒后新按F弃牌。鼠标继续瞄准射击；Esc暂停/继续，切窗自动暂停，回来继续同一局。需要观察右侧面板的微小滞后、牌面可读性及暂停模糊/声音恢复。4/5张验证配置在Settings/Hacking，正式默认仍是3张。

## 最终用户验收与归档（2026-10-04）

用户在原功能验收后追加目标连线，现再次明确“验收通过了，请打勾归档，同步文档并进行git提交”。据此完成11.4的新增视觉确认；47/47项任务收口，十份delta已合并正式规格，归档至`openspec/changes/archive/2026-10-04-unity-hacking-loop/`。

本次归档没有改动玩法或重跑既有游戏矩阵；以上自动运行证据与用户最终确认分别保留。特别是本机120fps目标实测90–96fps的限制仍有效，用户确认不等于新增一份实际120fps测量。原失败及修复过程不删除。

归档同步新增global-pause、hacking-session-host和hacking-ui，更新另七份能力，保留未涉及的原场景。共享设计、接口、架构、依赖、阶段、TODO、索引及双语README同步。资源/惩罚、AI/波次、完整重开、手柄及Player/IL2CPP不在本次交付内；下一份计划是unity-arena-combat-loop。Git按用户授权提交，前置Core接入与本次骇入分别成提交，不推送远端。

归档后逐项复核十份delta与主规格一致；严格OpenSpec检查24/24通过，19份文档的本地文件链接零阻塞。47/47勾选、39份前置Core交付文件hash保持、meta配对及范围检查通过；原历史归档未改写，日志/截图/缓存不入库。
