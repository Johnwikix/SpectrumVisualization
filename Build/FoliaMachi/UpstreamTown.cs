using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FoliaMachiAssets;

internal static partial class UpstreamTown
{
    private const string Revision = "847bb51dd80316b4d94461d9d838db50d31da2c8";

    internal static JsonDocument Read(string upstream, string chromium, string temporaryDirectory)
    {
        upstream = Path.GetFullPath(upstream);
        temporaryDirectory = Path.GetFullPath(temporaryDirectory);
        Directory.CreateDirectory(temporaryDirectory);
        string revision = Run("git", [$"--git-dir={ResolveGitDirectory(upstream)}", "rev-parse", "HEAD"],
            temporaryDirectory).Trim();
        if (revision != Revision)
            throw new InvalidDataException($"Machi assets require folia-major {Revision}, found {revision}.");

        string source = Path.Combine(upstream, "src", "components", "visualizer");
        string three = SerializePath(Path.Combine(upstream, "node_modules", "three"));
        string shapes = Path.Combine(source, "machi", "engine", "geometry", "shapes.ts");
        string patchedShapes = Path.Combine(temporaryDirectory, "unmerged-shapes.ts");
        string entry = Path.Combine(temporaryDirectory, "input.mjs");
        string config = Path.Combine(temporaryDirectory, "vite.config.mjs");
        string output = Path.Combine(temporaryDirectory, "bundle");
        string locale = Path.Combine(temporaryDirectory, "empty-locale.mjs");
        WriteUnmergedShapes(shapes, patchedShapes);
        File.WriteAllText(locale, "export default {};\n");
        File.WriteAllText(entry, SourceModule);
        File.WriteAllText(config, $$"""
            import { readFileSync } from 'node:fs';

            export default {
              root: {{SerializePath(upstream)}}, publicDir: false, logLevel: 'error',
              define: { 'process.env.NODE_ENV': '"production"' },
              resolve: { alias: { three: {{three}}, 'folia-source': {{SerializePath(source)}},
                'virtual:folia-locale-zh-TW': {{SerializePath(locale)}} } },
              plugins: [{ name: 'spectrum-three-source', enforce: 'pre',
                load(id) {
                  if (id === {{SerializePath(shapes)}}) return readFileSync({{SerializePath(patchedShapes)}}, 'utf8');
                },
              }],
              build: { outDir: {{SerializePath(output)}}, emptyOutDir: true, minify: false,
                lib: { entry: {{SerializePath(entry)}}, name: 'SpectrumMachiSource', formats: ['iife'],
                  fileName: () => 'scene.js' } },
            };
            """);
        Run("node", [Path.Combine(upstream, "node_modules", "vite", "bin", "vite.js"), "build", "--config", config],
            temporaryDirectory);

        string page = Path.Combine(output, "input.html");
        File.WriteAllText(page, """
            <!doctype html><meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'self'; img-src data:; style-src 'unsafe-inline'">
            <script src="./scene.js"></script>
            """);
        using var browser = new TownDevTools(chromium, page, temporaryDirectory);
        return TownBrowserCapture.Read(browser, CaptureRequest);
    }

    private static string ResolveGitDirectory(string upstream)
    {
        string path = Path.Combine(upstream, ".git");
        if (!File.Exists(path))
            return path;

        const string prefix = "gitdir: ";
        string worktree = File.ReadAllText(path).TrimEnd();
        if (!worktree.StartsWith(prefix, StringComparison.Ordinal))
            throw new InvalidDataException($"Cannot read Git worktree details in {upstream}.");
        return Path.GetFullPath(worktree[prefix.Length..], upstream);
    }

    private static void WriteUnmergedShapes(string original, string output)
    {
        const string signature = "export const bakeStatic = (root: THREE.Object3D) => {";
        string code = File.ReadAllText(original);
        int start = code.IndexOf(signature, StringComparison.Ordinal);
        if (start < 0)
            throw new InvalidDataException("Unsupported upstream static mesh collector.");

        // Preserve upstream prop names for the native model substitutions.
        File.WriteAllText(output, code.Insert(start + signature.Length, "\n    if (root) return;"));
    }

    private static string SerializePath(string path) => $"\"{JsonEncodedText.Encode(path.Replace('\\', '/'))}\"";

    private static string Run(string executable, string[] args, string workingDirectory)
    {
        var startup = new ProcessStartInfo(executable)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true,
        };
        foreach (string arg in args)
            startup.ArgumentList.Add(arg);
        using var process = Process.Start(startup) ?? throw new IOException($"Could not start {executable}.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(240_000))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            throw new IOException($"{executable} exceeded the four-minute asset export timeout.");
        }
        if (process.ExitCode != 0)
            throw new IOException($"{executable} exited with {process.ExitCode}.{Environment.NewLine}{errors.GetAwaiter().GetResult()}");
        return output.GetAwaiter().GetResult();
    }

    // Upstream sheen.ts at the pinned revision classifies gloss from the last material name component.
    internal static string MaterialGloss(string name)
    {
        ReadOnlySpan<char> key = name.AsSpan(name.LastIndexOf(':') + 1);
        if (Paint().IsMatch(key)) return "paint";
        if (Glass().IsMatch(key)) return "glass";
        if (Chrome().IsMatch(key)) return "chrome";
        if (Metal().IsMatch(key)) return "metal";
        if (Ground().IsMatch(key)) return "ground";
        return "matte";
    }

    [GeneratedRegex("^(car|taxiBody|truckCab|truckBox|vendingBody|pumpBody|fridgeBody|jukebox|bike|scooter|stool)")]
    private static partial Regex Paint();

    [GeneratedRegex("(glass|Glass|windowDark)")]
    private static partial Regex Glass();

    [GeneratedRegex("^(chrome|mirrorPole)")]
    private static partial Regex Chrome();

    [GeneratedRegex("^(metal|darkMetal|pole|motelPole|antenna|tank|canopyColumn|acUnit|ac$|pipe|wire|signBox|screenFrame|cage|drain)")]
    private static partial Regex Metal();

    [GeneratedRegex("^(asphalt|roadPaint|curb|roofTar|roof$|canopyTop|slab)")]
    private static partial Regex Ground();

    private const string CaptureRequest = """
        {
          "theme": {
            "provider": "preset", "name": "", "backgroundColor": "#101722", "primaryColor": "#d6e4ef",
            "secondaryColor": "#61d9b8", "accentColor": "#ef835a", "wordColors": []
          },
          "song": { "seed": 20261119, "title": " ", "artist": " ", "lines": [], "isInstrumental": false },
          "font": { "stack": "\"Microsoft YaHei\", sans-serif", "weight": 700 },
          "scenes": [
            {
              "id": "konbini", "album": "KONBINI", "randomSeed": "spectrum-machi:konbini",
              "toon": ["shelf", "metal", "trim", "caution", "rubber", "counter", "darkMetal", "interiorWall",
                       "bike", "vendingBody", "brand2", "acUnit", "wire"],
              "glow": ["vendingGlow", "lampHead"], "glass": true
            },
            {
              "id": "station", "album": "FOLIA SERVICE", "randomSeed": "spectrum-machi:station",
              "pylon": [0, -1]
            },
            {
              "id": "kowloon", "album": "KOWLOON", "randomSeed": "spectrum-machi:kowloon",
              "toon": ["darkMetal", "chrome"]
            }
          ]
        }
        """;

    // Vite loads the pinned upstream TypeScript and exposes its browser APIs to C#.
    private const string SourceModule = """
        import { MACHI_SCENES } from 'folia-source/machi/scenes/index';
        import { createVisualizerRng } from 'folia-source/visualizerSeedHash';
        import { MachiColorBlend, MachiMaterials } from 'folia-source/machi/engine/materials';
        import { resolveMachiPalette } from 'folia-source/machi/engine/palette';
        import { createMachiSnowUniforms } from 'folia-source/machi/engine/snow';
        globalThis.spectrumMachiSource = { scenes: MACHI_SCENES, createVisualizerRng,
            MachiColorBlend, MachiMaterials, resolveMachiPalette, createMachiSnowUniforms };
        """;
}
