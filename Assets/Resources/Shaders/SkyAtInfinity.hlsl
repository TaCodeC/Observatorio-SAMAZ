#ifndef SAMAZ_SKY_AT_INFINITY_INCLUDED
#define SAMAZ_SKY_AT_INFINITY_INCLUDED

// The real sky is at optical infinity: both eyes see a star along the same direction. The
// vault is drawn 90 m away, where the eyes' 6 cm still give about 0.04° of disparity (a pixel
// on the Quest), so in the headset the stars read as a dome 90 m above the sea. Moving each
// point with the eye that renders it (by that eye's offset from the head centre) gives both
// eyes the head centre's view: no disparity, the sky at infinity. Where it falls on the sky,
// and its depth against nearby things (panels, controllers), are unchanged. Only points on the
// sky are moved (fading in from 15 to 30 m), so the beam and anything near the player keep
// their stereo depth. Use it on the world position just before the projection; on desktop it
// does nothing.
#if defined(USING_STEREO_MATRICES)
float3 SamazHeadCenterWS()
{
    return (unity_StereoWorldSpaceCameraPos[0] + unity_StereoWorldSpaceCameraPos[1]) * 0.5;
}

// 0 near the player, 1 on the sky.
float SamazSkyFar(float3 positionWS, float3 headCenter)
{
    return smoothstep(15.0, 30.0, distance(positionWS, headCenter));
}
#endif

float3 SamazSkyAtInfinity(float3 positionWS)
{
#if defined(USING_STEREO_MATRICES)
    float3 headCenter = SamazHeadCenterWS();
    float3 eyeOffset = unity_StereoWorldSpaceCameraPos[unity_StereoEyeIndex] - headCenter;
    return positionWS + eyeOffset * SamazSkyFar(positionWS, headCenter);
#else
    return positionWS;
#endif
}

// For shaders that trace a ray per pixel from the camera through the unmoved world position
// (passed on from the vertex stage): where that ray starts so it matches the moved geometry,
// the head centre on the sky and the eye itself near the player.
float3 SamazSkyRayOrigin(float3 positionWS)
{
    float3 eye = GetCameraPositionWS();
#if defined(USING_STEREO_MATRICES)
    float3 headCenter = SamazHeadCenterWS();
    return lerp(eye, headCenter, SamazSkyFar(positionWS, headCenter));
#else
    return eye;
#endif
}

#endif
