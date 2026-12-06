namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaMachi
{
    // UvY.Z carries the fixture or sign tag. Keep the city's static HDR highlights and
    // the cruise's four color circuits on the same packed meshes.
    private const int NoNeonTag = -1;
    private const int NeonCoreFlag = 4; // Matches MachiTrace's packed flag.

    private static int FindNeonTag(string sceneId, in PackedVertex vertex) => (sceneId, vertex.Material) switch
    {
        ("konbini", 5) when vertex.Gain > 0 => vertex switch
        {
            // Both faces of the pole-mounted 24-hour lightbox.
            { X: > 1.06f and < 2.18f, Y: > 3.55f and < 4.60f, Z: > -5.96f and < -4.84f } => 0,
            _ => NoNeonTag,
        },
        ("kowloon", 5) when vertex.Gain > 0 => vertex switch
        {
            // The cyan corner of the rooftop sign's border.
            { X: > -.03f and < 2.43f, Y: > 6.62f and < 7.48f, Z: > -2.147f and < -2.145f } => NeonCoreFlag,
            _ => NoNeonTag,
        },
        ("station", 11) => vertex switch
        {
            // The left canopy column's diffuser.
            { Y: > 2.15f and < 2.99f, Z: > -1.906f and < -1.904f, X: > 1.98f and < 2.12f } => NeonCoreFlag,
            _ => NoNeonTag,
        },
        ("cruise", 11) => vertex switch
        {
            // Hull sheer-line, sky-bar fascia, tilted crown display rails, and funnel crest.
            { Y: < 2.30f } => 0,
            { X: > -8.70f and < -8.05f, Y: > 4.98f and < 5.15f } => 1,
            { X: > -2.16f and < 3.49f, Y: > 5.57f and < 7.63f, Z: > -.42f and < .89f } => 2,
            { X: > -7.28f and < -5.12f, Y: > 6.18f and < 7.30f } => 3 | NeonCoreFlag,
            _ => NoNeonTag,
        },
        _ => NoNeonTag,
    };
}
