namespace MiniRag.Core.Domain.Models;

public sealed record LoadedDocument(string PageContent, IReadOnlyDictionary<string, object?> Metadata);
