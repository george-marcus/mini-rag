using MiniRag.Core.Features.Search.Contracts;
using System.Text.RegularExpressions;

namespace MiniRag.Core.Features.Search.Services;

public sealed partial class TemplateParser : ITemplateParser
{
    private readonly string _defaultLanguage;
    private readonly string _language;

    public TemplateParser(string? language, string defaultLanguage = "en")
    {
        _defaultLanguage = defaultLanguage;
        _language = !string.IsNullOrEmpty(language) && RagTemplates.Locales.ContainsKey(language) ? language : defaultLanguage;
    }

    public string? Get(string group, string key, IReadOnlyDictionary<string, object?>? vars = null)
    {
        if (string.IsNullOrEmpty(group) || string.IsNullOrEmpty(key))
        {
            return null;
        }

        var language = _language;
        if (!LocaleHasGroup(language, group))
        {
            language = _defaultLanguage;
            if (!LocaleHasGroup(language, group))
            {
                return null;
            }
        }

        if (!RagTemplates.Locales[language][group].TryGetValue(key, out var template))
        {
            return null;
        }

        return Substitute(template, vars);
    }

    private static bool LocaleHasGroup(string language, string group) => RagTemplates.Locales.TryGetValue(language, out var groups) && groups.ContainsKey(group);
    private static string Substitute(string template, IReadOnlyDictionary<string, object?>? vars)
    {
        if (vars is null || vars.Count == 0)
        {
            return template;
        }

        return PlaceholderRegex().Replace(template, match =>
        {
            var name = match.Groups["name"].Value;
            return vars.TryGetValue(name, out var value) ? value?.ToString() ?? string.Empty : match.Value;
        });
    }

    [GeneratedRegex(@"\$\{(?<name>\w+)\}|\$(?<name>\w+)")]
    private static partial Regex PlaceholderRegex();
}
