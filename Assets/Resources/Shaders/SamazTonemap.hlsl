#ifndef SAMAZ_TONEMAP_INCLUDED
#define SAMAZ_TONEMAP_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

// In the headset the scene is drawn without URP's post-processing pass (VrRigController): its
// HDR intermediate, MSAA resolve and full-screen copy cost 2 to 4.4 ms on the Quest 3S, which is
// what render scale 1.4 needs. Each scene shader then applies the scene profile's tonemapping
// (Neutral) to its own output. The curve is almost linear in the dark (slope 1.06) and only
// compresses what is bright, so the light several shaders add on top of each other composes
// nearly as one pass would. 0 on desktop and in the Editor, where the pass runs. UI shaders do
// not call it: their colours are drawn as designed.
float _SamazInShaderTonemap;

half3 SamazTonemap(half3 colour)
{
    return _SamazInShaderTonemap > 0.5 ? (half3)NeutralTonemap(max((float3)colour, 0.0)) : colour;
}

#endif
