#ifndef SAMAZ_SKY_ATMOSPHERE_INCLUDED
#define SAMAZ_SKY_ATMOSPHERE_INCLUDED

// Atmosphere shared by the star points and the sky background, so both fade and redden by
// exactly the same amount. SkyBackgroundRenderer sets these globals; with no renderer in the
// scene they stay zero and the sky is drawn as seen from above the atmosphere.
// The formulas mirror Samaz.Observatory.Astronomy.AtmosphericOptics; keep both in sync.
float _SamazAtmosphereEnabled;
// Extinction in magnitudes per air mass for the R, G (V band) and B channels.
float4 _SamazExtinctionRgb;

// Kasten and Young (1989) relative air mass from the sine of the altitude.
float SamazAirMass(float sinAltitude)
{
    float altitudeDegrees = degrees(asin(saturate(sinAltitude)));
    return 1.0 / (saturate(sinAltitude) + 0.50572 * pow(altitudeDegrees + 6.07995, -1.6364));
}

// Air mass along a direction in the local frame (+Y is the zenith). 1 without an atmosphere.
float SamazAirMassForDirection(float3 direction)
{
    return _SamazAtmosphereEnabled > 0.5 ? SamazAirMass(direction.y) : 1.0;
}

// Fraction of light that survives the path: 10^(-0.4 k X) for each channel.
float3 SamazTransmission(float airMass)
{
    if (_SamazAtmosphereEnabled < 0.5)
    {
        return float3(1.0, 1.0, 1.0);
    }

    return exp2(-0.4 * 3.32192809 * _SamazExtinctionRgb.rgb * airMass);
}

#endif
