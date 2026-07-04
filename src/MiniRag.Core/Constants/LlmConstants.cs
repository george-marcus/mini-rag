namespace MiniRag.Core.Constants;

public enum LlmProvider
{
    OpenAI,
    Anthropic,
    Ollama,
}

public static class AnthropicRoles
{
    public const string System = "system";
    public const string User = "user";
    public const string Assistant = "assistant";
}

public static class OllamaRoles
{
    public const string System = "system";
    public const string User = "user";
    public const string Assistant = "assistant";
}

public static class OpenAiRoles
{
    public const string System = "system";
    public const string User = "user";
    public const string Assistant = "assistant";
}

public enum DocumentType
{
    Document,
    Query
}
