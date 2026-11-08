// L0 数据层 · 资产路径约定
//
// 编辑器生成器和运行时加载都读这一份。
// 两处各写一遍路径，迟早会因为改了其中一处而"生成到别处、运行时又找不到" ——
// 而且不会报错，只会静默退回代码内置内容，属于最难查的那类问题。
//
// 【为什么放 Resources 下】
// 原型阶段要的是"生成完就生效，不用配 Inspector"。Resources.Load 是唯一
// 不需要任何引用配置的加载方式。
// 代价是它会被无差别打包 —— 正式项目应换成 Addressables（那时只需改本文件 + 加载处）。

namespace Yx3d.Data
{
    public static class DataPaths
    {
        /// <summary>工程内的生成根目录。</summary>
        public const string AssetRoot = "Assets/Resources/GameData";

        public const string CardDir = AssetRoot + "/Cards";
        public const string EventDir = AssetRoot + "/Events";
        public const string EncounterDir = AssetRoot + "/Encounters";

        /// <summary>敌人种类目录（S10）：一份 EnemyDef 一个资产。</summary>
        public const string EnemyDir = AssetRoot + "/Enemies";

        /// <summary>遗物目录（S26）：一份 RelicDef 一个资产，文件名就是遗物的 id。</summary>
        public const string RelicDir = AssetRoot + "/Relics";

        /// <summary>卡池目录：一份池一个资产，文件名就是池的 id。</summary>
        public const string PoolDir = AssetRoot + "/Pools";

        /// <summary>Resources.Load 用的路径（不带扩展名）。</summary>
        public const string CardLibrary = "GameData/CardLibrary";
        public const string EventNodeCatalog = "GameData/EventNodeCatalog";
        public const string EncounterCatalog = "GameData/EncounterCatalog";

        /// <summary>敌人种类表（S10）。遭遇只写敌人 id，靠它解析。</summary>
        public const string EnemyCatalog = "GameData/EnemyCatalog";

        /// <summary>
        /// 遗物表（S26）。**入口是这张总表，不是 Relics/ 目录** ——
        /// 目录里有什么、顺序如何，运行时不该关心；顺序还必须是稳定的，
        /// 因为掉落走的是"按表顺序洗牌"，顺序变一次同一个种子就会给不同的遗物。
        /// </summary>
        public const string RelicCatalog = "GameData/RelicCatalog";

        /// <summary>
        /// 卡池在 Resources 下的目录。加载时是"目录 + / + 池 id"。
        /// 【为什么池不像卡牌库那样做成一个总表资产】三份池互相独立、可以单独替换，
        /// 而池的 id 清单本来就在代码里（CardPoolIds / PrototypeContent.BuildPools），
        /// 于是不需要再多一层"总表"资产和它的生成逻辑。
        /// </summary>
        public const string PoolResourcesDir = "GameData/Pools";
    }
}
