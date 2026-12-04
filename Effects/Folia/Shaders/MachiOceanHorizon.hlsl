static const float OceanCurvature = 1.0 / 6371000.0;
static const float OceanDetailStart = 92.0;
static const float OceanDetailEnd = 148.0;

float OceanCurvedHeight(float2 horizontalPosition)
{
    return -.5 * OceanCurvature * dot(horizontalPosition, horizontalPosition);
}

float OceanDistanceBlend(float radius)
{
    return smoothstep(OceanDetailStart, OceanDetailEnd, radius);
}

float3 OceanDistanceNormal(float2 horizontalPosition, float distance, float time)
{
    float2 slope = OceanCurvature * horizontalPosition;
    float waveWeight = 1 - smoothstep(260, 1300, distance);
    if (waveWeight > 0)
    {
        // Broad swells still affect reflection after the mesh displacement ends.
        // Their normals fade when the waves no longer span enough screen pixels.
        const float2 primary = float2(-.13, -.084);
        const float2 crossed = float2(-.072, .076);
        slope -= waveWeight * (.18 * primary * cos(dot(horizontalPosition, primary) - 1.26 * time)
            + .11 * crossed * cos(dot(horizontalPosition, crossed) - .93 * time + 2.4));
    }
    return normalize(float3(slope.x, 1, slope.y));
}

bool IntersectDistantOcean(float3 eye, float3 ray, out float distance)
{
    distance = 0;
    // The local parabola matches the ocean's Earth-scale curvature without
    // subtracting two squared planet radii in the ray intersection.
    float height = eye.y - OceanCurvedHeight(eye.xz);
    float fall = -ray.y - OceanCurvature * dot(eye.xz, ray.xz);
    float discriminant = fall * fall - 2 * OceanCurvature * dot(ray.xz, ray.xz) * height;
    if (height <= 0 || fall <= 0 || discriminant < 0) return false;
    // Use the near root in rationalized form. It also works for a vertical ray.
    distance = 2 * height / (fall + sqrt(discriminant));
    return true;
}

float3 OceanAerialPerspective(float3 water, float3 horizonSky, float distance, float haze)
{
    float air = exp(-max(0, distance - OceanDetailEnd) * (.00018 + .0009 * haze));
    return lerp(horizonSky * .95, water, air);
}
