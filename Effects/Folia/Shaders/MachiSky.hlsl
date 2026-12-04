// Directional sky for the open ocean. Both the trace and the atmosphere use
// the same horizon and zenith colours.
static const float MachiSkyPower = .52;
static const float MachiCelestialRadius = .526 * 3.14159265 / 360;
static const float MachiDiskRadianceScale = 1 / (3.14159265 * sin(MachiCelestialRadius) * sin(MachiCelestialRadius));

float3 MachiSkyGradient(float3 direction, float3 horizon, float3 zenith)
{
    return lerp(horizon, zenith, pow(saturate(direction.y), MachiSkyPower));
}
