using System.Text;
using System.Text.RegularExpressions;

namespace AllTech.Shared.Security;

/// <summary>
/// Guard helpers for user-supplied URL and HTML content (broadcasts, messages,
/// redirects). URLs are restricted to http/https with no embedded credentials;
/// HTML is reduced to a small allow-list with event handlers and dangerous
/// tags/protocols stripped.</summary>
public static partial class ContentGuard
{
    private static readonly HashSet<string> AllowedTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "b", "blockquote", "br", "code", "em", "h1", "h2", "h3", "h4", "h5", "h6",
        "i", "li", "ol", "p", "pre", "s", "strong", "ul", "u"
    };

    private static readonly HashSet<string> AllowedAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        "href", "src", "rel", "target", "title"
    };

    /// <summary>True when value is an absolute http/https URL with a host and no credentials.</summary>
    public static bool IsSafeHttpUrl(string? value, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrEmpty(uri.Host) ||
            uri.UserInfo.Length > 0)
        {
            return false;
        }

        normalized = uri.AbsoluteUri;
        return true;
    }

    /// <summary>
    /// Returns a redirect-safe target (relative path or same-host http/https), or
    /// null when the value is an open-redirect/mailto/javascript target.
    /// </summary>
    public static string? ResolveSafeRedirect(string? value, string publicBaseUrl)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var candidate = value.Trim();

        if (candidate.StartsWith("//", StringComparison.Ordinal))
        {
            return null;
        }

        if (candidate.StartsWith("/", StringComparison.Ordinal) && !candidate.StartsWith("//", StringComparison.Ordinal))
        {
            return candidate;
        }

        var baseUri = Uri.TryCreate(publicBaseUrl, UriKind.Absolute, out var parsedBase)
            ? parsedBase
            : null;

        if (Uri.TryCreate(candidate, UriKind.Absolute, out var uri))
        {
            if ((uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                baseUri is not null &&
                string.Equals(uri.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase))
            {
                return uri.AbsoluteUri;
            }

            return null;
        }

        return null;
    }

    /// <summary>Normalizes user text: trims, collapses whitespace and strips control characters.</summary>
    public static string NormalizeText(string? value, int maxLength = 0)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var collapsed = WhitespaceRegex().Replace(value, " ").Trim();
        var cleaned = new StringBuilder(collapsed.Length);
        foreach (var ch in collapsed)
        {
            if (ch < 0x20 || ch == 0x7F)
            {
                continue;
            }

            cleaned.Append(ch);
        }

        var result = cleaned.ToString();
        return result.Length <= maxLength || maxLength <= 0 ? result : result[..maxLength];
    }

    /// <summary>
    /// Sanitizes HTML to the allow-list. Whole dangerous elements (script, iframe,
    /// object, embed, style, form, meta, link, base, template, svg, math, noscript)
    /// are removed with their content; event handlers and javascript:/data: URLs
    /// are stripped; any remaining non-allow-listed tag is removed keeping its text.
    /// </summary>
    public static string SanitizeHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var text = DangerousElementWithContentRegex().Replace(html, string.Empty);
        text = DangerousElementBareRegex().Replace(text, string.Empty);
        text = EventHandlerRegex().Replace(text, string.Empty);

        return TagRegex().Replace(text, m => RebuildTag(m.Value));
    }

    private static string RebuildTag(string tag)
    {
        var name = TagNameRegex().Match(tag);
        if (!name.Success)
        {
            return string.Empty;
        }

        var isClosing = tag.TrimStart().StartsWith("</", StringComparison.Ordinal);
        var tagName = name.Groups[1].Value;
        if (!AllowedTags.Contains(tagName))
        {
            return string.Empty;
        }

        if (isClosing)
        {
            return $"</{tagName}>";
        }

        var builder = new StringBuilder($"<{tagName}");
        foreach (Match attribute in AttributeRegex().Matches(tag))
        {
            var attrName = attribute.Groups[1].Value;
            if (attrName.StartsWith("on", StringComparison.OrdinalIgnoreCase) || !AllowedAttributes.Contains(attrName))
            {
                continue;
            }

            var rawValue = attribute.Groups[2].Value.Trim('\'', '"');
            if (attrName is "href" or "src")
            {
                if (!IsSafeUrlValue(rawValue))
                {
                    continue;
                }
            }

            builder.Append($" {attrName}=\"").Append(HtmlEncode(rawValue)).Append('"');
        }

        return builder.Append('>').ToString();
    }

    private static bool IsSafeUrlValue(string value)
    {
        if (value.StartsWith("#", StringComparison.Ordinal) || value.StartsWith("/", StringComparison.Ordinal))
        {
            return true;
        }

        Uri.TryCreate(value, UriKind.RelativeOrAbsolute, out var uri);
        return uri is not null &&
               (uri.IsAbsoluteUri is false ||
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps));
    }

    private static string HtmlEncode(string value)
        => value.Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");

    [GeneratedRegex(@"<(script|style|iframe|object|embed|form|template|svg|math|noscript|head)\b[^>]*>[\s\S]*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex DangerousElementWithContentRegex();

    [GeneratedRegex(@"</?(?:script|style|iframe|object|embed|form|template|svg|math|noscript|head)\b[^>]*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex DangerousElementBareRegex();

    [GeneratedRegex(@"\s+on[a-z0-9_-]+\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+)", RegexOptions.IgnoreCase)]
    private static partial Regex EventHandlerRegex();

    [GeneratedRegex(@"<[^>]*>", RegexOptions.Singleline)]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"^\s*</?\s*([a-zA-Z][a-zA-Z0-9-]*)")]
    private static partial Regex TagNameRegex();

    [GeneratedRegex(@"\s+([a-zA-Z][a-zA-Z0-9-]*)\s*=\s*(""[^""]*""|'[^']*'|[^\s>]+)")]
    private static partial Regex AttributeRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}