// SVG command normalization follows Blink SVGPathNormalizer.
// Copyrights and license are listed in SvgArc.cs.
// SPDX-License-Identifier: LGPL-2.1-or-later
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

internal sealed partial class SvgPath(string text)
{
    private int _index;
    private Vector2 _current;
    private Vector2 _subpathStart;
    private Vector2 _control;

    internal static SvgPathTrace Parse(string text) => new SvgPath(text).Read();

    [GeneratedRegex(@"\G[+-]?(?:[0-9]+\.?[0-9]*|\.[0-9]+)(?:[eE][+-]?[0-9]+)?")]
    private static partial Regex NumberPattern();

    private SvgPathTrace Read()
    {
        var path = new SvgPathTrace();
        char command = '\0';
        char previous = '\0';
        while (true)
        {
            SkipSeparators();
            if (_index == text.Length)
                return path;
            if (char.IsAsciiLetter(text[_index]))
                command = text[_index++];
            bool relative = char.IsAsciiLetterLower(command);
            Vector2 origin = relative ? _current : Vector2.Zero;
            char operation = char.ToUpperInvariant(command);
            if (previous == '\0' && operation != 'M')
                throw new FormatException("SVG path must begin with a move command.");
            switch (operation)
            {
                case 'M':
                    _subpathStart = _current = ReadPoint(origin);
                    path.MoveTo(_current);
                    command = relative ? 'l' : 'L';
                    break;
                case 'L':
                    _current = ReadPoint(origin);
                    path.LineTo(_current);
                    break;
                case 'H':
                    _current.X = ReadNumber() + origin.X;
                    path.LineTo(_current);
                    break;
                case 'V':
                    _current.Y = ReadNumber() + origin.Y;
                    path.LineTo(_current);
                    break;
                case 'C':
                case 'S':
                    Vector2 first = operation == 'C' ? ReadPoint(origin) : ReflectControl(previous is 'C' or 'S');
                    _control = ReadPoint(origin);
                    _current = ReadPoint(origin);
                    path.CubicTo(first, _control, _current);
                    break;
                case 'Q':
                case 'T':
                    _control = operation == 'Q' ? ReadPoint(origin) : ReflectControl(previous is 'Q' or 'T');
                    Vector2 end = ReadPoint(origin);
                    Vector2 weighted = _control * 2;
                    path.CubicTo((_current + weighted) / 3, (end + weighted) / 3, end);
                    _current = end;
                    break;
                case 'A':
                    float radiusX = ReadNumber();
                    float radiusY = ReadNumber();
                    float rotation = ReadNumber();
                    bool large = ReadFlag();
                    bool sweep = ReadFlag();
                    Vector2 target = ReadPoint(origin);
                    SvgArc.Add(path, _current, target, radiusX, radiusY, rotation, large, sweep);
                    _current = target;
                    break;
                case 'Z':
                    _current = _subpathStart;
                    path.Close();
                    command = '\0';
                    break;
                default:
                    throw new FormatException($"Invalid SVG path command '{command}' at {_index}.");
            }
            previous = operation;
        }
    }

    private Vector2 ReflectControl(bool continuesCurve) => continuesCurve ? 2 * _current - _control : _current;

    private void SkipSeparators()
    {
        while (_index < text.Length && (char.IsWhiteSpace(text[_index]) || text[_index] == ','))
            _index++;
    }

    private float ReadNumber()
    {
        SkipSeparators();
        Match number = NumberPattern().Match(text, _index);
        if (!number.Success ||
            !float.TryParse(number.ValueSpan, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ||
            !float.IsFinite(value))
            throw new FormatException($"Invalid SVG number at {_index}.");

        _index += number.Length;
        return value;
    }

    private bool ReadFlag()
    {
        SkipSeparators();
        if (_index >= text.Length || text[_index] is not ('0' or '1'))
            throw new FormatException($"Missing SVG arc flag at {_index}.");

        return text[_index++] == '1';
    }

    private Vector2 ReadPoint(Vector2 origin) => new Vector2(ReadNumber(), ReadNumber()) + origin;
}
