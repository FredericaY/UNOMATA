# 03 号货运廊

[云海高空转运站](README.md)的首轮工业物流试景。观察象牙白重载门、背景云层和深色设备怎样衬托机甲、接牌方向和目标连线。当前是独立测试场景，机甲沿用静止的 Defender，尚无物流模拟、敌人主动攻击、跌落重生或关卡出口逻辑。

另有[独立战斗实验场](../DefenderRound.md)用于验证机甲主动换位、玩家走位与胜负重试。两处场地均不拼入正式关卡。

## 直接试玩

1. 在 Unity 2022.3.62f3 中打开 [Freight03.unity](../../Assets/_Project/Scenes/Sandbox/Freight03.unity)，按 Play。无需重新导入模型或运行建模脚本。
2. 在出生点右键瞄准中央机甲，按 F 启动骇入，再按数字键。保持右键时可左键射击。沿地板穿过门洞，转身查看明暗面。场景西侧有低栏，跳出平台后可停止再重新运行。
3. 向右绕到高柜后，观察遮挡与已建立的连接，再移出来开枪。按 Esc 暂停。退出 Play 后场景恢复原状。原 [SampleScene](../../Assets/_Project/Scenes/SampleScene.unity) 继续用作回归基线。

## 游戏相机实拍

2026-12-29，Unity 2022.3.62f3 Editor、URP 14.0.12，1920 × 1080。下图是第二轮 Play Mode 的越肩画面，使用游戏内角色、机甲、方向箭头和连线。可对照[进入货运廊](Freight03-Arrival.png)、[瞄准](Freight03-Aim.png)与[退至高柜后](Freight03-Cover.png)。

![首张牌接入后的越肩画面](Freight03-Linked.png)

第一轮的远塔正面暴露了设备柜铭牌，左侧柜体遮挡墙标。第二轮调整了远塔外形、设备位置和雨棚，加入车道线。当前云海使用程序化天空和距离雾，远塔复用现有网格，远处没有可通行区域。右侧暗墙与雨棚仍是简化构造。

2026-12-29，用户试玩后评价“还不错”。首批五件模型与试景已[归档](../../openspec/changes/archive/2026-12-29-prototype-freight-transfer-kit/tasks.md)，复用与遮挡要求见[主规格](../../openspec/specs/freight-transfer-kit/spec.md)。门框和掩体的具体尺寸仍可随战斗测试调整。

## Blender 源稿

![五件模型的 Blender 总览](Freight03-Blender.png)

在 Blender 中用 File → Open 打开 [Freight03.blend](../../ArtSource/Freight03/Freight03.blend)。右上角的 Outliner 有五组模型。选中零件后按小键盘句点聚焦，按 Tab 进入或退出编辑模式，按 F12 查看总览渲染。建议先另存练习副本。

| 集合 | 用途 | 宽 × 高 × 深，单位米 |
|---|---|---|
| [FreightGate](../../Assets/_Project/Prefabs/Freight03/FreightGate.prefab) | 重载门框、接驳灯、锁止齿 | 8 × 6 × 1.45 |
| [DeckPlate](../../Assets/_Project/Prefabs/Freight03/DeckPlate.prefab) | 石墨色错缝地板，4 米网格 | 4 × 0.205 × 4 |
| [BayWall03](../../Assets/_Project/Prefabs/Freight03/BayWall03.prefab) | 03 分区墙，背面可作暗墙 | 4 × 6 × 0.826 |
| [CargoStop](../../Assets/_Project/Prefabs/Freight03/CargoStop.prefab) | 低货物限位器，带叉槽和防撞端盖 | 2.80 × 1.041 × 0.943 |
| [RelayCabinet](../../Assets/_Project/Prefabs/Freight03/RelayCabinet.prefab) | 高压设备柜，带散热格栅和状态灯 | 1.587 × 2.263 × 1.251 |

源稿以米为单位，正面朝 Blender −Y。每个集合的 `base` 保存装配原点。地板上表面为零，其余以底面为零。源稿保留零件，导出时每组并为一件，正面朝 Unity −Z。保留五个集合的名称、原点、顶层网格、UV 和材质槽名。Unity 使用共享 URP 材质，Blender 灯光与材质预览不会覆盖游戏内的灯光和材质。

## 重新导出

已安装的 Steam 版 Blender 5.3.1 自带 Python 与 FBX 导出功能，无需插件。以下 PowerShell 命令在仓库根目录使用。先向新临时目录输出，避免覆盖手改的源稿。

```powershell
$install = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 365670').InstallLocation
$blender = Join-Path $install 'blender.exe'
$output = Join-Path '.utmp/freight03' ([guid]::NewGuid().ToString('N'))
& $blender -b --factory-startup ArtSource/Freight03/Freight03.blend --python-exit-code 1 -P Tools/Freight03/export.py -- $output
```

[export.py](../../Tools/Freight03/export.py) 读取现有源稿，只在后台进程中合并导出副本。若要从参数重建初版，可单独运行 [build.py](../../Tools/Freight03/build.py)。它会新建源稿并调用同一导出器，手工编辑不会自动回写到生成脚本。

```powershell
$output = Join-Path '.utmp/freight03' ([guid]::NewGuid().ToString('N'))
& $blender -b --factory-startup --python-exit-code 1 -P Tools/Freight03/build.py -- $output
```

核对后仅更新 `Assets/_Project/Models/Freight03/` 中同名 FBX，保留现有 .meta。若修改边界、分组或材质名，先核对 [Freight03Setup.cs](../../Assets/_Project/Editor/Validation/Freight03Setup.cs) 中的尺寸、碰撞与映射。菜单 `UNOMATA/Freight 03/Rebuild shared materials and prefabs` 会重建专用材质和 Prefab，手改前先保留副本。创建试景菜单仅供从原场景生成新副本，已有试景无需运行。

## 编辑器复验

- 在打开试景的 Edit Mode 调用 `Unomata.EditorValidation.Freight03Setup.Audit()`。检查材质与几何、模型落点、地板接缝、门洞、掩体碰撞和单目标连线引用。
- 在全新 Play Mode 中调用 `Unomata.EditorValidation.Freight03Run.Start()`。专用验证会接管本次游戏输入，移动角色并射击，勿与人工试玩同时操作。等 `Freight03Run.Status` 结束，再退出 Play。原始游戏相机画面保存在 `.utmp/freight03/captures/`，详见 [Freight03Run.cs](../../Assets/_Project/Editor/Validation/Freight03Run.cs)。

### 本轮结果

- Blender 重开源稿后共五个集合、323 个网格零件。源稿重导和脚本重建各得到五个 FBX，与首次导出的顶点坐标（取五位小数）、材质槽名、三角面数量一致。后台保存时用户目录缩略图及扩展缓存写入受限，源稿、导出与渲染文件均已核查。
- 第二轮场景重载后，59 块地板含顶棚、2 道门框、20 面墙、12 个低限位器、2 个高柜。54 个接缝采样点、两处门洞胶囊检测、门柱与高低件射线、机甲和连线引用均通过。独立预览副本分别去掉碰撞、材质和网格，校验均按预期报出相应缺项。
- 两轮都用临时键鼠设备回放右键、F、首张牌、前进射击和穿门。第二轮机甲生命值从 100 降至 97。验证脚本移至高柜后，检测到实体遮挡，同一骇入会话保持，再开枪生命值不再下降。随后从第一道门前跑至 Z = 18.30 米。此次未验证完整战斗、全程手动绕行或独立 Player。
- 首轮组装时曾访问已销毁的靶场对象，已调整清理顺序并重新生成、保存和重开。脚本重载期间的 MCP 连接警告在重连后复查，最终退出 Play Mode 后 Console 无错误与警告。未改 SampleScene、Build Settings 或游戏规则。
