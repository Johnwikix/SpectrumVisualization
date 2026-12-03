using System;
using System.Buffers.Text;

namespace WinExSpectrumTest.Effects.Folia;

internal static class FoliaPlanNumber
{
    // The original planner received Utf8JsonWriter's shortest representation of each Single.
    // Widening the binary float directly changes decisions at wrapping and geometry boundaries.
    internal static double FromSingle(float value)
    {
        if (value == MathF.Truncate(value))
            return value;
        Span<byte> digits = stackalloc byte[32];
        if (!Utf8Formatter.TryFormat(value, digits, out int length)
            || !Utf8Parser.TryParse(digits[..length], out double result, out int consumed) || consumed != length)
            throw new ArgumentOutOfRangeException(nameof(value));
        return result;
    }

    internal static float ToSingle(double value)
    {
        float rounded = (float)value;
        if (value == 0) return 0;
        if (value == rounded) return rounded;
        float neighbor = value > rounded ? MathF.BitIncrement(rounded) : MathF.BitDecrement(rounded);
        if (value != ((double)rounded + neighbor) / 2) return rounded;

        // At a Float32 midpoint, the original JSON's shortest decimal determines the rounding direction.
        Span<byte> digits = stackalloc byte[32];
        if (Utf8Formatter.TryFormat(value, digits, out int length) &&
            Utf8Parser.TryParse(digits[..length], out float fromDigits, out int consumed) && consumed == length)
            return fromDigits;
        return rounded;
    }
}
