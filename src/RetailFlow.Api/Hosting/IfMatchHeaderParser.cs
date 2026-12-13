using Microsoft.Net.Http.Headers;

using RetailFlow.Application.Common;

namespace RetailFlow.Api.Hosting;

/// <summary>
/// Parses HTTP If-Match headers according to RFC 9110 Section 13.1.1 (strong comparison only).
/// </summary>
public static class IfMatchHeaderParser
{
    public static IfMatchPrecondition Parse(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var values = request.Headers.IfMatch;
        if (values.Count == 0)
        {
            return IfMatchPrecondition.Missing;
        }

        if (!EntityTagHeaderValue.TryParseStrictList(values, out var parsedTags) || parsedTags.Count == 0)
        {
            return IfMatchPrecondition.Invalid;
        }

        if (parsedTags.Any(t => t.Equals(EntityTagHeaderValue.Any)))
        {
            return parsedTags.Count == 1
                ? IfMatchPrecondition.Wildcard
                : IfMatchPrecondition.Invalid;
        }

        var strongTags = new List<string>(parsedTags.Count);
        foreach (var tag in parsedTags)
        {
            if (tag.IsWeak)
            {
                continue;
            }

            var rawTag = tag.Tag.Value;
            if (!string.IsNullOrEmpty(rawTag) && rawTag.Length >= 2 && rawTag[0] == '"' && rawTag[^1] == '"')
            {
                strongTags.Add(rawTag[1..^1]);
            }
        }

        return IfMatchPrecondition.FromStrongTags(strongTags);
    }
}
