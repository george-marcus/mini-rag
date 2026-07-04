namespace MiniRag.Core.Features.Search.Contracts;

public interface ITemplateParser
{
    string? Get(string group, string key, IReadOnlyDictionary<string, object?>? vars = null);
}
