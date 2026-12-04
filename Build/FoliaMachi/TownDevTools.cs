using System.Buffers;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FoliaMachiAssets;

internal sealed class TownDevTools : IDisposable
{
    private readonly ClientWebSocket _socket = new();
    private readonly HttpMessageInvoker _transport = new(new SocketsHttpHandler { UseProxy = false });
    private readonly byte[] _chunk = new byte[32 * 1024];
    private readonly ArrayBufferWriter<byte> _response = new();
    private readonly CancellationTokenSource _timeout = new(TimeSpan.FromMinutes(8));
    private readonly Process _browser;
    private string? _session;
    private int _request;

    internal TownDevTools(string executable, string page, string directory)
    {
        string profile = Path.Combine(directory, "profile");
        Directory.CreateDirectory(profile);
        string portFile = Path.Combine(profile, "DevToolsActivePort");
        File.Delete(portFile);
        var startup = new ProcessStartInfo(executable)
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        string address = new Uri(page).AbsoluteUri;
        foreach (string option in new[]
        {
            "--headless", "--disable-background-networking", "--no-first-run", "--disable-component-update",
            "--disable-sync", "--disable-extensions", "--allow-file-access-from-files", "--force-color-profile=srgb",
            "--host-resolver-rules=MAP * ~NOTFOUND", $"--user-data-dir={profile}",
            "--remote-debugging-address=127.0.0.1", "--remote-debugging-port=0", address,
        })
            startup.ArgumentList.Add(option);
        try
        {
            _browser = Process.Start(startup) ?? throw new IOException($"Could not start {executable}.");
        }
        catch
        {
            CloseConnection();
            throw;
        }
        Task<string> errors = _browser.StandardError.ReadToEndAsync();
        _ = _browser.StandardOutput.ReadToEndAsync();
        try
        {
            string debugEndpoint = ReadEndpoint(portFile, errors);
            _socket.ConnectAsync(new Uri(debugEndpoint), _transport, _timeout.Token).GetAwaiter().GetResult();
            string target = FindPageTarget(address);
            _session = Command("Target.attachToTarget", new JsonObject
            {
                ["targetId"] = target,
                ["flatten"] = true,
            }).GetProperty("sessionId").GetString();
        }
        catch (WebSocketException error)
        {
            Dispose();
            throw new IOException("Could not connect to Chromium's local DevTools listener.", error);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private string FindPageTarget(string address)
    {
        var wait = Stopwatch.StartNew();
        while (wait.Elapsed < TimeSpan.FromSeconds(30))
        {
            foreach (JsonElement target in Command("Target.getTargets").GetProperty("targetInfos").EnumerateArray())
                if (target.String("type") == "page" && target.String("url") == address)
                    return target.String("targetId")!;
            Thread.Sleep(25);
        }
        throw new IOException("Chromium did not open the Machi asset capture page.");
    }

    private string ReadEndpoint(string portFile, Task<string> errors)
    {
        var wait = Stopwatch.StartNew();
        while (wait.Elapsed < TimeSpan.FromSeconds(30))
        {
            if (_browser.HasExited)
                throw new IOException($"Chromium exited before opening DevTools. {errors.GetAwaiter().GetResult()}");
            if (File.Exists(portFile))
            {
                string[] endpoint = File.ReadAllLines(portFile);
                const string prefix = "/devtools/browser/";
                if (endpoint.Length >= 2 && ushort.TryParse(endpoint[0], out ushort port) && port != 0 &&
                    endpoint[1].StartsWith(prefix, StringComparison.Ordinal) &&
                    Guid.TryParseExact(endpoint[1].AsSpan(prefix.Length), "D", out Guid browser))
                    return $"ws://127.0.0.1:{port}{prefix}{browser:D}";
            }
            Thread.Sleep(25);
        }
        throw new IOException("Chromium did not publish its local DevTools endpoint.");
    }

    internal Value Evaluate(string expression, bool byValue = false) =>
        Evaluation("Runtime.evaluate", new() { ["expression"] = expression, ["returnByValue"] = byValue });

    internal Value Invoke(Value receiver, string function, bool byValue = false, params JsonNode?[] arguments) =>
        Evaluation("Runtime.callFunctionOn", new()
        {
            ["objectId"] = receiver.RequireObject(),
            ["functionDeclaration"] = function,
            ["arguments"] = new JsonArray(arguments),
            ["returnByValue"] = byValue,
        });

    internal Dictionary<string, Value> Properties(Value source)
    {
        JsonElement values = Command("Runtime.getProperties", new() { ["objectId"] = source.RequireObject(), ["ownProperties"] = true })
            .GetProperty("result");
        var properties = new Dictionary<string, Value>(StringComparer.Ordinal);
        foreach (JsonElement property in values.EnumerateArray())
            if (property.TryGetProperty("value", out JsonElement value))
                properties.Add(property.GetProperty("name").GetString()!, new(value));
        return properties;
    }

    internal static JsonObject Argument(JsonNode? value) => new() { ["value"] = value?.DeepClone() };

    private Value Evaluation(string method, JsonObject parameters)
    {
        JsonElement response = Command(method, parameters);
        if (response.TryGetProperty("exceptionDetails", out JsonElement exception))
        {
            string? message = exception.TryGetProperty("exception", out JsonElement detail)
                ? detail.String("description") : exception.String("text");
            throw new InvalidDataException($"Upstream Folia API: {message}");
        }
        return new(response.GetProperty("result"));
    }

    private JsonElement Command(string method, JsonObject? parameters = null)
    {
        try
        {
            return SendCommand(method, parameters);
        }
        catch (OperationCanceledException error) when (_timeout.IsCancellationRequested)
        {
            throw new IOException($"Chromium timed out while executing {method}.", error);
        }
        catch (WebSocketException error)
        {
            throw new IOException($"Chromium lost its DevTools connection while executing {method}.", error);
        }
    }

    private JsonElement SendCommand(string method, JsonObject? parameters)
    {
        int id = ++_request;
        var request = new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters ?? [] };
        if (_session is not null)
            request["sessionId"] = _session;
        byte[] payload = Encoding.UTF8.GetBytes(request.ToJsonString());
        _socket.SendAsync(payload.AsMemory(), WebSocketMessageType.Text, true, _timeout.Token).AsTask().GetAwaiter().GetResult();
        while (true)
        {
            _response.Clear();
            ValueWebSocketReceiveResult message;
            do
            {
                message = _socket.ReceiveAsync(_chunk.AsMemory(), _timeout.Token).AsTask().GetAwaiter().GetResult();
                if (message.MessageType == WebSocketMessageType.Close)
                    throw new IOException("Chromium closed its DevTools connection.");
                _response.Write(_chunk.AsSpan(0, message.Count));
            }
            while (!message.EndOfMessage);
            using JsonDocument response = JsonDocument.Parse(_response.WrittenMemory);
            JsonElement root = response.RootElement;
            if (!root.TryGetProperty("id", out JsonElement responseId) || responseId.GetInt32() != id)
                continue;
            if (root.TryGetProperty("error", out JsonElement error))
                throw new IOException($"Chromium DevTools {method}: {error.String("message")}");
            return root.GetProperty("result").Clone();
        }
    }

    public void Dispose()
    {
        CloseConnection();
        try
        {
            if (!_browser.HasExited)
            {
                _browser.Kill(entireProcessTree: true);
                _browser.WaitForExit();
            }
        }
        catch (InvalidOperationException) when (_browser.HasExited)
        {
        }
        finally
        {
            _browser.Dispose();
        }
    }

    private void CloseConnection()
    {
        _socket.Dispose();
        _transport.Dispose();
        _timeout.Dispose();
    }

    internal readonly record struct Value(JsonElement Data)
    {
        internal bool HasObject => Data.ValueKind != JsonValueKind.Undefined && Data.TryGetProperty("objectId", out _);
        internal JsonNode? Read() => Data.ValueKind != JsonValueKind.Undefined && Data.TryGetProperty("value", out JsonElement value)
            ? JsonNode.Parse(value.GetRawText()) : null;
        internal string? Text => Data.ValueKind != JsonValueKind.Undefined ? Data.String("value") : null;
        internal string RequireObject() => HasObject ? Data.GetProperty("objectId").GetString()!
            : throw new InvalidDataException($"Expected an upstream object, found {Data.ValueKind}.");
        internal JsonObject Reference() => new() { ["objectId"] = RequireObject() };
    }
}
