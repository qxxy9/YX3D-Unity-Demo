#if UNITY_EDITOR
// 编辑器 · 生成"敌人立牌"预制体（S38）
//
// 【为什么由菜单生成，而不是在场景里手动摆一个】
// 立牌的子物体（Sign 的 quad 网格、Shadow 的躺平 quad、Bars）都由代码里的几何函数生成。
// 手摆会立刻和代码产生两份定义；由菜单调用**同一份构建代码**生成，才保证预制体=代码的样子。
//
// 【生成之后可以改什么】
//   · 把 Sign 的 Mesh 换成模型 / 换成带特效的材质
//   · 改阴影的大小与偏移、改拾取碰撞体的尺寸
//   · 子物体的名字**不要改**（代码按序列化引用取，不靠名字，但改名会让美术沟通变累）
// 数值（高度、间距、节奏）仍然在 Resources/MarkerStyle.asset 里调。

using System.IO;
using UnityEditor;
using UnityEngine;

public static class EnemyPrefabMenu
{
    private const string Dir = "Assets/Resources/Enemies";
    private const string Path = Dir + "/EnemyBillboard.prefab";

    [MenuItem("Tools/yx3d/生成敌人立牌预制体", priority = 1)]
    public static void CreateOrSelect()
    {
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
        if (existing != null)
        {
            Selection.activeObject = existing;
            EditorGUIUtility.PingObject(existing);
            Debug.Log("[EnemyPrefab] 已存在，已选中：" + Path);
            return;
        }

        if (!Directory.Exists(Dir))
        {
            Directory.CreateDirectory(Dir);
            AssetDatabase.Refresh();
        }

        // 临时对象只用来"跑一遍构建代码"，保存完立刻销毁 —— 场景里不会留下垃圾
        GameObject temp = new GameObject("EnemyBillboard");
        try
        {
            EnemyView view = temp.AddComponent<EnemyView>();
            view.EditorBuildSkeleton();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(temp, Path);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeObject = saved;
            EditorGUIUtility.PingObject(saved);
            Debug.Log("[EnemyPrefab] 已生成：" + Path);
        }
        finally
        {
            Object.DestroyImmediate(temp);
        }
    }
}
#endif
