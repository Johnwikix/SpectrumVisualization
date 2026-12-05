// Directional sky for the open ocean. Both the trace and the atmosphere use
// the same horizon and zenith colours.
static const float MachiSkyPower = .52;
static const float MachiCelestialRadius = .526 * 3.14159265 / 360;
static const float MachiDiskRadianceScale = 1 / (3.14159265 * sin(MachiCelestialRadius) * sin(MachiCelestialRadius));

float3 MachiSkyGradient(float3 direction, float3 horizon, float3 zenith)
{
    return lerp(horizon, zenith, pow(saturate(direction.y), MachiSkyPower));
}

static const float OceanSkyFalloff = .20;
static const float OceanSkyFloor = .32;

float3 MachiOceanSkyLobe(float elevation, float radius, float3 horizon, float3 zenith)
{
    // Average both sides of the reflected horizon over the roughness lobe.
    float2 bounds = elevation + float2(-radius, radius);
    float2 ramp = saturate(1 + bounds / OceanSkyFalloff);
    float2 lowerIntegral = OceanSkyFloor * bounds + (1 - OceanSkyFloor)
        * (.5 * OceanSkyFalloff * ramp * ramp + max(0, bounds));
    float2 upperIntegral = pow(saturate(bounds), 1 + MachiSkyPower) / (1 + MachiSkyPower)
        + max(0, bounds - 1);
    float2 average = float2(lowerIntegral.y - lowerIntegral.x, upperIntegral.y - upperIntegral.x) / (2 * radius);
    return horizon * average.x + (zenith - horizon) * average.y;
}
