## MODIFIED Requirements

### Requirement: Commands 目录与骨架声明

`Assets/_Project/Scripts/Gameplay/Commands/` 目录 SHALL 存在，并包含以下 4 个 Command 类文件（命名空间 `Unomata.Gameplay`，每个文件一公开类，均继承 `AbstractCommand`）：
- `StartHackCommand`：SHALL 路由正式骇入启动意图及目标/上下文值，由骇入领域验证并创建会话，不在命令中复制规则
- `SelectCardCommand`：SHALL 路由带会话/轮次/输入身份的选项索引，由骇入领域校验后消费，不直接由 UI 持有会话
- `HealCommand`：`OnExecute()` 为空实现占位，Phase 4 填充生命回复充能逻辑
- `DamagePlayerCommand`：`OnExecute()` 为空实现占位，B3b 填充调用 `PlayerSystem.TakeDamage`

`AbstractCommand` 内部已持有架构上下文，Command 类 SHALL NOT 手动实现 `GetArchitecture()`（仅 `IController` MonoBehaviour 需要）。

#### Scenario: 所有 Command 类可通过 SendCommand 发出而不抛异常

- **WHEN** 通过 `this.SendCommand<DamagePlayerCommand>()` 等发出保留骨架命令，或以有效参数发出正式 StartHack/SelectCard 意图
- **THEN** QF 链路 SHALL 正常；Heal/DamagePlayer 骨架无副作用，骇入命令按正式会话契约工作；失效/旧上下文意图无副作用且不抛未处理异常
