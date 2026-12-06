using System;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaMachi
{
    // Each band carries a horizontal wave vector, amplitude and ship-relative phase.
    // The CPU fits the hull to the same incident swells that displace the DXR mesh.
    internal readonly record struct CruiseSea(Vector4 Primary, Vector4 Secondary, float Strength)
    {
        internal const float ShipSpeed = 3.0f;
        internal const float Gravity = 4.9f;

        internal static CruiseSea At(double time, float haze, float rain, float snow)
        {
            float strength = .88f - .38f * haze + .45f * rain + .24f * snow;
            // A quartering head sea and a weaker crossing swell.
            return new(Band(31, -.82f, -.572f, .43f, .75),
                Band(16.7f, -.965f, .262f, .195f, 2.38), strength);

            Vector4 Band(float wavelength, float dx, float dz, float amplitude, double initial)
            {
                float k = MathF.Tau / wavelength;
                double rate = ShipSpeed * k * dx - Math.Sqrt(Gravity * k);
                return new(k * dx, k * dz, amplitude * strength, (float)((initial + time * rate) % Math.Tau));
            }
        }

        internal Matrix4x4 HullTransform()
        {
            const float station = 7.8f, halfBeam = 1.85f;
            float bowPort = Height(station, -halfBeam), bowStarboard = Height(station, halfBeam);
            float aftPort = Height(-station, -halfBeam), aftStarboard = Height(-station, halfBeam);
            float midPort = Height(0, -halfBeam), midStarboard = Height(0, halfBeam);
            float heave = (bowPort + bowStarboard + aftPort + aftStarboard + 2 * (midPort + midStarboard)) / 8;
            float pitch = (bowPort + bowStarboard - aftPort - aftStarboard) / (4 * station);
            float roll = (bowPort + aftPort + 2 * midPort - bowStarboard - aftStarboard - 2 * midStarboard) / (8 * halfBeam);
            return Matrix4x4.CreateRotationX(.72f * roll) * Matrix4x4.CreateRotationZ(.82f * pitch)
                * Matrix4x4.CreateTranslation(0, heave, 0);
        }

        internal Matrix4x4 BuoyTransform(Vector2 position)
        {
            // Moorings follow the large swells. The submerged hull spans the
            // smaller wind crests resolved by the water mesh around the float.
            float radius = position.Length();
            float detail = 1 - FoliaPainter.Ease((radius - 92) / (148 - 92));
            float heave = detail * Height(position.X, position.Y) - radius * radius * (.5f / 6371000);
            const float halfBeam = .38f;
            float pitch = detail * (Height(position.X + halfBeam, position.Y) - Height(position.X - halfBeam, position.Y));
            float roll = detail * (Height(position.X, position.Y - halfBeam) - Height(position.X, position.Y + halfBeam));
            return Matrix4x4.CreateRotationX(roll) * Matrix4x4.CreateRotationZ(pitch)
                * Matrix4x4.CreateTranslation(position.X, heave, position.Y);
        }

        private float Height(float x, float z)
        {
            return Sample(Primary, x, z) + Sample(Secondary, x, z);

            static float Sample(Vector4 band, float x, float z)
            {
                float sine = MathF.Sin(band.X * x + band.Y * z + band.W);
                return band.Z * (sine + .22f * sine * sine - .11f);
            }
        }
    }
}
