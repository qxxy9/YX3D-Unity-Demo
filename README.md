# YX3D-Unity-Demo

基于 Unity 的 3D 动作游戏项目，当前重心是**角色状态机**与**卡牌战斗逻辑层**的搭建。

| 项 | 值 |
|---|---|
| Unity | 2022.3 LTS（URP） |
| 渲染管线 | URP（SampleScene 使用 URP-Balanced） |
| 输入 | 旧版 Input（`Input.GetAxisRaw`，未引入 Input System 包） |
| 场景 | `Assets/Scenes/SampleScene.unity` |
| 脚本 | 33 个（`Assets/Script/`） |

## 代码结构

```
Assets/Script/
├── Player/                 角色表现层
│   ├── Player.cs           组件聚合与状态机宿主
│   ├── PlayerStateMachine.cs / PlayerState.cs / StateRequest.cs
│   │                       状态机：转移用「请求 + 安全点」而非直接切换
│   ├── PlayerInputReader.cs 唯一的输入后端（只允许这个文件读 UnityEngine.Input）
│   ├── PlayerMotor.cs      能力层：只提供动词，不自己每帧决策
│   ├── Ground/             地面状态：Idle / Move
│   ├── Attack/             攻击状态
│   └── Combat/             战斗态
├── Logic/                  战斗逻辑层（与表现层解耦）
│   ├── Model/              CardSpec / CardInstance / CombatState / EncounterSpec
│   ├── Resolve/            CardResolver / EffectExecutor
│   ├── Services/           CombatFactory / IDamageService
│   ├── Events/             GameEvents / EventSink（事件向上，命令向下）
│   └── Rng.cs
└── Camera/                 跟随相机
```

两条设计约定贯穿全部代码：

- **输入只在 `PlayerInputReader` 里读一次**，一次性输入（跳/攻击）走 `TryConsume` 缓冲消费，
  状态类不直接读键盘。动作之间的排斥规则落在转移表里，不散在各个状态类中。
- **能力层 opt-in**：`Motor` 每帧 `BeginFrame()` 清零 → 状态登记意图 → 帧末 `Apply()` 提交。
  没登记就不执行，所以"战斗中禁止移动"是零代码，不需要任何 `if` 判断。

## 关于美术素材

仓库**不包含** `Assets/LeartesStudios/`（Abandoned Hospital 环境包，约 2.0 GB / 1041 个文件），
已在 `.gitignore` 中排除，原因：

1. 体积 2 GB，会让仓库远超 GitHub 的推荐上限
2. 这是 Unity Asset Store 的付费资源，再分发违反其许可协议

素材仍在本机该目录下，Unity 打开项目照常使用。
若你 clone 后需要完整场景，请自行从 Asset Store 导入 **Abandoned Hospital** 资源包，
并放到 `Assets/LeartesStudios/` 下。

## 开发状态

进行中。角色状态机已落地（地面 / 空中 / 攻击 / 战斗），战斗逻辑层已完成卡牌结算链路，
两层之间的事件桥接仍在完善。

## 工程约定（给未来的自己）

- 类名不要占用引擎类型名（`Camera` / `Input` / `Object` / `Random` / `Debug`），
  与 `UnityEngine` 同名会报 CS0104 歧义
- 用到 `Vector3` / `Quaternion` / `Mathf` 的文件，显式写 `using UnityEngine;`，
  不要交给 IDE 自动 import（`System.Numerics.Vector3` 是合法候选，选错会报 CS0029）
- 物理写 `FixedUpdate`，输入与动画写 `Update`
- `Awake` 建对象，`Start` 做初始化，跨脚本依赖不要在 `Awake` 里 `GetComponent`
