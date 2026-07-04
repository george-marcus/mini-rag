using MiniRag.Infrastructure.Features.Tasks.Services;
using Xunit;

namespace MiniRag.Tests;

public sealed class IdempotencyHashTests
{
    private static IdempotencyManager Manager() => new(null!);

    [Fact]
    public void SameArgs_ProduceSameHash()
    {
        var args = new Dictionary<string, object?> { ["project_id"] = 1, ["file_id"] = "a" };

        Assert.Equal(
            Manager().CreateArgsHash("task", args),
            Manager().CreateArgsHash("task", args));
    }

    [Fact]
    public void KeyOrder_DoesNotAffectHash()
    {
        var a = new Dictionary<string, object?> { ["project_id"] = 1, ["file_id"] = "a" };
        var b = new Dictionary<string, object?> { ["file_id"] = "a", ["project_id"] = 1 };

        Assert.Equal(Manager().CreateArgsHash("task", a), Manager().CreateArgsHash("task", b));
    }

    [Fact]
    public void DifferentTaskName_ProducesDifferentHash()
    {
        var args = new Dictionary<string, object?> { ["project_id"] = 1 };

        Assert.NotEqual(Manager().CreateArgsHash("task-a", args), Manager().CreateArgsHash("task-b", args));
    }

    [Fact]
    public void DifferentArgs_ProduceDifferentHash()
    {
        Assert.NotEqual(
            Manager().CreateArgsHash("task", new Dictionary<string, object?> { ["project_id"] = 1 }),
            Manager().CreateArgsHash("task", new Dictionary<string, object?> { ["project_id"] = 2 }));
    }

    [Fact]
    public void Hash_IsHexSha256()
    {
        var hash = Manager().CreateArgsHash("task", new Dictionary<string, object?> { ["project_id"] = 1 });

        Assert.Equal(64, hash.Length);
        Assert.All(hash, c => Assert.True(Uri.IsHexDigit(c) && !char.IsUpper(c)));
    }
}
