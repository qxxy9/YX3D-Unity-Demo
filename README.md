# YX3D

第一人称 3D 卡牌 Roguelike。在走廊里走动，遇到敌人切进卡牌战斗，一层层往下打。

![演示](docs/demo.gif)

## 这个项目真正的重心

画面是 Unity 的，但**战斗规则住在 Unity 之外**。

`Assets/Script/Logic/` 下的 27 个文件是纯 C#：没有一行 `using UnityEngine`，没有任何引擎类型。
因此整场战斗可以脱离编辑器运行——

```bash
cd Tools/HeadlessSim && dotnet run
```

**661 条断言，约 6 秒跑完**，包含完整的战斗模拟、地图生成统计、遗物抽取组合。
改完规则不用开 Unity 就能知道有没有打破东西。

配套还有一道**核心层指纹**：`Logic/` 与 `Orchestration/` 的哈希被钉死，
加内容（新卡、新敌人）如果意外动了规则层，验证会直接失败并告诉你是哪一层被污染了。

> 这条约束是项目里最贵的一条，也是最有用的一条：它把"我觉得没改坏"变成了"跑一下就知道"。

## 规模

| 项 | 数量 |
|---|---|
| C# 脚本 | 158 个 / 12,696 行 |
| 卡牌 | 176（88 张 × 升级版） |
| 敌人 | 20 |
| 遭遇 | 29（含精英、双 Boss） |
| 事件 | 9 |
| 遗物 | 18 |
| 自动化断言 | 661 |

## 架构

```
Assets/Script/
├── Logic/            纯 C#：规则、结算、状态、随机数（零引擎依赖，可无头运行）
│   ├── Model/        CardSpec / CardInstance / CombatState / CombatantState
│   ├── Resolve/      CardResolver / EffectExecutor / StatusRuntime
│   ├── Relics/       遗物规格与掉落池
│   └── Events/       EventSink —— 命令向下，事件向上
├── Orchestration/    编排：把规则串成回合、模式、存档
│   ├── CombatManager / CombatMode / GameModeMachine
│   └── Save/         快照与恢复
├── Presentation/     表现：3D 世界、UI、音频
│   ├── GameFlowHost  唯一的 MonoBehaviour 入口
│   ├── NightModeDirector / CombatBeatPlayer / MusicPlayer
│   └── Ui/           35 个视图，全部代码构建（无预制体依赖）
├── Player/           角色：状态机、输入、移动
├── Content/          内容表：卡牌/敌人/遭遇/事件/地图生成
└── Data/             ScriptableObject 定义
```

三条铁律，靠脚本而不是靠自觉：

**① 逻辑层不许碰引擎。** `Logic/` 里出现 `using UnityEngine` 就会被静态检查拦下。
这样"规则"才能在单元测试里被直接驱动，而不需要启动场景。

**② 输入只在一个地方读。** 全项目只有 `PlayerInputReader` 读 `UnityEngine.Input`，
一次性输入（跳/攻击/出牌）走 `TryConsume` 缓冲，状态类不直接读键盘。
动作之间的排斥规则落在转移表里，不散在各个状态类。

**③ 能力层 opt-in。** `Motor` 每帧 `BeginFrame()` 清零 → 状态登记意图 → 帧末 `Apply()` 提交。
没登记就不执行，所以"战斗中禁止移动"是**零代码**，不需要任何 `if`。

## 几个具体的设计选择

**状态转移用「请求 + 安全点」，不是直接切。**
状态机不立即响应输入，而是收到请求后等到本帧的安全点再切换。
否则"攻击中按跳跃"这类输入会在动画和碰撞体半更新时切入，出现一帧的穿模。

**节点立牌用视口坐标，不用世界坐标。**
敌人和地图节点是自绘 unlit billboard（不吃灯光）。黑夜模式要压暗它们时，
如果按世界坐标算会遇到透视畸变——立牌在画面边缘被拉歪。改成视口坐标后，
无论镜头怎么转，牌面朝向和大小都稳定。

**黑夜系统自己 new 一份 VolumeProfile。**
场景里那份是资产，运行时改它会写进磁盘（编辑器里）或污染同一次运行的其他相机，
而且改完不恢复——下次进 Play 就是黑的，还查不出是谁改的。
所以运行时 `CreateInstance` 一份私有 profile，priority 压过场景那份，销毁时一起走。

**存档是"可复现"，不是"可序列化"。**
地图由 `(seed, act)` 决定，因此 `NodeMapGenerator.Build` 必须是纯函数。
跨层的协调（例如两层不会抽到同一件诅咒遗物）也走确定性映射而不是运行状态，
否则单独重建第 2 层就复现不出原图。

## 运行

```
Unity 2022.3 LTS + URP
打开 Assets/Scenes/SampleScene.unity，直接 Play
```

| 操作 | 按键 |
|---|---|
| 移动 / 视角 | WASD / 鼠标 |
| 出牌 | 点卡牌后点目标 |
| 结束回合 | 空格 |
| 牌组 | Tab |
| 暂停菜单 | Esc（音量 / 鼠标灵敏度 / 回主界面） |

## 验证

`Tools/` 下是不进游戏也能跑的三件套：

```bash
bash Tools/verify.sh                    # 全套：静态检查 + 编译 + 661 断言 + 场景一致性
cd Tools/CompileCheck && dotnet build   # 只做编译检查（不启动 Unity）
cd Tools/HeadlessSim && dotnet run      # 只跑战斗模拟
bash Tools/core-fingerprint.sh          # 单独核对核心层有没有被动过
```

`verify.sh` 的六项：静态检查、编译、无头战斗、核心层指纹、场景与设计值一致性、表现层不变量。

最后两项值得一提：它们把"走廊净宽 3.9 m"这类**设计数字**和场景里的实际几何对齐，
玩家碰撞体半径、节点宽度预算、立牌朝向都被钉住了。
换美术或调整场景时如果尺寸变了，验证会失败——而不是等到玩家卡在墙里才发现。

## 素材

见 [ASSETS.md](ASSETS.md)：逐个文件的来源、授权判定与处置。

三条线：**原创代码 / AI 生成图（有生成记录）/ 从外部获取的资源**。
外部资源的具体出处都记在 `ASSETS.md` 里。

仓库不含 `Assets/LeartesStudios/`（Asset Store 付费环境包，约 2 GB），已在 `.gitignore` 排除——
付费资源再分发违反其许可协议。clone 后若需要完整场景请自行从 Asset Store 导入。

## 工程约定（给未来的自己）

- 类名不要占用引擎类型名（`Camera` / `Input` / `Object` / `Random` / `Debug`），
  与 `UnityEngine` 同名会报 CS0104 歧义
- 用到 `Vector3` / `Quaternion` / `Mathf` 的文件，显式写 `using UnityEngine;`，
  不要交给 IDE 自动 import（`System.Numerics.Vector3` 是合法候选，选错会报 CS0029）
- 物理写 `FixedUpdate`，输入与动画写 `Update`
- `Awake` 建对象，`Start` 做初始化，跨脚本依赖不要在 `Awake` 里 `GetComponent`
- **加一个"全局 XX"之前，先把那个 XX 的宿主类读一遍** —— 否则会写出第二套实现，
  不会报错、不会冲突，只会让同一件事发生两次
