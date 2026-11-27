#if UNITY_EDITOR
// 编辑器 · 生成"节点立牌"预制体（S40）
//
// 与敌人立牌同一套做法：用**同一份构建代码**跑出骨架再存 prefab，
// 保证 prefab 与代码同源（手摆会立刻产生两份定义，改几何要对两遍）。
//
// 生成后能改：Sign 的网格/材质、Shadow 的大小与偏移。
// 数值（节点高度等）仍在 Resources/MarkerStyle.asset。

using System.IO;
using UnityEditor;
using UnityEngine;

public static class NodePrefabMenu
{
    private const string Dir = "Assets/Resources/Nodes";
    private const string Path = Dir + "/NodeMarker.prefab";

    [MenuItem("Tools/yx3d/生成节点立牌预制体", priority = 2)]
    public static void CreateOrSelect()
    {
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
        if (existing != null)
        {
            Selection.activeObject = existing;
            EditorGUIUtility.PingObject(existing);
            Debug.Log("[NodePrefab] 已存在，已选中：" + Path);
            return;
        }

        if (!Directory.Exists(Dir))
        {
            Directory.CreateDirectory(Dir);
            AssetDatabase.Refresh();
        }

        GameObject temp = new GameObject("NodeMarker");
        try
        {
            NodeView view = temp.AddComponent<NodeView>();
            view.EditorBuildSkeleton();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(temp, Path);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeObject = saved;
            EditorGUIUtility.PingObject(saved);
            Debug.Log("[NodePrefab] 已生成：" + Path);
        }
        finally
        {
            Object.DestroyImmediate(temp);
        }
    }
}
#endif
