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
// 它是一份静态摆姿。要真走路，得先在 Blender 里绑一套再导回 —— 那是独立一件活。
//
// 【S74：真的驱动腿 —— 它是 MMD 模型】
// 判断"影子只是平移"很简单：走路时影子是一个姿势在滑动，看得特别别扭。
// 一开始以为没法解决（我第一次只查到"智慧米塔_arm"，其余全是序号，以为没有语义名），
// 实际上**骨骼名是日文的 MMD 标准名**：
//   足.L / 足.R（大腿）· ひざ.L/R（小腿）· 足首.L/R（脚踝）· 下半身（腰）
// 于是驱动 `足.L / 足.R` 绕局部 X 轴反向摆动，影子就是真的在迈步。
//
// 实测过方向（在编辑器里量脚踝世界坐标，不靠猜）：
//   baseRot × Euler(+25°,0,0) → 脚往后（z −0.05 → −0.40）
//   baseRot × Euler(−25°,0,0) → 脚往前（z → +0.31）
// 左右同号同向，所以两条腿取相反符号就是一前一后。
//
// 【为什么不做膝盖】膝盖只能朝一个方向弯，弯反了就是"腿折了"。直腿摆虽然硬一点，
// 但影子只有轮廓，看不出来 —— 先要"在动"，再谈好看。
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
    /// 要不要给玩家挂身体模型（只投影、不进相机）。
    ///
    /// 【S74 起关闭 —— 用户判断"还不如没有"】
    /// 走路是靠转两条大腿的**变形骨**驱动的（`足D.L/R`，下面的注释里有全部实测数据），
    /// 逻辑是通的，但直腿摆、膝盖不弯、脚踝不补偿 —— 影子是"一个直腿跨步的剪影"，
    /// 比原来的"雕像平移"更显眼。第一人称又完全没有其他线索能掩盖它。
    ///
    /// 【为什么整段代码保留】这里面有三个花时间换来的实测结论：
    ///   ① MMD 的控制骨 `足.L` **不驱动蒙皮**（转 45° 顶点位移 0），皮绑在变形骨 `足D.L` 上；
    ///   ② 两套骨在层级里是**兄弟**，不是父子；
    ///   ③ 驱动必须乘在**绑定姿势**的 localRotation 上（`足D.L` 的基准不是单位四元数）。
    /// 删掉的话下次要从头再踩一遍。想恢复：把这个常量改成 true。
    ///
    /// 【关掉之后】玩家在第一人称下完全隐形（本来也看不到本体），只是脚下没有影子了。
    /// </summary>
    private static readonly bool ShowBodyShadow = false;

    /// <summary>
    /// 模型自身朝向与"角色前方"的夹角（度）。这份模型的正面朝 +Z，
    /// 与 Unity 的 forward 一致，所以是 0。换模型时如果背对着走，改这个数。
    /// </summary>
    private const float YawOffset = 0f;

    private GameObject _body;

    /// <summary>摆好之后的静止局部位置。起伏是在它之上叠加的，不是替换。</summary>
    private Vector3 _baseLocalPos;

    private float _phase;
    private float _idleTime;

    // ——— MMD 骨骼（S74）———
    //
    // 【★ 要转的是**变形骨**（带 D 的），不是控制骨】
    // MMD 的腿有两套骨：`足.L`（控制骨，给人/台本转的）和 `足D.L`（变形骨，皮绑在它上面）。
    // 它们在层级里还是**兄弟**，不是父子 —— 所以转 `足.L` 完全带不动 `足D.L`。
    //
    // 实测（编辑器里转 45°，量蒙皮顶点位移）：
    //   足.L      → 移动 0 个顶点        ← 转了等于没转（这就是"没区别"的原因）
    //   足D.L     → 移动 969 个顶点
    //   ひざ.L    → 移动 0 个顶点
    //   ひざD.L   → 移动 813 个顶点
    // 候选表里两种都写：先找变形骨，没有才退回控制骨（非 MMD 模型通常只有一套）。
    private static readonly string[] ThighLCandidates = { "足D.L", "足.L" };
    private static readonly string[] ThighRCandidates = { "足D.R", "足.R" };

    /// <summary>迈步的摆幅（度）。小于 14 看不出在走，大于 24 会像在跨栏。</summary>
    private const float StepSwing = 18f;

    private Transform _thighL;
    private Transform _thighR;
    private Quaternion _thighBaseL;
    private Quaternion _thighBaseR;

    private Vector3 _lastPos;
    private float _lastLog;

    private void Awake()
    {
        if (HidePlaceholder) HidePlaceholderCube();

        if (!ShowBodyShadow) return;      // S74：不挂模型，玩家隐形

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

        _baseLocalPos = _body.transform.localPosition;
        _lastPos = transform.position;
        BindLegs();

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
    /// 找到两条大腿骨（MMD 名：足.L / 足.R），并记下它们**绑定姿势**的局部旋转。
    ///
    /// 【为什么基准要记下来】这两根骨头的 localRotation 本身就不是单位四元数
    /// （足.L 大约是 (359°, 180.6°, 180.6°)，因为模型空间是 Y 轴朝上、日向是 +Z 的那套）。
    /// 直接赋值 Euler(angle,0,0) 会把腿拧到一个完全错误的方向 —— 必须在它的**基准上叠加**。
    ///
    /// 找不到就退回"只有身体起伏"（旧版行为），不报错：换个不是 MMD 的模型时，
    /// 没理由让玩家连影子都没有。
    /// </summary>
    private void BindLegs()
    {
        if (_body == null) return;

        // 【从蒙皮的 bones 里找，而不是 GetComponentsInChildren】
        // bones 才是"蒙皮实际绑定的那批 Transform"。层级遍历能拿到更多（包括没参与蒙皮的
        // 空节点），也**可能拿不到**（骨骼挂在 Renderer 之外的层级时）——
        // 而这两件事在导入的 FBX 里都不是必然的。按 bones 找，等于问"谁真的在驱动这张皮"。
        Transform[] pool = null;
        SkinnedMeshRenderer smr = _body.GetComponentInChildren<SkinnedMeshRenderer>(true);
        if (smr != null && smr.bones != null && smr.bones.Length > 0) pool = smr.bones;
        else pool = _body.GetComponentsInChildren<Transform>(true);

        _thighL = FindBone(pool, ThighLCandidates);
        _thighR = FindBone(pool, ThighRCandidates);

        if (_thighL != null) _thighBaseL = _thighL.localRotation;
        if (_thighR != null) _thighBaseR = _thighR.localRotation;

        if (_thighL == null || _thighR == null)
        {
            Debug.Log("[PlayerBody] 没找到大腿骨（试过 " + string.Join("/", ThighLCandidates) + " 与 "
                      + string.Join("/", ThighRCandidates) + "）—— 走路时只做身体起伏。", this);
        }
    }

    /// <summary>按候选名依次找第一根存在的骨头。</summary>
    private static Transform FindBone(Transform[] pool, string[] names)
    {
        for (int n = 0; n < names.Length; n++)
        {
            for (int i = 0; i < pool.Length; i++)
            {
                if (pool[i] != null && pool[i].name == names[n]) return pool[i];
            }
        }
        return null;
    }

    /// <summary>
    /// 走路时让身体（也就是影子）跟着步伐起伏。
    ///
    /// 【幅度都很小】上下 3.8 cm、左右 2.4 cm —— 目标是"影子不是死的"，
    /// 不是"看起来在跳舞"。幅度再大，影子会明显穿地或飘起来。
    /// 站着不动时只剩 5 mm 的"呼吸"，基本看不出来，但比完全静止舒服。
    /// </summary>
    private void LateUpdate()
    {
        if (_body == null) return;

        // 【为什么不读 Controller.velocity】它是"上一次 Move 的量 / dt"，取决于
        // 移动是谁在做、什么时候做。而这里要的只是"这一帧走了多远"——直接量位置差更可靠，
        // 也不关心上层用 CharacterController.Move 还是别的。
        Vector3 now = transform.position;
        Vector3 delta = now - _lastPos;
        _lastPos = now;

        float speed = new Vector2(delta.x, delta.z).magnitude / Mathf.Max(Time.deltaTime, 1e-5f);
        float k = Mathf.Clamp01(speed / 3f);        // 3 m/s 已经算全速

        // 【相位从"走了多远"推，不从"过了多久"推】用时间推的话，走得慢和走得快
        // 步频一样，影子会和身体脱节。用速度推，停下就停。
        _phase += speed * 1.9f * Time.deltaTime;
        _idleTime += Time.deltaTime;

        // 身体起伏（配合迈步，让影子有"承重"的感觉）
        float bob = Mathf.Sin(_phase * 2f) * 0.025f * k
                    + Mathf.Sin(_idleTime * 1.3f) * 0.005f;
        float sway = Mathf.Sin(_phase) * 0.018f * k;

        _body.transform.localPosition = _baseLocalPos + new Vector3(sway, bob, 0f);

        // 两条大腿反相摆 —— 这是"看起来在走"和"雕像平移"的分界
        float swing = Mathf.Sin(_phase) * StepSwing * k;
        if (_thighL != null) _thighL.localRotation = _thighBaseL * Quaternion.Euler(swing, 0f, 0f);
        if (_thighR != null) _thighR.localRotation = _thighBaseR * Quaternion.Euler(-swing, 0f, 0f);

        // 【临时诊断，S74 之后可删】走起来每 2 秒打一行 —— 用来区分三种"没区别"：
        //   腿没找到 / 速度一直是 0 / 明明在转但看不出。
        if (speed > 0.4f && Time.time - _lastLog > 2f)
        {
            _lastLog = Time.time;
            Debug.Log("[PlayerBody] 走：speed=" + speed.ToString("0.00") + " m/s  k=" + k.ToString("0.00")
                      + "  swing=" + swing.ToString("0.0") + "°  腿="
                      + (_thighL != null && _thighR != null ? "L,R" : "未找到"), this);
        }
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
