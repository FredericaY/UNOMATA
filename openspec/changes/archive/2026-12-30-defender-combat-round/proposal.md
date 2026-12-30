## Why

03 号货运廊目前只有静止靶，无法判断玩家在读牌时能否靠走位避险，或一个高柜能否让接牌全程安全。先用一台可主动换位的 Defender 打通玩家生命、胜负和快速重试。

## What Changes

- 从 Freight03 展示场景派生独立战斗实验场。Defender 平时缓行，发现玩家后停步蓄力、锁向直射，丢失视野后快速搜索侧翼。高柜挡弹且不切断骇入。
- 加入玩家血条、受击提示、死亡、击杀胜利与键盘重试。暂停、退出和多次重试均隔离新旧局。
- 后续正式关卡规划重型安保、敏捷猎杀两种普通敌人和一位关底 Boss。此次只交付折中原型，两种分化、Boss 设计、正式地图、波次、回血、同步率与接牌惩罚均在范围外。两份实验场均不拼入正式关卡。

## Capabilities

### New Capabilities

- `defender-combat` 规定主动机甲的感知、移动、蓄力、命中与反馈。
- `combat-round` 规定独立实验场启动、结局、重试、控制权与清理。

### Modified Capabilities

- `player-system` 将受伤命令从占位改成有来源和轮次校验的入口，保留旧无参调用安全性。
- `enemy-presentation` 保留静止基线，区分战斗机甲的行走、奔跑与攻击表现。

## Impact

影响 Unity 游戏组合根、玩家、敌人、骇入与输入生命周期，新增实验场和战斗配置、视听资源、Editor 验证。沿用 Behavior Designer 和现有机甲，保持第三方源、Core、SampleScene、Freight03 和 Build Settings 不变。主要风险是锁定后追踪、贴墙穿透、动画中断预警和旧局回调伤害新角色。
