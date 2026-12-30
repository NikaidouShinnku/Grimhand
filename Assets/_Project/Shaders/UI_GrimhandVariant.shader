Shader "UI/GrimhandVariant"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _HighColor ("Bright Tone", Color) = (1,0.4,0.2,1)
        _MidColor ("Middle Tone", Color) = (0.8,0.2,0.1,1)
        _LowColor ("Dark Tone", Color) = (0.2,0,0.05,1)
        _Strength ("Strength", Range(0,1)) = 0.78
        _Pulse ("Highlight Pulse", Range(0,0.5)) = 0.1

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            half4 _HighColor;
            half4 _MidColor;
            half4 _LowColor;
            half _Strength;
            half _Pulse;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float4 _MainTex_ST;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                OUT.color = v.color * _Color;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                half4 color = tex2D(_MainTex, IN.texcoord) + _TextureSampleAdd;
                half3 source = color.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                source = LinearToGammaSpace(source);
                #endif

                // 按明暗重新上色：暗、中、亮各一个颜色，保留原画的描边和层次
                half peak = max(source.r, max(source.g, source.b));
                half tone = saturate(dot(source, half3(0.3, 0.59, 0.11)) * 0.65 + peak * 0.35);
                half3 graded = tone < 0.45
                    ? lerp(_LowColor.rgb, _MidColor.rgb, tone / 0.45)
                    : lerp(_MidColor.rgb, _HighColor.rgb, saturate((tone - 0.45) / 0.45));
                graded *= saturate(tone * 3.4);
                graded *= 1 + _Pulse * sin(_Time.y * 2.4 + IN.texcoord.y * 5) * tone;
                source = saturate(lerp(source, graded, _Strength));

                #ifndef UNITY_COLORSPACE_GAMMA
                source = GammaToLinearSpace(source);
                #endif
                color.rgb = source;
                color *= IN.color;

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif

                return color;
            }
            ENDCG
        }
    }
}
