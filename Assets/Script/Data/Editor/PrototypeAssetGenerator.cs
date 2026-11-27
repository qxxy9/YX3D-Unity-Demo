// L0 数据层（编辑器）· 一键把 PrototypeContent 烘成 SO 资产
//
// 【为什么需要它】
// .asset 文件必须由 Unity 生成（创建时要先知道脚本编译后的 guid），
// 所以它没法由离线工具产出 —— 这是整条链路里唯一必须"人点一下"的地方。
// 这个菜单项把这件事从"手工建十几个资产、再一个个拖引用"压缩成一次点击。
//
// 【它和 PrototypeContent 的关系：并行的两条路，产出同构的结果】
//   代码路径（默认）：点 Play 就能跑，零手工步骤。GameFlowHost 直接读 PrototypeContent。
//   资产路径（可选）：生成后在 Inspector 里改数值 / 复制资产加新卡，不用重新编译。
// 两条路都通向同一个 ICardLibrary / IEventNodeCatalog —— 这正是分层的回报：
// 内容从哪来这件事，模式机、回合机、结算器全都不需要知道。
//
// 【幂等】重复执行只更新已有资产，不会建出第二份、也不会打断已有引用。

#if UNITY_EDITOR

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Yx3d.Content;
using Yx3d.Data;
using Yx3d.Logic;
using Yx3d.Orchestration;

namespace Yx3d.EditorTools
{
    public static class PrototypeAssetGenerator
    {
        private const string Root = DataPaths.AssetRoot;
        private const string CardDir = DataPaths.CardDir;
        private const string EventDir = DataPaths.EventDir;
        private const string EncounterDir = DataPaths.EncounterDir;
        private const string EnemyDir = DataPaths.EnemyDir;
        private const string PoolDir = DataPaths.PoolDir;

        /// <summary>遗物目录（S26）。一件一个资产，文件名 = 遗物 id。</summary>
        private const string RelicDir = DataPaths.RelicDir;

        [MenuItem("yx3d/生成原型资产（PrototypeContent → SO）")]
        public static void Generate()
        {
            EnsureFolder(Root);
            EnsureFolder(CardDir);
            EnsureFolder(EventDir);
            EnsureFolder(EncounterDir);
            EnsureFolder(EnemyDir);
            EnsureFolder(PoolDir);
            EnsureFolder(RelicDir);

            List<CardDef> cards = GenerateCards();
            List<EventNodeDef> events = GenerateEventNodes();
            List<EnemyDef> enemies = GenerateEnemies();
            List<EncounterDef> encounters = GenerateEncounters();
            List<CardPoolDef> poolDefs = GeneratePools();
            List<RelicDef> relics = GenerateRelics();

            // 【★ 必须先落盘，再把这些对象写进"目录资产"】
            // 2026-11-20 实测：同一次调用里 `CreateAsset` 出来的对象还不算"已导入的资产"，
            // 把它们塞进 EnemyCatalog 会**全部丢引用** —— 目录序列化成 `Enemies: []`，
            // 运行时"敌人种类 0 种"，进战斗一片空地，而生成日志照旧写"18 种敌人"。
            // 再跑一次就正常（那时资产已经在磁盘上）—— 这种"第一次坏、第二次好"的行为
            // 是最难查的一类，所以把顺序钉死在这里。
            AssetDatabase.SaveAssets();

            GenerateCardLibrary(cards);
            GenerateEventNodeCatalog(events);
            GenerateEnemyCatalog(enemies);
            GenerateEncounterCatalog(encounters);
            GenerateRelicCatalog(relics);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[PrototypeAssetGenerator] 生成完毕：" + cards.Count + " 张卡、"
                      + events.Count + " 个事件节点、" + enemies.Count + " 种敌人、"
                      + encounters.Count + " 场遭遇、" + poolDefs.Count + " 份卡池、"
                      + relics.Count + " 件遗物 → " + Root
                      + "\n此后运行时**自动优先使用**这批资产（可在 Inspector 里直接改数值/加卡/调池，不必重编译）。"
                      + "想退回代码内置内容，把 " + Root + " 删掉即可。");
        }

        /// <summary>
        /// 只重建遗物资产（S26）。
        ///
        /// 【为什么要单独一个入口】全量生成会把卡 / 敌人 / 遭遇一起重烘一遍。
        /// 改一个遗物数值却让几十个无关资产的时间戳一起变，git diff 里就看不出到底动了什么；
        /// 而且全量生成还依赖那些内容此刻都能正常解析 —— 一次大范围操作只为改一个数，风险不对等。
        /// </summary>
        [MenuItem("yx3d/只重建遗物资产（S26）")]
        public static void GenerateRelicsOnly()
        {
            EnsureFolder(Root);
            EnsureFolder(RelicDir);

            List<RelicDef> relics = GenerateRelics();
            GenerateRelicCatalog(relics);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[PrototypeAssetGenerator] 遗物资产重建完毕：" + relics.Count + " 件 → " + RelicDir
                      + "\n运行时**优先使用**这批资产；把该目录连同 RelicCatalog.asset 删掉，则回退到 PrototypeContent。");
        }

        // ————————————————————————————————————————————————
        //  卡牌
        // ————————————————————————————————————————————————

        private static List<CardDef> GenerateCards()
        {
            List<CardDef> result = new List<CardDef>();
            InMemoryCardLibrary codeLib = PrototypeContent.BuildLibrary();

            foreach (CardSpec spec in codeLib.All)
            {
                string path = CardDir + "/" + FileNameOf(spec.Id) + ".asset";

                CardDef def = AssetDatabase.LoadAssetAtPath<CardDef>(path);
                bool isNew = def == null;
                if (isNew) def = ScriptableObject.CreateInstance<CardDef>();

                FillCard(def, spec);

                if (isNew) AssetDatabase.CreateAsset(def, path);
                else EditorUtility.SetDirty(def);

                result.Add(def);
            }

            return result;
        }

        private static void FillCard(CardDef def, CardSpec spec)
        {
            def.Id = spec.Id;
            def.DisplayName = spec.DisplayName;
            def.Cost = spec.Cost;
            def.Category = spec.Category;
            def.Type = spec.Type;
            def.Target = spec.Target;
            def.UpgradedIntoId = spec.UpgradedIntoId;
            def.DiscoverPoolId = spec.DiscoverPoolId;
            def.Note = spec.Note ?? string.Empty;

            def.Effects = new List<EffectDef>();
            for (int i = 0; i < spec.Effects.Count; i++)
            {
                EffectSpec e = spec.Effects[i];
                EffectDef d = new EffectDef();
                d.Kind = e.Kind;
                d.Magnitude = e.Magnitude;
                d.Status = e.Status;
                d.HasStatus = e.HasStatus;
                d.Payload = e.Payload ?? string.Empty;
                def.Effects.Add(d);
            }
        }

        private static void GenerateCardLibrary(List<CardDef> cards)
        {
            string path = Root + "/CardLibrary.asset";

            CardLibraryAsset asset = AssetDatabase.LoadAssetAtPath<CardLibraryAsset>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CardLibraryAsset>();
                AssetDatabase.CreateAsset(asset, path);
            }

            asset.Cards = new List<CardDef>(cards);
            EditorUtility.SetDirty(asset);
        }

        // ————————————————————————————————————————————————
        //  事件节点
        // ————————————————————————————————————————————————

        private static List<EventNodeDef> GenerateEventNodes()
        {
            List<EventNodeDef> result = new List<EventNodeDef>();
            IEventNodeCatalog codeCatalog = PrototypeContent.BuildEventNodes();

            foreach (EventNodeSpec spec in codeCatalog.All)
            {
                string path = EventDir + "/" + FileNameOf(spec.Id) + ".asset";

                EventNodeDef def = AssetDatabase.LoadAssetAtPath<EventNodeDef>(path);
                bool isNew = def == null;
                if (isNew) def = ScriptableObject.CreateInstance<EventNodeDef>();

                def.Id = spec.Id;
                def.Title = spec.Title;
                def.Description = spec.Description;
                def.Options = new List<string>(spec.Options);
                def.PoolId = spec.PoolId;   // 问号事件这类随机池节点靠它

                if (isNew) AssetDatabase.CreateAsset(def, path);
                else EditorUtility.SetDirty(def);

                result.Add(def);
            }

            return result;
        }

        private static void GenerateEventNodeCatalog(List<EventNodeDef> nodes)
        {
            string path = Root + "/EventNodeCatalog.asset";

            EventNodeCatalogAsset asset = AssetDatabase.LoadAssetAtPath<EventNodeCatalogAsset>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<EventNodeCatalogAsset>();
                AssetDatabase.CreateAsset(asset, path);
            }

            asset.Nodes = new List<EventNodeDef>(nodes);
            EditorUtility.SetDirty(asset);
        }

        // ————————————————————————————————————————————————
        //  遭遇
        // ————————————————————————————————————————————————

        private static List<EncounterDef> GenerateEncounters()
        {
            List<EncounterDef> result = new List<EncounterDef>();

            // 敌人靠种类表解析 —— 与运行时同一条路：遭遇只写 id。
            IEncounterCatalog codeCatalog = PrototypeContent.BuildEncounters(PrototypeContent.BuildEnemies());

            foreach (EncounterSpec spec in codeCatalog.All)
            {
                string path = EncounterDir + "/" + FileNameOf(spec.Id) + ".asset";

                EncounterDef def = AssetDatabase.LoadAssetAtPath<EncounterDef>(path);
                bool isNew = def == null;
                if (isNew) def = ScriptableObject.CreateInstance<EncounterDef>();

                FillEncounter(def, spec);

                if (isNew) AssetDatabase.CreateAsset(def, path);
                else EditorUtility.SetDirty(def);

                result.Add(def);
            }

            return result;
        }

        private static void FillEncounter(EncounterDef def, EncounterSpec spec)
        {
            def.Id = spec.Id;
            def.PlayerMaxHp = spec.PlayerMaxHp;
            def.HandSize = spec.HandSize;
            def.PlayerDeck = new List<string>(spec.PlayerDeck);

            // 遭遇只存**敌人 id**（不回写敌人定义）。这里直接把已解析列表里的 Id 收回来 ——
            // EnemySpec.Id 就是敌人种类表的键，所以这一步是精确往返，不会丢信息。
            def.EnemyIds = new List<string>();
            for (int i = 0; i < spec.Enemies.Count; i++)
            {
                def.EnemyIds.Add(spec.Enemies[i].Id);
            }
        }

        // ————————————————————————————————————————————————
        //  敌人种类（S10：从遭遇里搬出来，成为独立资产）
        // ————————————————————————————————————————————————

        private static List<EnemyDef> GenerateEnemies()
        {
            List<EnemyDef> result = new List<EnemyDef>();
            IEnemyCatalog codeCatalog = PrototypeContent.BuildEnemies();

            foreach (EnemySpec spec in codeCatalog.All)
            {
                string path = EnemyDir + "/" + FileNameOf(spec.Id) + ".asset";

                EnemyDef def = AssetDatabase.LoadAssetAtPath<EnemyDef>(path);
                bool isNew = def == null;
                if (isNew) def = ScriptableObject.CreateInstance<EnemyDef>();

                def.Id = spec.Id;
                def.DisplayName = spec.DisplayName;
                def.Hp = spec.Hp;
                def.Deck = new List<string>(spec.Deck);

                if (isNew) AssetDatabase.CreateAsset(def, path);
                else EditorUtility.SetDirty(def);

                result.Add(def);
            }

            return result;
        }

        private static void GenerateEnemyCatalog(List<EnemyDef> enemies)
        {
            string path = Root + "/EnemyCatalog.asset";

            EnemyCatalogAsset asset = AssetDatabase.LoadAssetAtPath<EnemyCatalogAsset>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<EnemyCatalogAsset>();
                AssetDatabase.CreateAsset(asset, path);
            }

            // 逐个按路径取回"磁盘上的那一份"，而不是塞进刚 new 出来的内存对象：
            // 见 Generate() 里那段落盘说明。取不到的（理论上不该有）就地报警，不静默。
            asset.Enemies = new List<EnemyDef>(enemies.Count);
            for (int i = 0; i < enemies.Count; i++)
            {
                string enemyPath = AssetDatabase.GetAssetPath(enemies[i]);
                EnemyDef onDisk = string.IsNullOrEmpty(enemyPath)
                    ? null
                    : AssetDatabase.LoadAssetAtPath<EnemyDef>(enemyPath);

                if (onDisk == null)
                {
                    Debug.LogError("[PrototypeAssetGenerator] 敌人资产没落盘：" + enemies[i].Id);
                    continue;
                }

                asset.Enemies.Add(onDisk);
            }

            EditorUtility.SetDirty(asset);
        }

        private static void GenerateEncounterCatalog(List<EncounterDef> encounters)
        {
            string path = Root + "/EncounterCatalog.asset";

            EncounterCatalogAsset asset = AssetDatabase.LoadAssetAtPath<EncounterCatalogAsset>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<EncounterCatalogAsset>();
                AssetDatabase.CreateAsset(asset, path);
            }

            asset.Encounters = new List<EncounterDef>(encounters);
            if (string.IsNullOrEmpty(asset.DefaultId)) asset.DefaultId = EncounterIds.Slime;
            EditorUtility.SetDirty(asset);
        }

        // ————————————————————————————————————————————————
        //  卡池（战斗奖励 / 问号事件 / 局内发现）
        // ————————————————————————————————————————————————

        /// <summary>
        /// 一份池一个资产，文件名 = 池 id —— 运行时按 GameData/Pools/&lt;id&gt; 找它。
        /// 于是"加一份池"在两边都只多一条数据：代码里 PrototypeContent.BuildPools 加一条，
        /// 这里自动跟着生成一个资产；加载端一行都不用改。
        /// </summary>
        private static List<CardPoolDef> GeneratePools()
        {
            List<CardPoolDef> result = new List<CardPoolDef>();
            ICardPoolCatalog codePools = PrototypeContent.BuildPools();

            foreach (CardPool pool in codePools.All)
            {
                string path = PoolDir + "/" + FileNameOf(pool.Id) + ".asset";

                CardPoolDef def = AssetDatabase.LoadAssetAtPath<CardPoolDef>(path);
                bool isNew = def == null;
                if (isNew) def = ScriptableObject.CreateInstance<CardPoolDef>();

                def.Id = pool.Id;
                def.Title = pool.Title;
                def.Description = pool.Description;
                def.PickCount = pool.PickCount;
                def.SkipCardId = pool.SkipCardId;
                def.Pool = new List<string>(pool.Pool);
                def.Destination = pool.Destination;
                def.SkipDestination = pool.SkipDestination;

                if (isNew) AssetDatabase.CreateAsset(def, path);
                else EditorUtility.SetDirty(def);

                result.Add(def);
            }

            return result;
        }

        // ————————————————————————————————————————————————
        //  遗物（S26）
        // ————————————————————————————————————————————————

        /// <summary>
        /// 一件遗物一个资产，文件名 = 遗物 id。
        ///
        /// 【为什么这里能烘得出来，而 S24 烘不出来】
        /// S24 的遗物表里，"6 点护甲"是 `new CombatStartBlockHook(6)` 里的一个实参 ——
        /// 它只存在于委托内部，外面拿不到。现在是 RelicHookDef{Kind, Magnitude} 两个字段，
        /// 于是"代码里的遗物"与"资产里的遗物"是同一份数据的两种存法，不是两次实现。
        /// </summary>
        private static List<RelicDef> GenerateRelics()
        {
            List<RelicDef> result = new List<RelicDef>();
            List<RelicDefinition> codeDefs = PrototypeContent.BuildRelicDefinitions();

            foreach (RelicDefinition codeDef in codeDefs)
            {
                string path = RelicDir + "/" + FileNameOf(codeDef.Id) + ".asset";

                RelicDef def = AssetDatabase.LoadAssetAtPath<RelicDef>(path);
                bool isNew = def == null;
                if (isNew) def = ScriptableObject.CreateInstance<RelicDef>();

                FillRelic(def, codeDef);

                if (isNew) AssetDatabase.CreateAsset(def, path);
                else EditorUtility.SetDirty(def);

                result.Add(def);
            }

            return result;
        }

        private static void FillRelic(RelicDef def, RelicDefinition codeDef)
        {
            def.Id = codeDef.Id;
            def.DisplayName = codeDef.DisplayName;
            def.Description = codeDef.Description;
            def.IsIntrinsic = codeDef.IsIntrinsic;
            def.Droppable = codeDef.Droppable;
            def.HostDriven = codeDef.HostDriven;

            // 逐条 new 一份，而不是把 codeDef 里的对象直接塞进资产：
            // 共享同一批对象时，Unity 会把它们当成同一次序列化里的内联数据，
            // 而"代码里的那个 RelicStatDef 被谁改过"会直接反映到资产里 —— 那种耦合没人查得出来。
            def.Stats = new List<RelicStatDef>();
            for (int i = 0; i < codeDef.Stats.Count; i++)
            {
                RelicStatDef s = codeDef.Stats[i];
                def.Stats.Add(new RelicStatDef { Kind = s.Kind, Mode = s.Mode, Value = s.Value });
            }

            def.Hooks = new List<RelicHookDef>();
            for (int i = 0; i < codeDef.Hooks.Count; i++)
            {
                RelicHookDef h = codeDef.Hooks[i];
                def.Hooks.Add(new RelicHookDef { Kind = h.Kind, Magnitude = h.Magnitude });
            }

            // ★ Icon **一个字都不碰**。重新生成是为了同步数值；顺手清空美术引用的话，
            //   每点一次菜单就要重新拖一次图，资产层立刻变成没人敢用的东西。
        }

        private static void GenerateRelicCatalog(List<RelicDef> relics)
        {
            string path = Root + "/RelicCatalog.asset";

            RelicCatalogAsset asset = AssetDatabase.LoadAssetAtPath<RelicCatalogAsset>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<RelicCatalogAsset>();
                AssetDatabase.CreateAsset(asset, path);
            }

            // 顺序 = 代码表顺序。**这不是无所谓的事**：开局遗物与掉落都是"按表顺序洗牌"，
            // 顺序变一次，同一个种子开出来的遗物就变了（回放会对不上）。
            asset.Relics = new List<RelicDef>(relics);
            EditorUtility.SetDirty(asset);
        }

        // ————————————————————————————————————————————————
        //  工具
        // ————————————————————————————————————————————————

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;

            string parent = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parent)) parent = parent.Replace('\\', '/');
            string leaf = Path.GetFileName(path);

            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        /// <summary>把 id 变成合法文件名（id 里可能有冒号、斜杠之类）。</summary>
        private static string FileNameOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return "unnamed";

            char[] bad = Path.GetInvalidFileNameChars();
            string s = id;
            for (int i = 0; i < bad.Length; i++) s = s.Replace(bad[i], '_');
            return s;
        }
    }
}

#endif
