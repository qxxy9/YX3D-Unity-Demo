// 表现层 · Quad 视觉补全（S42）
//
// 【为什么需要它】2026-11-08 实测：立牌预制体里的 Quad 是空的 ——
//   m_Mesh: {fileID: 0}        没有网格
//   m_Materials: - {fileID: 0}  没有材质
// 原因很实在：网格（SignQuad）和材质（MaterialFor）都是**运行时用代码生成的**，
// 它们不是资产，存进 prefab 只能变成空引用。于是"预制体化了"= 什么都不画。
//
// 【两条路，都要】① 运行时补全（这里）：检查每个插槽，缺网格/材质就补上；
// ② 想彻底摆脱代码几何，就把网格存成资产再引 —— 但那样代码改了 prefab 不会跟着变，
// 属于"美术接管几何"的选择，不是必须。
//
// 【为什么补而不是报错】空 Quad 的表现是"看不见"，而"看不见"没有任何线索指向预制体。
// 补全是可用的默认行为；缺插槽（子物体被删）仍然由 ValidateSkin 报错。

using UnityEngine;

public static class QuadVisualKit
{
    /// <summary>
    /// 保证这个 GameObject 能画出来：有 MeshFilter 且网格不为空、有 Renderer 且材质不为空。
    /// **只补缺的**，不覆盖美术已经设好的网格与材质。
    /// </summary>
    public static void Ensure(GameObject go, Mesh fallbackMesh, Material fallbackMaterial)
    {
        if (go == null) return;

        MeshFilter filter = go.GetComponent<MeshFilter>();
        if (filter == null) filter = go.AddComponent<MeshFilter>();
        if (filter.sharedMesh == null) filter.sharedMesh = fallbackMesh;

        MeshRenderer renderer = go.GetComponent<MeshRenderer>();
        if (renderer == null) renderer = go.AddComponent<MeshRenderer>();
        if (renderer.sharedMaterial == null && fallbackMaterial != null) renderer.sharedMaterial = fallbackMaterial;
    }
}
