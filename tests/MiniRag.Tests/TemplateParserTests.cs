using MiniRag.Core.Features.Search.Services;
using Xunit;

namespace MiniRag.Tests;

public sealed class TemplateParserTests
{
    [Fact]
    public void Get_ReturnsTemplate_ForKnownGroupAndKey()
    {
        var parser = new TemplateParser("en");

        var prompt = parser.Get("rag", "system_prompt");

        Assert.False(string.IsNullOrEmpty(prompt));
    }

    [Fact]
    public void Get_SubstitutesNamedPlaceholders()
    {
        var parser = new TemplateParser("en");

        var prompt = parser.Get("rag", "document_prompt", new Dictionary<string, object?>
        {
            ["doc_num"] = 1,
            ["chunk_text"] = "hello",
        });

        Assert.Contains("Document No: 1", prompt);
        Assert.Contains("hello", prompt);
        Assert.DoesNotContain("$doc_num", prompt);
    }

    [Fact]
    public void Get_UnknownGroupOrKey_ReturnsNull()
    {
        var parser = new TemplateParser("en");

        Assert.Null(parser.Get("does-not-exist", "system_prompt"));
        Assert.Null(parser.Get("rag", "does-not-exist"));
    }

    [Fact]
    public void Get_UnknownLanguage_FallsBackToDefault()
    {
        var parser = new TemplateParser("zz", defaultLanguage: "en");

        Assert.False(string.IsNullOrEmpty(parser.Get("rag", "system_prompt")));
    }

    [Fact]
    public void Get_LeavesUnmatchedPlaceholderIntact()
    {
        var parser = new TemplateParser("en");
        var prompt = parser.Get("rag", "footer_prompt");

        Assert.Contains("$query", prompt);
    }
}
