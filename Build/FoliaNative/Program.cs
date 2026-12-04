using System.Diagnostics;
using System.Text;

const string revision = "6ee9404f7957b8ea841a46bad8b085a5a604a3cf";
const string catalog = "src/components/visualizer/hanabi/catalog.ts";
if (args.Length is < 1 or > 2)
{
    Console.Error.WriteLine("Usage: dotnet run --project Build/FoliaNative -- <folia-major checkout> [output.cs]");
    return 1;
}

try
{
    string checkout = Path.GetFullPath(args[0]);
    string output = args.Length == 2 ? Path.GetFullPath(args[1]) : FindDefaultOutput();
    string source = await ReadCatalog(checkout);
    string generated = HanabiCatalog.Generate(source, revision);
    WriteCatalog(output, generated);
    Console.WriteLine($"Generated {output} from folia-major {revision}.");
    return 0;
}
catch (Exception error) when (error is IOException or FormatException or UnauthorizedAccessException
    or System.ComponentModel.Win32Exception)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

static async Task<string> ReadCatalog(string checkout)
{
    string gitDirectory = Path.Combine(checkout, ".git");
    if (File.Exists(gitDirectory))
    {
        const string prefix = "gitdir: ";
        string gitFile = File.ReadAllText(gitDirectory).TrimEnd();
        if (!gitFile.StartsWith(prefix, StringComparison.Ordinal))
            throw new FormatException($"Invalid worktree .git file in {checkout}.");
        gitDirectory = Path.GetFullPath(gitFile[prefix.Length..], checkout);
    }

    var info = new ProcessStartInfo("git")
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        StandardOutputEncoding = Encoding.UTF8,
        UseShellExecute = false,
    };
    info.ArgumentList.Add($"--git-dir={gitDirectory}");
    info.ArgumentList.Add("show");
    info.ArgumentList.Add($"{revision}:{catalog}");
    using var process = Process.Start(info) ?? throw new IOException("Unable to start git.");
    Task<string> source = process.StandardOutput.ReadToEndAsync();
    Task<string> diagnostic = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    string errors = await diagnostic;
    if (process.ExitCode != 0)
        throw new IOException($"Unable to read the pinned folia-major catalog at {revision} from {checkout}. {errors.Trim()}");
    return await source;
}

static string FindDefaultOutput()
{
    foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
    {
        for (DirectoryInfo? directory = new(start); directory != null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "WinExSpectrumTest.csproj")))
                return Path.Combine(directory.FullName, "Effects", "Folia", "FoliaHanabi.Catalog.cs");
        }
    }
    throw new IOException("Pass an output file when running outside the Spectrum checkout.");
}

static void WriteCatalog(string output, string generated)
{
    if (File.Exists(output) && File.ReadAllText(output).ReplaceLineEndings("\n") == generated)
        return;

    string staged = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
    try
    {
        File.WriteAllText(staged, generated);
        File.Move(staged, output, overwrite: true);
    }
    finally
    {
        File.Delete(staged);
    }
}
