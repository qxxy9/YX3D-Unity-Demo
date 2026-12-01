# 素材来源与授权（ASSETS）

> 这个文件存在的理由：作品集里最容易被问倒的不是"你这个功能怎么实现的"，
> 而是"这个场景/贴图是哪来的"。
> 写清楚比藏起来强 —— 有台账本身就是一种工程素养。

## 三条线

| 线 | 含义 | 现在有哪些 |
|---|---|---|
| ✅ 可分发 | 自有、CC0、或明确允许再分发 | `Assets/Script/**`（原创代码）、`Assets/Resources/{Cards,Enemies,Relics,Characters,Nodes}/*.png`（AI 生成） |
| ⚠️ 本机可用、不分发 | 有授权但不许再分发原始文件 | `Assets/LeartesStudios/`（Asset Store 付费包） |
| 🔶 外部获取、来源已登记 | 从公开资源站下载，站点未标注授权条款 | `Assets/exit-8.*`（Aplaybox，见下"exit-8 的来源登记"） |
| ❌ 来源存疑、已从仓库排除 | 疑似第三方作品，未获授权 | `Assets/Textures/cj/`、`Assets/Textures/character/`、`Assets/Resources/Player/Untitled.fbx` |

`❌` 与 `⚠️` 都已在 `.gitignore` 中排除（`git status` 看不到它们）。

`🔶` 是**已决定保留并有出处**的一类：它来自公开模型分享站，具体链接记在下方台账里。
这一类不隐藏，也不假装它没有风险 —— 而是把"从哪来的"写清楚，让判断有依据。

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
| `Assets/exit-8.fbx` + `Assets/exit-8.fbm/`（26 张贴图） | 关卡几何 + 全部贴图 | 外部获取：Aplaybox 模型分享站，站内标题 `EXIT-8` | 下载页 <https://www.aplaybox.com/details/model/xUHJBXtWbANX>，发布于 2026-05-26；站点未标注授权协议 | **`SampleScene` 正在用**（1 处 mesh + 14 处材质） | 保留，来源已登记（见下"exit-8 的来源登记"） |
| `Assets/Textures/cj/`（26 张） | 与上表同名的海报/告示 | 同上 | 文件级重复 | 零引用 | 可删 |
| `Assets/Textures/character/` | 动漫角色贴图（`阿库娅头发.png`、`toon2/3.png`、`皮肤/脸/衣服/表情.png`） | 第三方角色素材（阿库娅 = 《为美好的世界献上祝福！》角色） | 文件名直指 | 只被同目录 `hair.mat` 引用；该材质在场景/预制体里零引用 | 可删 |
| `Assets/Resources/Player/Untitled.fbx` + `.fbm/` | 角色模型 | **不明** | 无来源记录 | 场景与脚本都没引用（`Resources.Load` 里也没有） | 确认来源，或删除 |
| UI 字体 | 微软雅黑 / SimHei 等 | 系统字体 | `UiRoot.ResolveFont` 用 `Font.CreateDynamicFontFromOSFont` **运行时读取系统字体**，不打包、不复制 | HUD | 无风险（做法本身是对的） |

## `exit-8` 的来源登记

| 项 | 值 |
|---|---|
| 下载页 | <https://www.aplaybox.com/details/model/xUHJBXtWbANX> |
| 站点 | Aplaybox（模型分享站） |
| 站内标题 | `EXIT-8` |
| 页面发布时间 | 2026-05-26 |
| 站点标注的授权 | **无**（页面未提供协议或使用条款） |
| 项目所有者的判断 | 从公开模型分享站下载，决定保留 |
| 引用情况 | `SampleScene` 使用其中 1 个 mesh + 14 处材质 |

### 保留的理由与已知风险

保留的理由是**来源可查**：资源不是从不明渠道拿到的，下载页、站内标题、时间都能对上，
这里也如实登记。这一点本身比"来源不明的网图"要清楚。

同时把已知风险写明白，免得以后自己或别人误判：

- 资源站上的模型，授权通常取决于**上传者**是否有权上传；分享站一般只要求上传者自行声明，
  不做实质审核。因此"站内没写禁止"不等于"已获授权"。
- 这套资源的贴图名（`exit8_alpha` / `underground_plaza8` / `staff_only` / `keepleft` …）
  指向的是日本地下通道这一具体场景，而站内标题直接叫 `EXIT-8`。
  如果它实际源自《The Exit 8》（KOTAKE CREATE, 2023），那么公开分发仍有著作权风险。
  这一条**无法从站点页面证实或排除**，所以照实写在台账里。
- 若将来需要彻底消除风险，替换成本比想象中低：场景里墙、地板、地面都是**独立对象**
  （`Wall` / `Wall -Z` / `Floor` / `Ground`），`exit-8` 只提供 mesh 和材质。
  换成内置 Cube + 纯色材质即可，布局与尺寸（走廊净宽 3.9 m 那批断言）都在场景里固定着，
  **一条断言都不用重算**。

### 如果换成灰盒

场景里已有的几何边界不用动，只需把 `Wall*` / `Floor` / `Ground` 的 MeshFilter
指向内置 Cube/Plane、材质换成纯色，并删掉引用该 fbx 的材质。
`Tools/verify.sh` 的第 ⑤ 项（场景与设计值一致性）会立刻验证尺寸有没有被改坏。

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
