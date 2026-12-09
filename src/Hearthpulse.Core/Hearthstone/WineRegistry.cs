using System.Text;

namespace Hearthpulse.Core.Hearthstone;

/// <summary>
/// Reads string values out of a Wine prefix's registry files (system.reg = HKLM, user.reg = HKCU) without Wine: the
/// text format Wine's server writes (<c>[Key\\Path] stamp</c> headers, <c>"Name"="value"</c> lines with C-style
/// escapes). Only plain strings are read; hex, dword and str(n) values are skipped.
/// </summary>
internal static class WineRegistry
{
    /// <summary>A registry file larger than this is not read (a real system.reg is a few MB).</summary>
    internal const long MaxFileBytes = 256L * 1024 * 1024;

    /// <summary>A longer line is skipped unread: no value Hearthpulse looks for comes near it.</summary>
    private const int MaxLineChars = 64 * 1024;

    /// <summary>
    /// The <paramref name="valueName"/> string of every key in <paramref name="regFile"/> whose path is one of
    /// <paramref name="keys"/> (case-insensitive, single backslashes, relative to the file's hive), in the file's order.
    /// Empty when the file is missing, too large or unreadable.
    /// </summary>
    public static IReadOnlyList<string> ReadStrings(string regFile, IReadOnlyCollection<string> keys, string valueName)
    {
        var found = new List<string>();
        try
        {
            var info = new FileInfo(regFile);
            if (!info.Exists || info.Length > MaxFileBytes)
            {
                return found;
            }

            using var reader = new StreamReader(regFile, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var wanted = false;
            while (ReadLine(reader) is { } line)
            {
                if (line.StartsWith('['))
                {
                    wanted = KeyOf(line) is { } key && keys.Contains(key, StringComparer.OrdinalIgnoreCase);
                }
                else if (wanted && line.StartsWith('"') && Value(line, valueName) is { Length: > 0 } value)
                {
                    found.Add(value);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Info($"Wine registry {Path.GetFileName(regFile)} unreadable ({ex.GetType().Name})");
        }

        return found;
    }

    /// <summary>The key path of a <c>[Software\\Wine] 1700000000</c> header with its escapes undone; null when malformed.</summary>
    internal static string? KeyOf(string header)
    {
        var end = Unquote(header, 1, ']', out var key);
        return end < 0 ? null : key;
    }

    /// <summary>
    /// The value of a <c>"Name"="value"</c> line when its name is <paramref name="name"/> (case-insensitive); null for
    /// another name, another type (<c>hex:</c>, <c>dword:</c>, <c>str(2):</c>) or a malformed line.
    /// </summary>
    internal static string? Value(string line, string name)
    {
        var nameEnd = Unquote(line, 1, '"', out var lineName);
        if (nameEnd < 0 || !lineName.Equals(name, StringComparison.OrdinalIgnoreCase)
            || nameEnd + 2 >= line.Length || line[nameEnd + 1] != '=' || line[nameEnd + 2] != '"')
        {
            return null;
        }

        return Unquote(line, nameEnd + 3, '"', out var value) < 0 ? null : value;
    }

    /// <summary>
    /// Reads from <paramref name="start"/> up to an unescaped <paramref name="close"/>, undoing Wine's escapes
    /// (<c>\\ \" \n \r \t \0 \xHHHH</c>); returns the index of the closing character, or -1 when there is none.
    /// </summary>
    private static int Unquote(string text, int start, char close, out string value)
    {
        var builder = new StringBuilder();
        for (var i = start; i < text.Length; i++)
        {
            var c = text[i];
            if (c == close)
            {
                value = builder.ToString();
                return i;
            }

            if (c != '\\' || i + 1 >= text.Length)
            {
                builder.Append(c);
                continue;
            }

            var next = text[++i];
            switch (next)
            {
                case 'n':
                    builder.Append('\n');
                    break;
                case 'r':
                    builder.Append('\r');
                    break;
                case 't':
                    builder.Append('\t');
                    break;
                case '0':
                    builder.Append('\0');
                    break;
                case 'x':
                    var digits = 0;
                    var code = 0;
                    while (digits < 4 && i + 1 < text.Length && Uri.IsHexDigit(text[i + 1]))
                    {
                        code = (code * 16) + Uri.FromHex(text[++i]);
                        digits++;
                    }

                    builder.Append(digits == 0 ? 'x' : (char)code);
                    break;
                default:
                    // \\, \" and \] stand for themselves.
                    builder.Append(next);
                    break;
            }
        }

        value = string.Empty;
        return -1;
    }

    /// <summary>The next line, or null at the end; a line longer than <see cref="MaxLineChars"/> comes back empty.</summary>
    private static string? ReadLine(StreamReader reader)
    {
        var builder = new StringBuilder();
        var tooLong = false;
        int c;
        while ((c = reader.Read()) >= 0)
        {
            if (c == '\n')
            {
                return tooLong ? string.Empty : builder.ToString().TrimEnd('\r');
            }

            if (builder.Length < MaxLineChars)
            {
                builder.Append((char)c);
            }
            else
            {
                tooLong = true;
            }
        }

        return builder.Length == 0 && !tooLong ? null : tooLong ? string.Empty : builder.ToString().TrimEnd('\r');
    }
}
