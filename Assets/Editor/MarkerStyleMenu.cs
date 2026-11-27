#if UNITY_EDITOR
// 编辑器 · 生成"立牌调参表"资产（S37）
//
// 【为什么用菜单生成而不是手写 .asset】资产的序列化格式由 Unity 决定，
// 手写容易和服务端字段对不上。生成一次、之后由 Unity 自己维护，最稳。
// 资产已存在时只选中它，不覆盖 —— 免得把调好的数值冲掉。

using System.IO;
using UnityEditor;
using UnityEngine;

public static class MarkerStyleMenu
{
    private const string Dir = "Assets/Resources";
    private const string AssetPath = Dir + "/MarkerStyle.asset";

    [MenuItem("Tools/yx3d/创建立牌调参表", priority = 0)]
    public static void CreateOrSelect()
    {
        MarkerStyle existing = AssetDatabase.LoadAssetAtPath<MarkerStyle>(AssetPath);
        if (existing != null)
        {
            // 已存在：只选中，不覆盖（数值是你调过的）
            Selection.activeObject = existing;
            EditorGUIUtility.PingObject(existing);
            Debug.Log("[MarkerStyle] 已存在，已选中：" + AssetPath);
            return;
        }

        if (!Directory.Exists(Dir))
        {
            Directory.CreateDirectory(Dir);
            AssetDatabase.Refresh();
        }

        MarkerStyle style = ScriptableObject.CreateInstance<MarkerStyle>();
        AssetDatabase.CreateAsset(style, AssetPath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Selection.activeObject = style;
        EditorGUIUtility.PingObject(style);
        Debug.Log("[MarkerStyle] 已创建：" + AssetPath + " —— 双击即可在 Inspector 里改数值");
    }
}
#endif
