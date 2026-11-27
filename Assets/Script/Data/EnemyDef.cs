// L0 数据层 · 敌人资产（S96 拆出来的独立文件）
//
// 【为什么必须独立成文件】Unity 只把**文件名与类名相同**的那个类当成可序列化的 MonoScript。
// EnemyDef 原先写在 EnemyCatalogAsset.cs 里（文件里还有 EnemyCatalogAsset），
// 于是它没有自己的 MonoScript —— 生成出来的 18 个敌人 .asset 全是 `m_Script: {fileID: 0}`，
// 装载时被反序列化成 null，敌人表安静地变成 **0 种**。
// 表现：进战斗看不到任何敌人，而控制台只有一句"敌人种类 0 种"。
// 这条铁律对所有 SO 都成立：**一个 SO 类一个文件，文件名 = 类名**。
// （CardDef.cs / RelicDef.cs / EventNodeDef.cs 都是这么放的。）

using System.Collections.Generic;
using UnityEngine;
using Yx3d.Logic;

namespace Yx3d.Data
{
    /// <summary>
    /// 一种敌人。做成**独立 SO 资产**（对齐 CardDef / EventNodeDef）：
    /// 于是"黏液怪"在整个工程里只有一个定义，遭遇只引用它的 Id。
    /// 这与 CardLibraryAsset 汇总 CardDef 是同一版式。
    /// </summary>
    [CreateAssetMenu(menuName = "yx3d/敌人", fileName = "Enemy_")]
    public sealed class EnemyDef : ScriptableObject
    {
        [Tooltip("全局唯一。遭遇靠它引用这个敌人，不要用资产名。")]
        public string Id;

        public string DisplayName = "敌人";
        public int Hp = 20;

        [Tooltip("敌人行动牌：填 CardDef 的 Id。按回合轮转使用。")]
        public List<string> Deck = new List<string>();

        public EnemySpec ToSpec()
        {
            return new EnemySpec(Id, DisplayName, Hp,
                Deck != null ? new List<string>(Deck) : new List<string>());
        }

        private void OnValidate()
        {
            if (string.IsNullOrEmpty(Id)) Id = name;
        }
    }
}
