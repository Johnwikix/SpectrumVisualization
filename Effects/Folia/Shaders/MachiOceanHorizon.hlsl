float OceanHorizonBlend(float2 horizontalPosition, float farPlane)
{
    // Match the half extent of the outer ring in the cruise sea mesh.
    float meshEdge = max(abs(horizontalPosition.x), abs(horizontalPosition.y)) / 188.0;
    return smoothstep(.84, 1, max(meshEdge, farPlane));
}
