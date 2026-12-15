Shader "Observatorio/StarBillboardURP"
{
    Properties
    {
        _GlobalIntensity ("Global Intensity", Float) = 1.0
        _FaintStarIntensity ("Faint Star Intensity", Float) = 0.09
        _SaturationBrightness ("Saturation Brightness", Float) = 5
        _CoreSigmaDegrees ("Core Sigma Degrees", Float) = 0.026
        _GlareThreshold ("Glare Threshold", Float) = 20
        _GlareStrength ("Glare Strength", Float) = 0.04
        _GlareRadiusDegrees ("Glare Radius Degrees", Float) = 0.14
        _PerceptualExponent ("Perceptual Exponent", Float) = 0.62
        _TwinkleStrength ("Twinkle Strength", Range(0, 1)) = 0.08
        _TwinkleSpeed ("Twinkle Speed", Float) = 1.1
        _SizeMultiplier ("Size Multiplier", Float) = 1
        _PixelPrefilter ("Pixel Prefilter (sigma in pixels)", Float) = 0
        _SkyCenter ("Sky Center", Vector) = (0, 0, 0, 0)
        _HorizonClipEnabled ("Horizon Clip Enabled", Float) = 0
        _HorizonClipHeight ("Horizon Clip Height", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "StarBillboard"
            Tags { "LightMode" = "UniversalForward" }

            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "SamazTonemap.hlsl"

            #include "SkyAtInfinity.hlsl"
            #include "SkyAtmosphere.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _GlobalIntensity;
                float _FaintStarIntensity;
                float _SaturationBrightness;
                float _CoreSigmaDegrees;
                float _GlareThreshold;
                float _GlareStrength;
                float _GlareRadiusDegrees;
                float _PerceptualExponent;
                float _TwinkleStrength;
                float _TwinkleSpeed;
                float _SizeMultiplier;
                float _PixelPrefilter;
                float4 _SkyCenter;
                float _HorizonClipEnabled;
                float _HorizonClipHeight;
            CBUFFER_END

            // _StarColor: rgb = B-V chromaticity scaled to unit luminance, a = perceived brightness
            // relative to the faintest drawn star. _StarTwinkle: x = phase seed, y = quad half-size
            // in degrees before _SizeMultiplier.
            UNITY_INSTANCING_BUFFER_START(StarProps)
                UNITY_DEFINE_INSTANCED_PROP(float4, _StarColor)
                UNITY_DEFINE_INSTANCED_PROP(float4, _StarTwinkle)
            UNITY_INSTANCING_BUFFER_END(StarProps)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                float4 twinkle : TEXCOORD1;
                float3 centerOS : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                // rgb = chromaticity with atmospheric reddening, a = perceived brightness after extinction.
                half4 color : COLOR;
                float twinkleSeed : TEXCOORD1;
                float horizonDistance : TEXCOORD2;
                float halfAngleDegrees : TEXCOORD3;
                // x = scintillation amplitude, y = chromatic phase spread (both grow with air mass).
                float2 scintillation : TEXCOORD4;
                // Angular size of one pixel at the centre of the view, in degrees.
                float pixelDegrees : TEXCOORD5;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

#if defined(UNITY_INSTANCING_ENABLED)
                float4 starTwinkle = UNITY_ACCESS_INSTANCED_PROP(StarProps, _StarTwinkle);
#else
                float4 starTwinkle = input.twinkle;
#endif
                // The core is prefiltered by a Gaussian _PixelPrefilter pixels wide (the headset:
                // see Frag), so the quad grows to keep 3.2 of the wider sigma inside it.
                // Clamped in case the screen size is ever unset (a blur of degrees instead of pixels).
                // _ScaledScreenParams: the pixels actually rendered, smaller than the eye texture
                // while Meta's dynamic resolution draws into a sub-rect of it.
                float pixelDegrees = min(degrees(2.0 / max(abs(GetViewToHClipMatrix()[1][1]) * _ScaledScreenParams.y, 1.0)), 0.2);
                float halfAngleDegrees = starTwinkle.y * _SizeMultiplier;
                float prefilterExtent = 3.2 * _PixelPrefilter * pixelDegrees;
                float grownHalfAngle = sqrt(halfAngleDegrees * halfAngleDegrees + prefilterExtent * prefilterExtent);
                float quadScale = _SizeMultiplier * grownHalfAngle / max(halfAngleDegrees, 1e-6);
#if defined(UNITY_INSTANCING_ENABLED)
                float3 positionOS = input.positionOS.xyz * quadScale;
                float3 centerWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                float4 starColor = UNITY_ACCESS_INSTANCED_PROP(StarProps, _StarColor);
#else
                float3 positionOS = input.centerOS + (input.positionOS.xyz - input.centerOS) * quadScale;
                float3 centerWS = TransformObjectToWorld(input.centerOS);
                float4 starColor = input.color;
#endif

                float3 worldPosition = TransformObjectToWorld(positionOS);
                output.horizonDistance = worldPosition.y - _HorizonClipHeight;
                output.positionHCS = TransformWorldToHClip(SamazSkyAtInfinity(worldPosition + _SkyCenter.xyz));
                output.uv = input.uv;
                output.twinkleSeed = starTwinkle.x;
                output.halfAngleDegrees = grownHalfAngle;
                output.pixelDegrees = pixelDegrees;

                // Positions are relative to the sky centre, so the quad centre is the star's direction.
                float airMass = SamazAirMassForDirection(normalize(centerWS));
                float3 transmission = SamazTransmission(airMass);
                // Magnitudes are luminance-like, so the green (V) channel sets the brightness and the
                // channel ratios carry the reddening of low stars.
                float perceivedBrightness = starColor.a * pow(max(transmission.g, 1e-6), _PerceptualExponent);
                output.color = half4(starColor.rgb * transmission / max(transmission.g, 1e-6), perceivedBrightness);
                // Young (1967): the scintillation index grows as X^1.5 near the zenith; it saturates
                // a few air masses down, which the clamp keeps from exploding at the horizon.
                output.scintillation = float2(
                    _TwinkleStrength * min(pow(airMass, 1.5), 5.0),
                    saturate((airMass - 1.5) / 6.0) * 1.4
                );
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                if (_HorizonClipEnabled > 0.5)
                {
                    clip(input.horizonDistance);
                }

                float2 centeredUv = input.uv * 2.0 - 1.0;
                float radiusUv = length(centeredUv);
                clip(1.0 - radiusUv);
                float radiusDegrees = radiusUv * input.halfAngleDegrees;

                // Past the saturation point the surplus mostly widens the core (area ∝ s^0.75) and only
                // slightly raises its peak (∝ s^0.25), so the integrated light stays proportional to
                // the perceived brightness while bright stars read as larger, not just whiter.
                float brightness = input.color.a;
                float surplus = max(1.0, brightness / _SaturationBrightness);
                float sigma = _CoreSigmaDegrees * _SizeMultiplier * pow(surplus, 0.375);
                float peak = _FaintStarIntensity * min(brightness, _SaturationBrightness) * pow(surplus, 0.25);
                // The core as a pixel sees it: convolved with a Gaussian _PixelPrefilter pixels wide,
                // with the same total light. In the headset the faint stars' cores are only about
                // 1.6 pixels across; sampled at each pixel's centre they came out as single hard
                // pixels that flickered from one pixel to four as the head moved.
                float prefilter = _PixelPrefilter * input.pixelDegrees;
                float sigmaSquared = sigma * sigma + prefilter * prefilter;
                float core = peak * (sigma * sigma / sigmaSquared) * exp(-0.5 * (radiusDegrees * radiusDegrees) / sigmaSquared);

                // Glare: light scattered inside the observer's eye around very bright points
                // (Spencer et al. 1995). Smooth and radial; telescopes' diffraction spikes are omitted.
                float glareRadius = _GlareRadiusDegrees * _SizeMultiplier;
                float glareProfile = pow(1.0 + (radiusDegrees * radiusDegrees) / (glareRadius * glareRadius), -1.5);
                float glare = _GlareStrength * _FaintStarIntensity * max(0.0, brightness - _GlareThreshold) * glareProfile;

                float window = saturate(1.0 - radiusUv * radiusUv);
                float light = (core + glare) * window * window;

                float t = _Time.y * _TwinkleSpeed;
                float seed = input.twinkleSeed * 6.2831853;
                float3 phase = seed + float3(-1.0, 0.0, 1.0) * input.scintillation.y;
                float3 noise = 0.55 * sin(t + phase)
                    + 0.30 * sin(t * 2.31 + phase * 1.7 + 1.3)
                    + 0.15 * sin(t * 4.73 + phase * 2.9 + 2.1);
                float3 twinkle = max(0.2, 1.0 + noise * input.scintillation.x);

                half3 rgb = input.color.rgb * twinkle * (light * _GlobalIntensity);
                return half4(SamazTonemap(rgb), 1.0);
            }
            ENDHLSL
        }
    }
}
