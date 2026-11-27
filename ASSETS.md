# 素材来源与授权（ASSETS）

> 这个文件存在的理由：作品集里最容易被问倒的不是"你这个功能怎么实现的"，
> 而是"这个场景/贴图是哪来的"。
> 写清楚比藏起来强 —— 有台账本身就是一种工程素养。

## 三条线

| 线 | 含义 | 现在有哪些 |
|---|---|---|
| ✅ 可分发 | 自有、CC0、或明确允许再分发 | `Assets/Script/**`（原创代码）、`Assets/Resources/{Cards,Enemies,Nodes}/*.png`（AI 生成） |
| ⚠️ 本机可用、不分发 | 有授权但不许再分发原始文件 | `Assets/LeartesStudios/`（Asset Store 付费包） |
| ❌ 来源存疑、已从仓库排除 | 疑似第三方作品，未获授权 | `Assets/exit-8.*`、`Assets/Textures/cj/`、`Assets/Textures/character/`、`Assets/Resources/Player/Untitled.fbx` |

`❌` 三类都已在 `.gitignore` 中排除（`git status` 看不到它们）。
**本机 Unity 照常能跑**，只是不允许被 `git add .` 带进公开仓库。

## 逐项台账

| 路径 | 内容 | 来源判定 | 证据 | 引用情况 | 处置 |
|---|---|---|---|---|---|
| `Assets/Script/**` | 全部 C# 代码 | 原创 | — | — | 可分发 |
| `Assets/Resources/Cards/*.png` | 3 张卡面 + 1 张默认图 | AI 生成 | `_devlog/2026-10-16-*.md` 有生成记录 | 卡牌 UI | 可分发（见下"AI 生成"一节） |
| `Assets/Resources/Enemies/{slime,spore}.png` | 敌人立绘 | AI 生成 | 同上，记录里写明提示词方向 | `EnemyArtLibrary` | 可分发 |
| `Assets/Resources/Relics/relic_*.png` | 17 件遗物图标（256×256，透明底） | AI 生成 | 2026-11-22 新增；`Tools/relic-art/finish_relic_icon.py`（同"边缘采样背景色"判据）；缺图时遗物栏退回"分类色块 + 名字首字" | `RelicBarView.IconOf`（先读 `RelicDef.Icon`，再读 `Resources/Relics/<id>`）与 `CodexView` | 可分发 |
| `Assets/Resources/Characters/{oathsworn,scavenger}.png` | 两个可玩角色的立绘（645×768 / 356×768，透明底） | AI 生成 | 2026-11-21 新增；提示词与收尾脚本见 `Tools/hero-art/`（`finish_hero_art.py` 用**边缘采样**判定背景色，因为模型会把"透明棋盘格"画进像素且右下角带水印） | `CharacterSelectView` 按 `Characters/<角色 id>` 直接加载；缺图退化成主色薄雾 | 可分发 |
| `Assets/Resources/Nodes/*.png` | 节点图标。在用 7 张：`event`（问号，S92 起宝箱/神龛/尸堆/祭坛共用）/`rest_site`（火堆，独立）/`shop`/`enemy`/`elite`/`boss`/`blocked`；另有 2 张 `chest`/`corpse_pile` 暂时无人引用（保留以便恢复分图） | AI 生成 | 同上；2026-11-19 补 `corpse_pile`、`shop`（提示词与收尾脚本见 `Tools/node-art/`） | `NodeArtLibrary` | 可分发 |
| `Assets/Resources/Shaders/EnemyBillboard.shader` | 立牌 shader | 原创 | — | 敌人/节点 | 可分发 |
| `Assets/LeartesStudios/` | Abandoned Hospital 环境包（2 GB） | Asset Store 付费 | 购买记录 | 场景装饰 | 不分发（已忽略） |
| `Assets/exit-8.fbx` + `Assets/exit-8.fbm/`（25 张贴图） | 关卡几何 + 全部贴图 | **疑似《The Exit 8》（KOTAKE CREATE, 2023）拆包资源** | 贴图名为 `exit8_alpha` / `block13` / `cafe_poster` / `cleaning_sign` 等，与那款游戏的走廊场景逐项对应 | **`SampleScene` 正在用** | ❗优先替换（见下） |
| `Assets/Textures/cj/`（26 张） | 与上表同名的海报/告示 | 同上 | 文件级重复 | 零引用 | 可删 |
| `Assets/Textures/character/` | 动漫角色贴图（`阿库娅头发.png`、`toon2/3.png`、`皮肤/脸/衣服/表情.png`） | 第三方角色素材（阿库娅 = 《为美好的世界献上祝福！》角色） | 文件名直指 | 只被同目录 `hair.mat` 引用；该材质在场景/预制体里零引用 | 可删 |
| `Assets/Resources/Player/Untitled.fbx` + `.fbm/` | 角色模型 | **不明** | 无来源记录 | 场景与脚本都没引用（`Resources.Load` 里也没有） | 确认来源，或删除 |
| UI 字体 | 微软雅黑 / SimHei 等 | 系统字体 | `UiRoot.ResolveFont` 用 `Font.CreateDynamicFontFromOSFont` **运行时读取系统字体**，不打包、不复制 | HUD | 无风险（做法本身是对的） |

## 关于 `exit-8`：为什么它比"网图"更危险

1. 它同时踩两条：**著作权**（复制 + 改编）与**反不正当竞争**（拆包他人游戏产物）。
2. 拆包本身通常违反最终用户协议，所以**不存在"补一张授权"的路径** —— 只能换。
3. 它是"在用"的资源，不是躺着的备份：`SampleScene` 直接引用它。也就是说，
   只要把这个仓库公开，画面里就是别人游戏的美术。

**替代方案（按成本排序）**

| 方案 | 成本 | 适配度 |
|---|---|---|
| Unity ProBuilder 自己搭走廊（十字口 + 三排岔路） | 半天 | **最高** —— 尺寸自己说了算，正好配合现有的几何断言（走廊净宽 3.9 m / 交叉口 6.33 m 可见宽都是量出来的） |
| Kenney / Poly Haven 的 CC0 室内包 | 半天 | 中（要重新量几何，断言全要重算） |
| 先用纯色 + 网格材质占位（灰盒） | 1 小时 | 中 —— 作品集里灰盒不好看，但对**技术岗**来说灰盒 + 断言数字比精装场景更有说服力 |

## AI 生成的图

- 保留生成记录（工具、日期、大致提示词）。本轮所用工具的输出可用于商业项目，
  但**不能声称是手绘/外包**。
- 作品集里写"AI 生成 + 手动切图/调色"是加分项，不是减分项 —— 说明你知道边界在哪。
- 不要用"某画师风格"做提示词然后当原创发布。

## 代码许可

现在是"保留所有权利"（无 LICENSE 文件）。作品集场景建议二选一：

- **加 `LICENSE`（MIT）**：方便面试官 `clone` 就跑，但别人可以拿去做商业项目；
- **加一行 NOTICE**：`Source code © 2026 <你的名字>. 仅供作品评估，未经许可不得再分发或商用。`

技术岗更看重"能不能跑起来"，MIT 通常更划算；但如果里面有你想留住的玩法设计，选后者。

## 怎么自检（以后加了新素材，跑这个）

```bash
cd E:/unity/yx3d/Assets

# 1) 某个资源到底有没有被场景/预制体/材质引用（用 GUID，别用文件名）
g=$(grep -m1 '^guid' Resources/Nodes/chest.png.meta | awk '{print $2}')
grep -rl "$g" . --include=*.unity --include=*.prefab --include=*.mat

# 2) 当前有没有"应该被忽略但没被忽略"的素材
cd .. && git status --short | grep -E '\.(png|jpg|fbx|mat|wav|mp3)$'

# 3) 仓库里已经进去了哪些二进制素材（历史提交也算）
git log --all --name-only --pretty=format: | sort -u | grep -E '\.(png|fbx|wav|mp3)$'
```

第 3 条最容易被忘：**文件删了但历史还在**，仓库仍然是侵权的。真踩上了要用
`git filter-repo` 改历史，而不是简单 `git rm`。
