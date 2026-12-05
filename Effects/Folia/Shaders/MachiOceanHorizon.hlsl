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

// WindSea distributes each band's normal energy between resolved slopes and this variance.
float OceanWindSlopeVariance(float seaStrength)
{
    // Sum of .29 * (2*pi*amplitude / wavelength)^2 over the six wind bands.
    return .04198153 * seaStrength * seaStrength;
}

float OceanRoughness(float windSlopeVariance, float rain)
{
    float base = .105 + .045 * saturate(rain);
    float alpha = base * base;
    return sqrt(sqrt(alpha * alpha + max(0, windSlopeVariance)));
}

float OceanWaveFootprint(float2 waveVector, float3 direction, float3 meanNormal, float pixelWidth)
{
    float3 gradient = float3(waveVector.x, 0, waveVector.y);
    // Differentiate the phase after projecting the ray cone onto the water.
    // Waves across the line of sight can still be resolved at grazing angles.
    float3 projected = gradient - meanNormal * (dot(gradient, -direction) / max(.0001, dot(meanNormal, -direction)));
    return pixelWidth * length(projected) / 6.2831853;
}

float3 OceanDistanceNormal(float2 position, float3 direction, float distance, float pixelAngle, float time, float seaStrength)
{
    float3 mean = normalize(float3(OceanCurvature * position.x, 1, OceanCurvature * position.y));
    // Two crossing swells, with phase variation that breaks long straight bands.
    const float2 head = float2(-.1662, -.1159);
    const float2 crossing = float2(-.3631, .0986);
    const float2 modHead = float2(.063, -.121);
    const float2 modCrossing = float2(.042, .085);
    float2 modulation = float2(dot(position, modHead), dot(position, modCrossing)) + float2(.36, -.41) * time;
    float2 modDerivative = 1.2 * cos(modulation);
    float2 headGradient = head + modDerivative.x * modHead;
    float2 crossingGradient = crossing + modDerivative.y * modCrossing;
    float footprint = distance * pixelAngle;
    float2 cycles = float2(OceanWaveFootprint(headGradient, direction, mean, footprint),
        OceanWaveFootprint(crossingGradient, direction, mean, footprint));
    float2 weight = 1 - smoothstep(.18, .48, cycles);
    if (max(weight.x, weight.y) <= 0) return mean;

    float2 phase = float2(dot(position, head), dot(position, crossing))
        - float2(1.495, 2.449) * time + float2(.75, 2.38) + 1.2 * sin(modulation);
    float2 amplitude = float2(.30, .11) * seaStrength * weight;
    float2 slope = amplitude.x * cos(phase.x) * headGradient + amplitude.y * cos(phase.y) * crossingGradient;
    return normalize(float3(mean.x - slope.x, mean.y, mean.z - slope.y));
}

// The local parabola matches the ocean's Earth-scale curvature without
// subtracting two squared planet radii near the tangent.
float OceanHorizonMargin(float3 eye, float3 ray)
{
    float height = eye.y - OceanCurvedHeight(eye.xz);
    float fall = -ray.y - OceanCurvature * dot(eye.xz, ray.xz);
    return fall - sqrt(2 * OceanCurvature * dot(ray.xz, ray.xz) * max(0, height));
}

bool IntersectDistantOcean(float3 eye, float3 ray, out float distance)
{
    distance = 0;
    float height = eye.y - OceanCurvedHeight(eye.xz);
    float fall = -ray.y - OceanCurvature * dot(eye.xz, ray.xz);
    float tangent = sqrt(2 * OceanCurvature * dot(ray.xz, ray.xz) * max(0, height));
    if (height <= 0 || fall <= 0 || fall < tangent) return false;
    float discriminant = (fall - tangent) * (fall + tangent);
    // Use the near root in rationalized form. It also works for a vertical ray.
    distance = 2 * height / (fall + sqrt(discriminant));
    return true;
}

float OceanAirTransmittance(float distance, float haze)
{
    // Light accumulates over the entire path through the marine boundary layer.
    // The clear marine air preset corresponds to about 8 km meteorological visibility.
    return exp(-distance * (.00048 + .0012 * haze));
}

float3 OceanAirRadiance(float3 horizon, float haze, float daylight)
{
    return horizon * lerp(1, 1.35 - .4 * daylight, smoothstep(.08, .42, haze));
}
