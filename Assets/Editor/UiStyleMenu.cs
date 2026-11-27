#if UNITY_EDITOR
// 编辑器 · 生成"UI 主题"资产（S55）
//
// 【为什么用菜单生成而不是手写 .asset】同 MarkerStyleMenu：序列化格式由 Unity 决定，
// 手写容易字段对不上（上次手写两个遗物资产就因为花括号被转义错，导致 Parser Failure）。
// 生成一次、之后由 Unity 自己维护。
//
// 资产已存在时只选中、不覆盖 —— 免得把你调好的字号/配色冲掉。

using System.IO;
using UnityEditor;
using UnityEngine;

public static class UiStyleMenu
{
    private const string Dir = "Assets/Resources";
    private const string AssetPath = Dir + "/UiStyle.asset";

    [MenuItem("Tools/yx3d/创建 UI 主题", priority = 1)]
    public static void CreateOrSelect()
    {
        UiStyleAsset existing = AssetDatabase.LoadAssetAtPath<UiStyleAsset>(AssetPath);
        if (existing != null)
        {
            Selection.activeObject = existing;
            EditorGUIUtility.PingObject(existing);
            Debug.Log("[UiStyle] 已存在，已选中：" + AssetPath);
            return;
        }

        if (!Directory.Exists(Dir))
        {
            Directory.CreateDirectory(Dir);
            AssetDatabase.Refresh();
        }

        UiStyleAsset style = ScriptableObject.CreateInstance<UiStyleAsset>();
        AssetDatabase.CreateAsset(style, AssetPath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Selection.activeObject = style;
        EditorGUIUtility.PingObject(style);
        Debug.Log("[UiStyle] 已创建：" + AssetPath + " —— 双击改字号/圆角/配色，重进 Play 生效");
    }
}
#endif
