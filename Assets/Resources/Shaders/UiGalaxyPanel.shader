// Translucent night-sky background for the observatory's cards (UiTheme.StylePanel): the card's
// own palette colour (deep purple by default), see-through, sprinkled with tiny points of light
// that twinkle like stars. Two layers: many faint specks and a few brighter ones. The sprite still
// gives the rounded silhouette (9-sliced), so masks, CanvasGroup fades and RectMask2D behave like
// the default UI shader. The stars live in canvas units, so they do not stretch with the 9-slice.
//
// Cost per pixel: two star cells, a few hashes each. Every shader drawn in the headset needs the
// single-pass stereo macros below, or it reaches one eye only.
Shader "Observatorio/UiGalaxyPanel"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _StarColor ("Star Colour", Color) = (0.95, 0.92, 1, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.78
        _StarStrength ("Star Strength", Range(0, 2)) = 1
        _StarCell ("Star Cell (canvas units)", Float) = 18
        _TwinkleSpeed ("Twinkle Speed", Float) = 1.6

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
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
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

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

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
                float2 canvasPosition : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            fixed4 _StarColor;
            float _Opacity;
            float _StarStrength;
            float _StarCell;
            float _TwinkleSpeed;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                // UI vertices arrive in the canvas's own units: the pattern is fixed to the card.
                OUT.canvasPosition = v.vertex.xy;
                OUT.color = v.color * _Color;
                return OUT;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            // One possible star per cell of the grid: rare (density), small (size, in cells), and
            // twinkling at its own pace between dim and bright.
            float StarLayer(float2 coord, float density, float size, float phase)
            {
                float2 cell = floor(coord);
                float seed = Hash(cell + phase);
                float2 centre = float2(Hash(cell + 17.0 + phase), Hash(cell + 31.0 + phase)) * 0.6 + 0.2;
                float distanceToStar = length(frac(coord) - centre);
                float present = step(1.0 - density, seed);
                float twinkle = 0.3 + 0.7 * (0.5 + 0.5 * sin(_Time.y * _TwinkleSpeed * (0.6 + seed * 1.8) + seed * 60.0));
                float core = smoothstep(size, 0.0, distanceToStar);
                return present * twinkle * core * core;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                half shape = (tex2D(_MainTex, IN.texcoord) + _TextureSampleAdd).a;

                float2 coord = IN.canvasPosition / max(_StarCell, 1.0);
                // Many faint specks, and a sparser layer of brighter, slightly larger stars.
                float stars = StarLayer(coord, 0.16, 0.12, 0.0) * 0.55
                              + StarLayer(coord * 0.45 + 5.3, 0.12, 0.16, 11.0);
                half3 rgb = IN.color.rgb + _StarColor.rgb * stars * _StarStrength;
                // A star shines through the glass a little more than the purple around it.
                half alpha = saturate(_Opacity + stars * 0.4);

                fixed4 color = fixed4(rgb, shape * IN.color.a * alpha);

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
