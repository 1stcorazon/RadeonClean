using System.Text;
using System.Text.RegularExpressions;

namespace RadeonClean.Core.Matching;

/// <summary>
/// Case-insensitive glob matcher for package-relative paths ('/' separators).
/// Supports '*', '?' and '**'. A pattern naming a directory also matches every file beneath it.
/// </summary>
public sealed class GlobPattern
{
    private readonly Regex _files;
    private readonly Regex _descendants;

    public string Pattern { get; }

    private GlobPattern(string pattern, Regex files, Regex descendants)
    {
        Pattern = pattern;
        _files = files;
        _descendants = descendants;
    }

    public static GlobPattern Parse(string pattern)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);
        var normalized = NormalizePattern(pattern);
        var regex = ToRegex(normalized);
        var options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled;
        return new GlobPattern(
            normalized,
            new Regex("^" + regex + "$", options),
            new Regex("^" + regex + "/.+$", options));
    }

    public bool Matches(string relativePath) => MatchesNormalized(NormalizeRelativePath(relativePath));

    /// <summary>Matches an already normalized relative path.</summary>
    public bool MatchesNormalized(string normalizedRelativePath)
    {
        // Relative paths produced by the inspector never contain ".."; reject them defensively.
        if (normalizedRelativePath == ".." ||
            normalizedRelativePath.StartsWith("../", StringComparison.Ordinal) ||
            normalizedRelativePath.EndsWith("/..", StringComparison.Ordinal) ||
            normalizedRelativePath.Contains("/../", StringComparison.Ordinal))
        {
            return false;
        }

        return _files.IsMatch(normalizedRelativePath) || _descendants.IsMatch(normalizedRelativePath);
    }

    public static string NormalizeRelativePath(string path)
    {
        var p = path.Replace('\\', '/');
        while (p.Contains("//", StringComparison.Ordinal))
        {
            p = p.Replace("//", "/", StringComparison.Ordinal);
        }

        while (p.StartsWith("./", StringComparison.Ordinal))
        {
            p = p[2..];
        }

        return p.Trim('/');
    }

    private static string NormalizePattern(string pattern)
    {
        var p = NormalizeRelativePath(pattern);
        if (p.Length == 0)
        {
            throw new FormatException("Pattern must not be empty or only separators.");
        }

        return p;
    }

    private static string ToRegex(string pattern)
    {
        var segments = pattern.Split('/');
        var sb = new StringBuilder();
        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (segment == "**")
            {
                sb.Append(i == segments.Length - 1 ? ".*" : "(?:[^/]+/)*");
                continue;
            }

            foreach (var ch in segment)
            {
                switch (ch)
                {
                    case '*':
                        sb.Append("[^/]*");
                        break;
                    case '?':
                        sb.Append("[^/]");
                        break;
                    default:
                        sb.Append(Regex.Escape(ch.ToString()));
                        break;
                }
            }

            if (i < segments.Length - 1)
            {
                sb.Append('/');
            }
        }

        return sb.ToString();
    }
}
