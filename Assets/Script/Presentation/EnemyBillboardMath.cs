// L4 表现层 · 敌人立牌的纯几何（**不 using UnityEngine**）
//
// 【它替代了什么】
// S14 之前，敌人是 CreatePrimitive(Cube) 出来的彩色方块，血量靠 EnemyPoseMath "压高度"表达。
// 现在敌人是 2D 立牌（对标《菇域幽城》："手绘 2D 美术交织于 3D 空间"），
// 几何也从"方块的三轴缩放"变成了三件别的事：
//   · 朝向相机的一个偏航角（billboard）
//   · 保持贴图比例的宽/高（绝不非等比拉伸）
//   · 绕**底边**的旋转（受击左右晃、被击败向后倒）
//
// 【为什么单独一个文件、且不许 using UnityEngine】
// 与 EnemyPoseMath / CardGridLayout 同一个模式：这里每条都是**标量函数**
// （角度、比例、透明度），抽出来就能被 Tools/HeadlessSim 直接编译并断言。
// EnemyView 是 MonoBehaviour，在控制台里跑不起来；纯函数可以。
// 于是"出场一定从地下冒出来""受击摇摆一定衰减到 0""倒伏不会陷进地里"
// 这些从"我看着像"变成编译期 + 断言守着的事。
//
// 【EnemyPoseMath 的去留】
// 它没被删，场景 M 仍在断言"底边贴地 / 脚印不变"。只是立牌化后 EnemyView 不再调用它。
// 原因不是"立牌不需要贴地"（那恰恰还是要的），而是两点：
//   ① 立牌**不能靠压高度表达血量** —— 压高度会把贴图拉变形，
//      而"整体变小"在单目透视下又会被读成"它站远了"，
//      那正是场景 M 当初花力气修掉的那个观感 bug；
//   ② 立牌带旋转（受击晃、死亡倒），所以"贴地"不再是一个用公式反推中心的问题，
//      而是**结构**问题：立牌的 Mesh 原点就落在底边，绕它旋转天然不脱地。
//      于是这里不再需要 FootAnchoredCenterY 那种"用高度反推中心"的公式 ——
//      删掉它，而不是留一个没人用的死函数。
// 立牌的血量改由 **明暗（HpBrightness）+ 头顶血条（BarFill）** 表达，几何本身不动。
//
// 【为什么朝向要取反】
// Unity 内置 Quad 的法线是 −Z。要被相机看见**正面**（贴图不左右镜像），
// 法线就必须指向相机，于是 local +Z 得**背离**相机。
// 这条在做的时候极易写反，而写反的表现只是"贴图镜像了"——未必第一眼看得出来，
// 所以它在 P1~P3 断言里被钉死。

using System;

/// <summary>一块立牌此刻的样子。全是标量，所以能在无头工程里被断言。</summary>
public struct EnemyBillboardPose
{
    /// <summary>绕 Y 的朝向角（度）。让贴图正面朝向相机、且不镜像。</summary>
    public float YawDegrees;

    /// <summary>立牌世界宽度（已按贴图宽高比算出，**不是**缩放系数）。</summary>
    public float Width;

    /// <summary>立牌世界高度。</summary>
    public float Height;

    /// <summary>立牌底边该落在的世界 y —— 绕底边旋转的支点就是它。</summary>
    public float BottomY;

    /// <summary>向后倒的角度（度，绕底边局部 X 轴）：0 = 站着，90 = 平躺。</summary>
    public float FallDegrees;

    /// <summary>左右晃的角度（度，绕底边局部 Z 轴）：正负交替。</summary>
    public float SwayDegrees;

    /// <summary>不透明度（死亡淡出用）。</summary>
    public float Alpha;

    /// <summary>明暗系数：1 = 原色，越低越暗（血量表现）。</summary>
    public float Brightness;
}

public static class EnemyBillboardMath
{
    public const float Deg2Rad = 0.0174532924f;
    public const float Rad2Deg = 57.29578f;

    // ————————————————————————————————————————————————
    //  朝向
    // ————————————————————————————————————————————————

    /// <summary>
    /// 立牌该转多少度，才能让贴图**正面**朝向相机。
    /// (dx, dz) 是"从立牌指向相机"的水平向量（不关心 y —— 立牌不俯仰）。
    ///
    /// 【为什么是"先求朝向再翻 180°"而不是直接 Atan2(−dx, −dz)】
    /// 直觉写法 `Atan2(-dx, -dz)` 是错的，而且错得很隐蔽：
    /// 当 dx 恰为 0 时 `-dx` 是**负零**，IEEE 的 atan2(±0, x&lt;0) = ±π，
    /// 于是"相机在正 +Z 方向"这个最普通的情形会算出 −180° 而不是 180°。
    /// 两者其实是同一个朝向，但断言（以及任何拿角度做插值/比较的代码）会因此不稳定。
    /// 先算"local +Z 指向相机"的角、再整体翻 180°，就不会碰到负零。
    ///
    /// 相机在立牌正 +Z 侧（dx=0, dz&gt;0）→ **180°**；正 +X 侧 → −90°。
    /// </summary>
    public static float YawToFaceCamera(float dx, float dz)
    {
        // 相机与立牌水平重合：没有"朝向"可言，返回 0 而不是让 Atan2(0,0) 的 NaN 传下去
        if (dx == 0f && dz == 0f) return 0f;

        float towardCamera = (float)(Math.Atan2(dx, dz) * Rad2Deg);   // local +Z 指向相机
        return Normalize180(towardCamera + 180f);                     // 翻回来：法线(−Z)朝相机
    }

    // ————————————————————————————————————————————————
    //  尺寸（按贴图比例，绝不等比拉伸）
    // ————————————————————————————————————————————————

    /// <summary>贴图宽高比（宽/高）。像素尺寸非法时回退 1（正方形）—— 坏数据不该让立牌变成一片纸或一根针。</summary>
    public static float Aspect(int pixelWidth, int pixelHeight)
    {
        if (pixelWidth <= 0 || pixelHeight <= 0) return 1f;
        return (float)pixelWidth / pixelHeight;
    }

    /// <summary>
    /// 给定高度求宽度。立牌**只由高度决定大小**，宽度跟着比例走 ——
    /// 这样"换个宽一点的角色"不会把它自己拉胖，只会占更宽的位置。
    /// </summary>
    public static float WidthForHeight(float aspect, float height)
    {
        float a = aspect > 0f ? aspect : 1f;
        return height * a;
    }

    // ————————————————————————————————————————————————
    //  出场（从地里"冒"出来）
    // ————————————————————————————————————————————————

    /// <summary>
    /// 出场缩放：fromScale → 1，中途**冲过头**再收回（EaseOutBack）。
    ///
    /// 【为什么一定要 overshoot】匀速长大读起来是"渐显"，而这里要的是"砰地冒出来"。
    /// 回弹那一小段是"它是弹出来的"这句话的**唯一**视觉证据。
    /// T4 断言检查的正是"中途确实超过 1"——去掉 overshoot 会立刻失败。
    /// </summary>
    public static float SpawnScale(float t, float fromScale)
    {
        float p = Clamp01(t);
        float from = fromScale < 0f ? 0f : fromScale;
        return from + (1f - from) * EaseOutBack(p);
    }

    /// <summary>
    /// 出场抬升：t=0 时整块立牌在 footY 下方 riseHeight 处（藏在地面下），t=1 时归位。
    /// 返回的是**相对归位位置的偏移**（负值 = 还在地下）。
    ///
    /// 【为什么要从地下开始，而不是从天上掉下来】
    /// 地下的部分会被地面挡住（立牌 shader 走透明、但仍做深度测试，不透明地面先画），
    /// 于是"冒出来"天然自带遮罩，不需要额外的裁剪逻辑 —— 一朵蘑菇破土而出的读感也正来自此。
    /// </summary>
    public static float SpawnRise(float t, float riseHeight)
    {
        float p = Clamp01(t);
        return (EaseOutCubic(p) - 1f) * riseHeight;
    }

    // ————————————————————————————————————————————————
    //  受击（左右晃 + 闪白，同一拍）
    // ————————————————————————————————————————————————

    /// <summary>
    /// 受击的左右摇摆角（度）。阻尼振荡：t=0 与 t=1 都必须回到 0，
    /// 中途正负交替，且**后半个周期的振幅必须小于前半个**（否则读起来像"一直在抖"而不是"挨了一下"）。
    ///
    /// 立牌被撞会左右晃 —— 这是"纸片"的物理直觉，也是立牌相对方块唯一多出来的表情。
    /// </summary>
    public static float HitSway(float t, float amplitude, float swings)
    {
        float p = Clamp01(t);
        if (p >= 1f) return 0f;                 // 结束必须是 0，不能留一个歪着的敌人

        float decay = 1f - p;                   // 线性衰减包络
        float phase = (float)(Math.Sin(2.0 * Math.PI * swings * p));
        return amplitude * decay * phase;
    }

    /// <summary>受击闪白的强度：0 = 原色，1 = 全白。与摇摆共用同一个进度，所以是同一拍。</summary>
    public static float HitFlash(float t)
    {
        float p = Clamp01(t);
        return 1f - p;
    }

    // ————————————————————————————————————————————————
    //  被击败（向后倒 → 淡出）
    // ————————————————————————————————————————————————

    /// <summary>
    /// 倒伏角度（度）：0 = 站着，90 = 平躺。
    /// **必须在前 fallFraction 段内倒完**，之后一直保持躺平 ——
    /// 因为下沉与淡出都从那一刻才开始。若让它一路倒到 t=1，
    /// 就会变成"一边淡出一边慢慢倒"，玩家看到的是一团半透明的东西在转，
    /// 而不是"它被打倒了，然后尸体消散"。
    ///
    /// 曲线用**加速**（EaseInQuad）—— 倒下去是重力在做事，先慢慢倾斜、再"啪"地拍下去。
    /// 匀速倒下会像电梯。
    /// </summary>
    public static float DeathFall(float t, float fallFraction)
    {
        float p = Clamp01(t);
        float f = Clamp01(fallFraction);

        float s = f <= 0f ? 1f : Clamp01(p / f);   // f=0 视为"瞬时倒完"，别除以零
        return 90f * EaseInQuad(s);
    }

    /// <summary>
    /// 倒下的同时往下沉一点（贴着地面消散），返回负的 y 偏移。
    /// 只在**后半段**才开始沉：先倒，再沉 —— 同时做会变成"缩进地里"，不像倒下。
    /// </summary>
    public static float DeathSink(float t, float sink, float fallFraction)
    {
        float p = Clamp01(t);
        float f = Clamp01(fallFraction);
        if (f >= 1f) return 0f;                 // 全程都在倒 = 没有留给下沉的时间
        if (p <= f) return 0f;

        float s = (p - f) / (1f - f);
        return -sink * EaseOutCubic(s);
    }

    /// <summary>
    /// 死亡淡出：前 fallFraction 段保持不透明（那段时间在倒），之后线性淡到 0。
    ///
    /// 【为什么先倒完再淡出】两个动作叠在一起，观感是"变透明了"，而不是"被打倒了"。
    /// 分开之后，玩家先看清"它倒了"，再让它消失 —— 击杀的因果才成立。
    /// </summary>
    public static float DeathFade(float t, float fallFraction)
    {
        float p = Clamp01(t);
        float f = Clamp01(fallFraction);
        if (p <= f) return 1f;
        if (f >= 1f) return 0f;

        return 1f - (p - f) / (1f - f);
    }

    // ————————————————————————————————————————————————
    //  血量（明暗 + 血条）
    // ————————————————————————————————————————————————

    /// <summary>
    /// 血量比例 → 明暗系数。满血 1.0，空血 minBrightness。
    /// **单调**：血越少越暗。这是立牌上唯一随血量变化的量 —— 几何一个字都不许动（见文件头）。
    /// </summary>
    public static float HpBrightness(float hpRatio, float minBrightness)
    {
        float r = Clamp01(hpRatio);
        float lo = Clamp01(minBrightness);
        return lo + (1f - lo) * r;
    }

    /// <summary>头顶血条该填多少（0~1）。maxHp<=0 时返回 0 —— 不能除以零。</summary>
    public static float BarFill(int hp, int maxHp)
    {
        if (maxHp <= 0) return 0f;
        float r = (float)hp / maxHp;
        return Clamp01(r);
    }

    /// <summary>血条前景的宽度：满宽 × 填充比。填充为 0 时宽度**不为负**（负宽度会让 quad 翻面）。</summary>
    public static float BarWidth(float fullWidth, float fill)
    {
        float w = fullWidth > 0f ? fullWidth : 0f;
        return w * Clamp01(fill);
    }

    // ————————————————————————————————————————————————
    //  内部工具
    // ————————————————————————————————————————————————

    /// <summary>
    /// 归一化到 **(−180, 180]**。
    /// 【区间为什么是左开右闭】180 与 −180 是同一个朝向，但它们在比较与插值里行为不同。
    /// 统一取 +180 这一侧，好处是"相机在正后方"给出的是一个稳定的 180，
    /// 而不是由 atan2 的 ±0 符号决定的正负（P1 就是被这一点咬过一次）。
    /// 【为什么不用 Math.IEEERemainder】它对 ±180 边界的处理依赖实现细节，
    /// 而这里要的是一条**确定**、可断言的规则。
    /// </summary>
    public static float Normalize180(float degrees)
    {
        float d = degrees % 360f;
        if (d > 180f) d -= 360f;
        if (d <= -180f) d += 360f;
        return d;
    }

    /// <summary>冲过头再收回。t=0→0，t=1→1，中途 &gt;1。</summary>
    private static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    private static float EaseOutCubic(float t)
    {
        float u = 1f - t;
        return 1f - u * u * u;
    }

    private static float EaseInQuad(float t)
    {
        return t * t;
    }

    private static float Clamp01(float v)
    {
        if (v < 0f) return 0f;
        if (v > 1f) return 1f;
        return v;
    }
}
