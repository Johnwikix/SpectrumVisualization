using System.Globalization;
using System.Text.RegularExpressions;
using Fields = System.Collections.Generic.Dictionary<string, object?>;

// Only the data syntax used by hanabi/catalog.ts is accepted. Factory defaults come
// from named declarations, while the three data factories are implemented here.
internal sealed class CatalogReader
{
    private static readonly Regex Lex = new("""
        (?<trivia>\s+|//[^\r\n]*|/\*[\s\S]*?\*/)
        | '(?:\\[^\r\n]|[^'\\\r\n])*'
        | "(?:\\[^\r\n]|[^"\\\r\n])*"
        | -?(?:\d+(?:\.\d+)?|\.\d+)(?:[eE][+-]?\d+)?
        | [A-Za-z_$][A-Za-z0-9_$]*
        | \.\.\. | => | [\s\S]
        """, RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant);

    private readonly string _source;
    private readonly Match[] _tokens;
    private readonly Fields _presets;
    private readonly Fields _regions;
    private readonly Fields _smallDefaults;
    private readonly Fields _ornamentDefaults;
    private int _position;

    internal CatalogReader(string source)
    {
        _source = source;
        _tokens = Lex.Matches(source).Where(token => !token.Groups["trivia"].Success).ToArray();
        FindValue("BURST_PRESETS");
        _presets = Object();
        FindValue("REGIONS");
        _regions = Object();

        FindValue("burstPreset");
        SkipTo("colors");
        SkipTo("=");
        Expect("[");
        object?[] colors = List("]", Value);
        Presets = _presets.Select(pair => Merge(new Fields { ["kind"] = pair.Key, ["colors"] = colors },
            pair.Value as Fields ?? throw Error("Expected a burst preset object"))).ToArray();

        StartFactory("small");
        foreach (string token in new[] { "...", "burstPreset", "(", "kind", ",", "colors", ")", "," })
            Expect(token);
        _smallDefaults = FactoryDefaults();

        StartFactory("orn");
        foreach (string token in new[] { "kind", ",", "placement", ",", "layer", "," })
            Expect(token);
        _ornamentDefaults = FactoryDefaults();

        FindValue("REGION_OF_LAYOUT");
        Layouts = Object();
    }

    internal Fields[] Presets { get; }
    internal Fields Layouts { get; }

    internal IEnumerable<(string Name, Fields Defaults, Fields[] Recipes)> ReadFamilies()
    {
        FindValue("HANABI_PROFILES");
        Expect("[");
        string[] names = List("]", () =>
        {
            Expect("...");
            return Read();
        });
        foreach (string declaration in names)
        {
            FindValue(declaration);
            Expect("family");
            Expect("(");
            string name = String();
            Expect(",");
            Fields defaults = Object();
            Expect(",");
            Expect("[");
            Fields[] recipes = List("]", Object);
            Take(",");
            Expect(")");
            yield return (name, defaults, recipes);
        }
    }

    internal static Fields Merge(Fields basis, Fields? overrides)
    {
        var result = new Fields(basis, StringComparer.Ordinal);
        if (overrides != null)
            foreach (var field in overrides)
                result[field.Key] = field.Value;
        return result;
    }

    private Fields Object()
    {
        Expect("{");
        var fields = new Fields(StringComparer.Ordinal);
        foreach (var field in List("}", Field))
            if (!fields.TryAdd(field.Key, field.Value))
                throw Error($"Duplicate property '{field.Key}'");
        return fields;
    }

    private (string Key, object? Value) Field()
    {
        string key = Read();
        Expect(":");
        return (IsQuoted(key) ? Unquote(key) : key, Value());
    }

    private object? Value()
    {
        string token = Read();
        switch (token)
        {
            case "{":
                _position--;
                return Object();
            case "[":
                return List("]", Value);
            case "null":
                return null;
            case "true":
                return true;
            case "false":
                return false;
            case "REGIONS":
                Expect(".");
                string region = Read();
                return _regions.TryGetValue(region, out var value) ? value : throw Error($"Unknown region '{region}'");
            case "burst":
            case "small":
                return Burst(token == "small");
            case "orn":
                return Ornament();
        }

        if (IsQuoted(token))
            return Unquote(token);
        if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number))
            return number;
        throw Error($"Unsupported catalog value '{token}'");
    }

    private Fields Burst(bool small)
    {
        Expect("(");
        string kind = String();
        Expect(",");
        Expect("[");
        object?[] colors = List("]", Value);
        if (!_presets.TryGetValue(kind, out var value) || value is not Fields preset)
            throw Error($"Unknown burst preset '{kind}'");
        Fields result = Merge(new Fields { ["kind"] = kind, ["colors"] = colors }, preset);
        if (small)
            result = Merge(result, _smallDefaults);
        return Merge(result, FinishFactoryCall());
    }

    private Fields Ornament()
    {
        Expect("(");
        string kind = String();
        Expect(",");
        string placement = String();
        Expect(",");
        string layer = String();
        var fields = new Fields { ["kind"] = kind, ["placement"] = placement, ["layer"] = layer };
        return Merge(Merge(fields, _ornamentDefaults), FinishFactoryCall());
    }

    private Fields? FinishFactoryCall()
    {
        if (Take(")"))
            return null;
        Expect(",");
        if (Take(")"))
            return null;
        Fields patch = Object();
        Take(",");
        Expect(")");
        return patch;
    }

    private void StartFactory(string name)
    {
        FindValue(name);
        SkipTo("=>");
        Expect("(");
        Expect("{");
    }

    private Fields FactoryDefaults()
    {
        var defaults = new Fields(StringComparer.Ordinal);
        while (!Take("..."))
        {
            var field = Field();
            if (!defaults.TryAdd(field.Key, field.Value))
                throw Error($"Duplicate property '{field.Key}'");
            Expect(",");
        }
        Expect("patch");
        Take(",");
        Expect("}");
        Expect(")");
        return defaults;
    }

    private T[] List<T>(string end, Func<T> readItem)
    {
        var items = new List<T>();
        while (!Take(end))
        {
            items.Add(readItem());
            if (Take(end))
                break;
            Expect(",");
        }
        return items.ToArray();
    }

    private string String()
    {
        string token = Read();
        return IsQuoted(token) ? Unquote(token) : throw Error($"Expected a string, found '{token}'");
    }

    private static bool IsQuoted(string token) => token.Length > 1 && token[0] is '\'' or '"';

    private string Unquote(string token)
    {
        // The pinned data includes both Unicode text and ASCII identifiers.
        // Escapes outside this list require an explicit parser update.
        return Regex.Replace(token[1..^1], @"\\(.)", match => match.Groups[1].Value[0] switch
        {
            '\'' => "'",
            '"' => "\"",
            '\\' => "\\",
            'n' => "\n",
            'r' => "\r",
            't' => "\t",
            _ => throw Error($"Unsupported escape '{match.Value}'"),
        });
    }

    private void FindValue(string name)
    {
        for (int i = 0; i + 1 < _tokens.Length; i++)
        {
            if (_tokens[i].Value != "const" || _tokens[i + 1].Value != name)
                continue;
            _position = i + 2;
            SkipTo("=");
            return;
        }
        throw new FormatException($"hanabi/catalog.ts is missing the '{name}' declaration.");
    }

    private bool Take(string expected)
    {
        if (_position == _tokens.Length || _tokens[_position].Value != expected)
            return false;
        _position++;
        return true;
    }

    private void Expect(string expected)
    {
        if (!Take(expected))
            throw Error($"Expected '{expected}'");
    }

    private void SkipTo(string expected)
    {
        while (!Take(expected))
            Read();
    }

    private string Read() => _position < _tokens.Length ? _tokens[_position++].Value : throw Error("Unexpected end of catalog");

    private FormatException Error(string message)
    {
        int offset = _position < _tokens.Length ? _tokens[_position].Index : _source.Length;
        int line = _source.AsSpan(0, offset).Count('\n') + 1;
        return new FormatException($"hanabi/catalog.ts near line {line}: {message}.");
    }
}
