// The paper of the information cards (UiTheme.StyleNotebook): an astronomer's notebook. A sheet
// of blue-white paper with a faint blue grid, small crosses at every fourth line and a fine
// grain, punched along its left edge for the binder's rings; behind it a page and a board, each
// its own image a little deeper in the room. The outline comes from UiPanelShape in TEXCOORD1-3
// (see UiGalaxyPanel.shader), in the card's own units:
//   5 sheet  the top page: rounded corners, the bottom right one much rounder, a margin of
//            a units left of the card's rectangle with ring holes every b units
//   6 layer  a page or the board behind it: the same outline in one colour, its edge shaded
//   7 tab    a section tab: rounded top corners, square bottom
// The image's colour tints the paper, so the pages behind can be a little darker. Every shader
// drawn in the headset needs the single-pass stereo macros below, or it reaches one eye only.
Shader "Observatorio/UiPaper"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _GridColor ("Grid Colour", Color) = (0.35, 0.5, 0.9, 0.2)
        _GridCell ("Grid Cell (canvas units)", Float) = 36
        _Grain ("Grain", Range(0, 0.2)) = 0.045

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
            #pragma target 3.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            #include "UiShapes.hlsl"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 shapePosition : TEXCOORD1;
                float4 shapeA : TEXCOORD2;
                float4 shapeB : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                float4 shapePosition : TEXCOORD2;
                float4 shapeA : TEXCOORD3;
                float4 shapeB : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            fixed4 _GridColor;
            float _GridCell;
            float _Grain;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = v.texcoord;
                OUT.color = v.color * _Color;
                OUT.shapePosition = v.shapePosition;
                OUT.shapeA = v.shapeA;
                OUT.shapeB = v.shapeB;
                return OUT;
            }

            // Thin lines every cell, faded out when they would be thinner than a pixel.
            float GridLines(float2 q, float cell, float px)
            {
                float2 f = abs(frac(q / cell + 0.5) - 0.5) * cell;
                float width = 0.7;
                float2 lines = 1.0 - smoothstep(width, width + px, f);
                return max(lines.x, lines.y);
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                float2 p = IN.shapePosition.xy;
                float2 halfSize = IN.shapePosition.zw;
                float kind = UiShaped(IN.shapeB) ? IN.shapeA.x : 0.0;
                float radius = IN.shapeA.y;
                float px = UiPixel(p);
                half3 rgb = IN.color.rgb;
                half alpha = 1.0;

                if (kind < 4.5)
                {
                    // No UiPanelShape: the sprite gives the outline.
                    alpha = (tex2D(_MainTex, IN.texcoord) + _TextureSampleAdd).a;
                }
                else if (kind < 6.5)
                {
                    // Sheet and layer share their outline: the ring margin added on the left,
                    // the bottom right corner swept round like a turned page.
                    float margin = IN.shapeA.z;
                    float2 q = p + float2(margin * 0.5, 0.0);
                    float2 qHalf = halfSize + float2(margin * 0.5, 0.0);
                    float sweep = IN.shapeB.x;
                    float d = UiRoundBox(q, qHalf, float4(radius, sweep, radius, radius));
                    alpha = UiInside(d, px);

                    // A little darker along the edge: the paper's thickness.
                    rgb *= lerp(0.86, 1.0, saturate(-d / 5.0));
                    // Grain: paper fibres, fixed to the card.
                    float grain = UiHash(floor(p * 0.9)) - 0.5;
                    rgb *= 1.0 + grain * _Grain;

                    if (kind < 5.5)
                    {
                        // The grid, measured from the top left of the writing area so it does
                        // not crawl when the card grows downwards.
                        float cell = max(IN.shapeB.y, 8.0);
                        float2 g = float2(p.x + halfSize.x, halfSize.y - p.y);
                        float grid = GridLines(g, cell, px);
                        // Small crosses where every fourth line meets.
                        float2 c = abs(frac(g / (cell * 4.0) + 0.5) - 0.5) * cell * 4.0;
                        float crossMark = (1.0 - smoothstep(0.9, 0.9 + px, min(c.x, c.y))) * step(max(c.x, c.y), 7.0);
                        float ink = saturate(grid * 0.55 + crossMark);
                        // The grid fades out towards the ring margin and the edge.
                        ink *= saturate((p.x + halfSize.x) / 12.0) * saturate(-d / 10.0);
                        rgb = lerp(rgb, _GridColor.rgb, ink * _GridColor.a);

                        // The binder's holes: see-through, with a shadow on their upper side.
                        float spacing = max(IN.shapeA.w, 40.0);
                        float holeX = -halfSize.x - margin * 0.5;
                        float row = (halfSize.y - p.y - spacing * 0.55) / spacing;
                        float holeY = halfSize.y - spacing * 0.55 - round(row) * spacing;
                        float inRange = step(-0.5, round(row)) * step(holeY, halfSize.y - spacing * 0.3) * step(-halfSize.y + spacing * 0.3, holeY);
                        float hole = length(p - float2(holeX, holeY)) - 10.0;
                        float shade = saturate(1.0 - (hole) / 4.0) * saturate((p.y - holeY) / 10.0 + 0.5);
                        rgb *= 1.0 - 0.35 * shade * inRange;
                        alpha *= 1.0 - UiInside(hole, px) * inRange;
                    }
                }
                else
                {
                    // A section tab: rounded on top, square at the bottom, darker towards it.
                    float d = UiRoundBox(p, halfSize, float4(radius, 0.0, radius, 0.0));
                    alpha = UiInside(d, px);
                    rgb *= lerp(0.88, 1.0, saturate(-d / 5.0));
                    float grain = UiHash(floor(p * 0.9)) - 0.5;
                    rgb *= 1.0 + grain * _Grain;
                }

                fixed4 color = fixed4(rgb, alpha * IN.color.a);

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
