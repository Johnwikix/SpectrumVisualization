using System;
using System.IO;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Text.Json;
using Jint;
using Jint.Native;
using Jint.Runtime.Interop;

namespace WinExSpectrumTest.Effects.Folia;

internal static partial class FoliaSourcePlanner
{
    internal sealed record PendoloResult(float[] Mesh, string Parts);
    private const long PendoloCacheBytes = 4 * 1024 * 1024;
    private static (string Input, PendoloResult Result)? _pendoloResult, _previousPendoloResult;

    private static void ClearPendoloResult()
    {
        _pendoloResult = _previousPendoloResult = null;
    }

    internal static string CreatePendoloInput(float width, float height, Vector3[]? palette)
    {
        // The original clockwork builder reads only viewport and these theme colors.
        // Lyric/title/seed changes must not invalidate identical mechanical geometry.
        using var input = new MemoryStream();
        using (var writer = new Utf8JsonWriter(input))
        {
            writer.WriteStartObject();
            // The source uses width only to derive the gear radius together with height.
            writer.WriteNumber("width", Math.Min(width, height));
            writer.WriteNumber("height", height);
            if (palette != null)
            {
                writer.WriteStartObject("theme");
                writer.WriteString("backgroundColor", Hex(palette[0]));
                writer.WriteString("primaryColor", Hex(palette[1]));
                writer.WriteString("accentColor", Hex(palette[3]));
                writer.WriteEndObject();
            }
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(input.GetBuffer(), 0, (int)input.Length);
    }

    internal static PendoloResult CompilePendolo(string input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        lock (CacheGate)
        {
            if (_pendoloResult is { } latest && latest.Input == input) return latest.Result;
            if (_previousPendoloResult is { } previous && previous.Input == input)
            {
                (_pendoloResult, _previousPendoloResult) = (_previousPendoloResult, _pendoloResult);
                return previous.Result;
            }
        }
        float[]? mesh = null;
        var engine = new Engine(options => options.CancellationToken(token));
        engine.SetValue("nativePendoloMesh", new ClrFunction(engine, "nativePendoloMesh", (_, args) =>
        {
            var values = args[0].AsArray();
            mesh = new float[checked((int)values.Length)];
            for (int i = 0; i < mesh.Length; i++)
            {
                if ((i & 4095) == 0) token.ThrowIfCancellationRequested();
                mesh[i] = (float)values.Get((uint)i).AsNumber();
            }
            return JsValue.Undefined;
        }));
        engine.Execute(Source.Value);
        engine.SetValue("nativeInput", input);
        string parts = engine.Evaluate("FoliaNativeSource.compilePendolo(nativeInput)").AsString();
        token.ThrowIfCancellationRequested();
        var result = new PendoloResult(mesh ?? throw new InvalidOperationException("Missing Pendolo mesh."), parts);
        long bytes = MeshBytes(input, result);
        lock (CacheGate)
        {
            if (bytes <= PendoloCacheBytes && _pendoloResult?.Input != input)
            {
                // A return to the previous viewport can reuse its original numeric mesh.
                _previousPendoloResult = _pendoloResult is { } latest && bytes + MeshBytes(latest.Input, latest.Result) <= PendoloCacheBytes
                    ? latest : null;
                _pendoloResult = (input, result);
            }
        }
        return result;
    }

    private static long MeshBytes(string input, PendoloResult result) => result.Mesh.LongLength * sizeof(float)
        + ((long)input.Length + result.Parts.Length) * sizeof(char);
}
