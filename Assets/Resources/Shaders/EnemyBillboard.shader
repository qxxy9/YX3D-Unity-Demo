// yx3d · 敌人立牌着色器（URP / Unlit / 透明 / 双面）
//
// 【为什么不用 URP 自带的 Unlit】
// 自带的 "Universal Render Pipeline/Unlit" 要变成透明，得在运行时改一堆东西：
// _Surface、_Blend、_SrcBlend、_DstBlend、_ZWrite，外加手动打开 _SURFACE_TYPE_TRANSPARENT 关键字。
// 少做一步的表现是"立牌底色发黑/不透明"——而且它不会报错，只会看起来不对。
// 立牌只需要一件事：把贴图原样（带 alpha）画上去。那就该有一个只为这件事存在的 shader。
//
// 【三件事，每件都对应图层里一个真实的动作】
//   _BaseColor.rgb  ← 血量明暗（EnemyBillboardMath.HpBrightness）
//   _BaseColor.a    ← 死亡淡出（DeathFade）
//   _Flash          ← 受击闪白（HitFlash）：往白色插值，而不是乘白色
// 三者都通过 MaterialPropertyBlock 逐敌人设置，所以**全场共用一份材质**，不会为每个敌人生成材质实例。
//
// 【为什么 Cull Off（双面）】
// 立牌从侧面看本该是一片纸，但战斗时相机只会正对或略偏。关掉背面剔除，
// 玩家绕到侧后时看到的是同一张贴图（镜像），而不是一块凭空消失的空洞 —— 观感上更"结实"。
//
// 【为什么 ZWrite Off 但仍保留 ZTest】
// 透明物体写深度会挡住它后面的其它透明物体（血条、别的敌人），所以关掉写入。
// 但**深度测试要留着**：出场时立牌从地下冒出来，靠的就是地面 mesh 先画把地下那段挡住。
// 一旦把 ZTest 也关了，敌人会隔着地板露出来。
//
// 【为什么要有 _Cutoff】
// 贴图四角是完全透明的区域。不裁掉它们，这些透明像素照样会参与混合排序，
// 多敌并排时会出现"看不见的方块挡住了前面的敌人"。裁一个极小的阈值即可。

Shader "yx3d/EnemyBillboard"
{
    Properties
    {
        [MainTexture] _BaseMap ("立牌贴图", 2D) = "white" {}
        [MainColor]   _BaseColor ("染色（明暗 × 不透明度）", Color) = (1, 1, 1, 1)
        _Flash ("闪白强度", Range(0, 1)) = 0
        _Cutoff ("Alpha 裁剪阈值", Range(0, 0.5)) = 0.02
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            // 全部 material 属性放进 UnityPerMaterial，SRP Batcher 才会认这个 shader
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                half   _Flash;
                half   _Cutoff;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);

                // 明暗：直接在贴图上乘，而不是重新着色 —— 血量低只是"暗下去"，不能偏色
                half3 rgb = tex.rgb * _BaseColor.rgb;

                // 闪白必须是"往白里插值"。乘白色等于没变化，那会让受击反馈彻底消失
                rgb = lerp(rgb, half3(1.0h, 1.0h, 1.0h), _Flash);

                half a = tex.a * _BaseColor.a;

                clip(a - _Cutoff);

                return half4(rgb, a);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
