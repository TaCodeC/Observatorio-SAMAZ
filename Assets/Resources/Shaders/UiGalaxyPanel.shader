// Translucent night-sky background for the observatory's cards (UiTheme.StylePanel): the card's
// own palette colour (deep purple by default), see-through, sprinkled with tiny points of light
// that twinkle like stars. Two layers: many faint specks and a few brighter ones. The stars live in
// canvas units, so they do not stretch with the card.
//
// Silhouettes. A plain card takes its rounded outline from its 9-sliced sprite, so masks,
// CanvasGroup fades and RectMask2D behave like the default UI shader. A card with a UiPanelShape
// component instead draws its outline here, as a distance field in the card's own units, crisp at
// any size and in one piece: the component sends the shape in TEXCOORD1-3 (kind 0 = sprite).
//   1 card    rounded rectangle
//   2 crest   rounded rectangle with a round bump in the middle of the top edge (the main menus;
//             the bump carries the four-pointed star)
//   3 book    a book's cover: square-ish spine left of the card with a darker band and a hinge,
//             page edges peeking out along the right and bottom (the information cards)
//   4 bubble  rounded rectangle with a tail under its middle (the card above the controller)
//   8 folder  rounded rectangle with the open section's tab growing out of its top edge (the
//             observatory's menu); the closed tabs are separate images
// The crest and the folder can carry a shooting star that runs around their edge.
//
// Cost per pixel: two star cells, a few hashes each, and one or two rounded boxes. Every shader
// drawn in the headset needs the single-pass stereo macros below, or it reaches one eye only.
Shader "Observatorio/UiGalaxyPanel"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _StarColor ("Star Colour", Color) = (0.95, 0.92, 1, 1)
        _PageColor ("Page Colour (book)", Color) = (0.8, 0.78, 0.95, 1)
        _EdgeColor ("Edge Comet Colour", Color) = (0.55, 0.85, 1, 0.9)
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
                // UiPanelShape: (x, y from the card's centre, half width, half height).
                float4 shapePosition : TEXCOORD1;
                // (kind, corner radius, a, b) and (c, d, -, -): see UiPanelShape.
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
                float2 canvasPosition : TEXCOORD2;
                float4 shapePosition : TEXCOORD3;
                float4 shapeA : TEXCOORD4;
                float4 shapeB : TEXCOORD5;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            fixed4 _StarColor;
            fixed4 _PageColor;
            fixed4 _EdgeColor;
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
                OUT.shapePosition = v.shapePosition;
                OUT.shapeA = v.shapeA;
                OUT.shapeB = v.shapeB;
                return OUT;
            }

            // One possible star per cell of the grid: rare (density), small (size, in cells), and
            // twinkling at its own pace between dim and bright.
            float StarLayer(float2 coord, float density, float size, float phase)
            {
                float2 cell = floor(coord);
                float seed = UiHash(cell + phase);
                float2 centre = float2(UiHash(cell + 17.0 + phase), UiHash(cell + 31.0 + phase)) * 0.6 + 0.2;
                float distanceToStar = length(frac(coord) - centre);
                float present = step(1.0 - density, seed);
                float twinkle = 0.3 + 0.7 * (0.5 + 0.5 * sin(_Time.y * _TwinkleSpeed * (0.6 + seed * 1.8) + seed * 60.0));
                float core = smoothstep(size, 0.0, distanceToStar);
                return present * twinkle * core * core;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                float2 coord = IN.canvasPosition / max(_StarCell, 1.0);
                // Many faint specks, and a sparser layer of brighter, slightly larger stars.
                float stars = StarLayer(coord, 0.16, 0.12, 0.0) * 0.55
                              + StarLayer(coord * 0.45 + 5.3, 0.12, 0.16, 11.0);
                half3 sky = IN.color.rgb + _StarColor.rgb * stars * _StarStrength;
                // A star shines through the glass a little more than the purple around it.
                half skyAlpha = saturate(_Opacity + stars * 0.4);

                float2 p = IN.shapePosition.xy;
                float2 halfSize = IN.shapePosition.zw;
                // Only a UiPanelShape vertex carries the marker: on a canvas that does not pass
                // TEXCOORD1-3 those inputs hold other data, and the card must keep its sprite.
                float kind = UiShaped(IN.shapeB) ? IN.shapeA.x : 0.0;
                float radius = IN.shapeA.y;
                float px = UiPixel(p);

                half3 rgb = sky;
                half alpha;
                float edge = 1e4;
                if (kind < 0.5)
                {
                    // No UiPanelShape: the sprite gives the outline.
                    alpha = (tex2D(_MainTex, IN.texcoord) + _TextureSampleAdd).a * skyAlpha;
                }
                else if (kind < 2.5 || kind > 7.5)
                {
                    float d = UiRoundBox(p, halfSize, radius.xxxx);
                    if (kind > 7.5)
                    {
                        // The folder: the open tab (centre a, half width b, height c, corners d)
                        // grows out of the top edge, joined by small rounded fillets.
                        float tabHeight = IN.shapeB.x;
                        float2 tabHalf = float2(IN.shapeA.w, tabHeight * 0.5 + 8.0);
                        float2 tabCentre = float2(IN.shapeA.z, halfSize.y + tabHeight * 0.5 - 8.0);
                        float tabRadius = IN.shapeB.y;
                        float tab = UiRoundBox(p - tabCentre, tabHalf, float4(tabRadius, 0.0, tabRadius, 0.0));
                        d = UiSmoothUnion(d, tab, 16.0);
                    }
                    else if (kind > 1.5)
                    {
                        // The crest: a disc of radius a whose centre is b above the top edge.
                        float bump = length(p - float2(0.0, halfSize.y + IN.shapeA.w)) - IN.shapeA.z;
                        d = UiSmoothUnion(d, bump, IN.shapeB.x);
                    }

                    alpha = UiInside(d, px) * skyAlpha;
                    edge = d;
                }
                else if (kind < 3.5)
                {
                    // The book: rounded on the opening side, nearly square on the spine, which
                    // is added left of the card's rectangle so the content keeps its place.
                    float spineRadius = IN.shapeA.z;
                    float spineWidth = IN.shapeA.w;
                    float depth = IN.shapeB.x;
                    float4 corners = float4(radius, radius, spineRadius, spineRadius);
                    float2 book = p + float2(spineWidth * 0.5, 0.0);
                    float2 bookHalf = halfSize + float2(spineWidth * 0.5, 0.0);
                    float cover = UiRoundBox(book, bookHalf, corners);
                    // The block of pages sits a little right of and below the cover.
                    float pages = UiRoundBox(book - float2(depth, -depth), bookHalf, corners);
                    float coverMask = UiInside(cover, px);
                    float pageMask = UiInside(pages, px) * (1.0 - coverMask);

                    // The spine: a darker band with two raised ribs and a hinge beside it.
                    float spineEdge = -halfSize.x;
                    float inSpine = 1.0 - smoothstep(spineEdge - px, spineEdge + px, p.x);
                    float rib = 1.0 - smoothstep(3.0 - px, 3.0 + px, abs(abs(p.y) - halfSize.y * 0.7));
                    half3 coverRgb = lerp(sky, sky * 0.5, inSpine);
                    coverRgb = lerp(coverRgb, _PageColor.rgb * 0.55, rib * inSpine * 0.7);
                    float hinge = 1.0 - smoothstep(0.75, 0.75 + px, abs(p.x - spineEdge - 4.0));
                    coverRgb = lerp(coverRgb, _PageColor.rgb, hinge * 0.35);

                    // Pages: paper with thin lines along the edge, in the cover's shadow near it.
                    float lines = 0.5 + 0.5 * cos(cover * 6.2832 / 4.5);
                    lines = lerp(lines, 0.5, saturate(px / 2.0 - 0.25));
                    half3 pageRgb = _PageColor.rgb * (0.78 + 0.22 * lines) * lerp(0.55, 1.0, saturate(cover / 5.0));

                    half coverAlpha = coverMask * skyAlpha;
                    half pageAlpha = pageMask * 0.94;
                    alpha = coverAlpha + pageAlpha;
                    rgb = (coverRgb * coverAlpha + pageRgb * pageAlpha) / max(alpha, 1e-4);
                }
                else
                {
                    // The bubble: a tail of width a and length b under the middle.
                    float d = UiRoundBox(p, halfSize, radius.xxxx);
                    float tailHalf = IN.shapeA.z * 0.5;
                    float bottom = -halfSize.y;
                    float tail = UiTriangle(p, float2(-tailHalf, bottom + 2.0), float2(tailHalf, bottom + 2.0), float2(0.0, bottom - IN.shapeA.w));
                    d = UiSmoothUnion(d, tail, 12.0);
                    alpha = UiInside(d, px) * skyAlpha;
                }

                // A shooting star running around the main menus' edge (UiPanelShape.edgeComet).
                if (kind > 0.5 && IN.shapeB.w > 0.5 && edge < 1e3)
                {
                    float comet = UiEdgeComet(edge, p, halfSize, _Time.y, px);
                    rgb = lerp(rgb, _EdgeColor.rgb, comet * _EdgeColor.a);
                    alpha = max(alpha, comet * _EdgeColor.a * UiInside(edge - 3.0, px));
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
