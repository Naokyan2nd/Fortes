// ボタンの上に加算で重ねる全息影像ふうの層。
// ボタンと同じスプライトの形の中だけに、流れる走査線と、左右で色のずれた縁（青 / 桃）を描く。
Shader "UI/HologramButton"
{
    Properties
    {
        _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (0.4, 0.95, 1, 1)

        _ScanLines ("Scan Lines Per Screen Height", Float) = 190
        _ScanSpeed ("Scan Scroll Speed", Float) = 0.6
        _ScanIntensity ("Scan Intensity", Range(0, 1)) = 0.16
        _FringePixels ("Fringe Width (texels)", Float) = 3
        _FringeIntensity ("Fringe Intensity", Range(0, 2)) = 0.55
        _BaseGlow ("Base Glow", Range(0, 1)) = 0.05
        _CyanColor ("Fringe Cyan", Color) = (0.3, 0.95, 1, 1)
        _MagentaColor ("Fringe Magenta", Color) = (1, 0.3, 0.85, 1)

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255

        _ColorMask ("Color Mask", Float) = 15
        _ClipRect ("Clip Rect", Vector) = (-32767, -32767, 32767, 32767)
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
        Blend SrcAlpha One
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile __ UNITY_UI_CLIP_RECT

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
                float4 screenPos : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float _ScanLines;
            float _ScanSpeed;
            float _ScanIntensity;
            float _FringePixels;
            float _FringeIntensity;
            float _BaseGlow;
            fixed4 _CyanColor;
            fixed4 _MagentaColor;

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.worldPosition = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.screenPos = ComputeScreenPos(o.vertex);
                o.texcoord = v.texcoord;
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float alpha = (tex2D(_MainTex, i.texcoord) + _TextureSampleAdd).a;
                float2 screen = i.screenPos.xy / max(i.screenPos.w, 1e-5);

                // 走査線：画面の高さに対して一定本数、ゆっくり上へ流れる細い明るい線
                float scanPhase = (screen.y + _Time.y * _ScanSpeed / _ScanLines) * _ScanLines;
                float scan = pow(0.5 + 0.5 * sin(scanPhase * 6.2831853), 8.0);

                // 縁の色ずれ：左右にずらした形との差で、左の縁を青、右の縁を桃に光らせる
                float2 offset = float2(_MainTex_TexelSize.x * _FringePixels, 0.0);
                float alphaRight = tex2D(_MainTex, i.texcoord + offset).a;
                float alphaLeft = tex2D(_MainTex, i.texcoord - offset).a;
                float cyanEdge = saturate(alpha - alphaLeft);
                float magentaEdge = saturate(alpha - alphaRight);

                float3 glow = i.color.rgb * (_BaseGlow + _ScanIntensity * scan);
                glow += _CyanColor.rgb * cyanEdge * _FringeIntensity;
                glow += _MagentaColor.rgb * magentaEdge * _FringeIntensity;

                half4 color = half4(glow, alpha * i.color.a);

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(i.worldPosition.xy, _ClipRect);
                #endif

                return color;
            }
            ENDCG
        }
    }
}
