// L4 表现层 · 玩家身体（第一人称下的"有体积、但你不用盯着自己"）
//
// 【它要解决的两个问题，都来自同一张截图】
// ① 场景里的 Player 是个 CreatePrimitive(Cube) 留下的 1×1×1 方块，
//    而相机在方块顶面往上一点点（世界 1.12 m，方块顶 1.00 m）。
//    第一人称下这个方块会占掉**画面下半截** —— 走廊中央那条灰色带子就是它。
// ② 玩家半径原来是 0.5（直径 1 米），和一张节点立牌（1.05 米）一样宽。
//    "这条缝够不够一个人走"这句话在那种体积下没有意义 —— 玩家本身就是一堵墙。
//
// 【为什么不是"把角色摆进画面里"】
// 这是第一人称游戏，相机就长在角色脑袋里。把 1.8 米的人形按原位塞进来，
// 你看到的会是它**颅骨内壁**（单张蒙皮网格，没法只隐藏头）。
// 所以这里用 **ShadowsOnly**：只投影，不进相机。
// 效果是"你低头能看见自己的影子"——而影子恰好是回答"我有多宽"最直观的东西，
// 这跟收细碰撞体是同一件事的两面。
//
// 【为什么不加 Animator】
// 这份模型（装进 Unity 后是 862 个骨骼节点、1 个 SkinnedMeshRenderer）**没有动画剪辑**，
// 它是一份静态摆姿。所以这里不做动画，只做"站在该站的地方、尺寸对得上"。
// 真要动起来，得先在 Blender 里绑一套走路/待机再导回 —— 那是独立一件活。
//
// 【尺寸从哪来】
// 不写死。实例化后量一次世界包围盒，按 TargetHeight 反算缩放 ——
// 换一个模型、或者用户在 Blender 里改了比例，都不需要动代码。

using UnityEngine;
using UnityEngine.Rendering;

public class PlayerBody : MonoBehaviour
{
    /// <summary>模型路径（Resources 下，不带扩展名）。</summary>
    public const string ResourcePath = "Player/Untitled";

    /// <summary>成人身高（米）。模型按这个高度等比缩放 —— 不是"1 单位 = 1 米"就一定是人。</summary>
    private const float TargetHeight = 1.70f;

    /// <summary>要不要顺便关掉占位方块（那个 1×1×1 的 Cube）。</summary>
    private const bool HidePlaceholder = true;

    /// <summary>
    /// 模型自身朝向与"角色前方"的夹角（度）。这份模型的正面朝 +Z，
    /// 与 Unity 的 forward 一致，所以是 0。换模型时如果背对着走，改这个数。
    /// </summary>
    private const float YawOffset = 0f;

    private GameObject _body;

    private void Awake()
    {
        if (HidePlaceholder) HidePlaceholderCube();

        GameObject prefab = Resources.Load<GameObject>(ResourcePath);
        if (prefab == null)
        {
            Debug.LogWarning("[PlayerBody] 找不到 Resources/" + ResourcePath +
                             " —— 玩家没有身体（第一人称下本来也看不见，只是没有影子）。", this);
            return;
        }

        _body = Instantiate(prefab, transform);
        _body.name = "[Body] 玩家";
        _body.transform.localRotation = Quaternion.Euler(0f, YawOffset, 0f);
        _body.transform.localPosition = Vector3.zero;

        FitToHeight();
        ShadowOnly();

        Debug.Log("[PlayerBody] 身体已挂上：" + ResourcePath
                  + "（" + _body.transform.localScale.y.ToString("0.000") + " 倍缩放 ⇒ "
                  + TargetHeight.ToString("0.00") + " m，只投影不渲染到相机）", this);
    }

    /// <summary>
    /// 把占位方块藏掉。
    ///
    /// 【为什么是关 Renderer 而不是删组件】删了就回不来了，而这是个脚手架物体；
    /// 关掉渲染器保留一切结构，想恢复只需把这个常量改成 false。
    /// **碰撞体不在这里** —— 那是 CharacterController，跟外观无关。
    /// </summary>
    private void HidePlaceholderCube()
    {
        MeshRenderer cube = GetComponent<MeshRenderer>();
        if (cube == null) return;
        cube.enabled = false;
    }

    /// <summary>
    /// 量一次包围盒，缩放 + 平移，让脚底正好落在角色原点（y = 0）。
    ///
    /// 【为什么平移也要算】这份模型的脚底在 y = -0.030，直接摆会陷进地板 3 厘米。
    /// 靠"大概放一下"是错的开头：以后换模型、换姿势，这 3 厘米会变成别的数。
    /// </summary>
    private void FitToHeight()
    {
        Renderer[] renderers = _body.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            Debug.LogWarning("[PlayerBody] 模型里没有 Renderer —— 不缩放。", this);
            return;
        }

        // 先归一到 1 倍，再量 —— 否则量到的是上一次缩放后的结果
        _body.transform.localScale = Vector3.one;
        Bounds b = BoundsOf(renderers);

        if (b.size.y < 0.01f)
        {
            Debug.LogWarning("[PlayerBody] 模型高度接近 0 —— 不缩放。", this);
            return;
        }

        float k = TargetHeight / b.size.y;
        _body.transform.localScale = new Vector3(k, k, k);

        // 缩放后重新量，按"脚底到 0、水平居中"平移
        b = BoundsOf(renderers);
        Vector3 shift = new Vector3(
            transform.position.x - b.center.x,
            transform.position.y - b.min.y,
            transform.position.z - b.center.z);
        _body.transform.position += shift;
    }

    private static Bounds BoundsOf(Renderer[] renderers)
    {
        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
        return b;
    }

    /// <summary>
    /// 只投影、不渲染到相机。顺带关掉接受阴影/光照探针 —— 一个看不见的东西
    /// 不该参与任何"要看起来对"的计算。
    /// </summary>
    private void ShadowOnly()
    {
        Renderer[] renderers = _body.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i].shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            renderers[i].receiveShadows = false;
            renderers[i].lightProbeUsage = LightProbeUsage.Off;
            renderers[i].reflectionProbeUsage = ReflectionProbeUsage.Off;

            // 蒙皮网格的包围盒是按绑定姿势算的，姿势一变就会"整体消失"。
            // 关掉这个优化，免得以后真加了动画反而看不见影子。
            SkinnedMeshRenderer skinned = renderers[i] as SkinnedMeshRenderer;
            if (skinned != null) skinned.updateWhenOffscreen = true;
        }
    }
}
