using MiniRag.Core.Features.Documents.Services;
using Xunit;

namespace MiniRag.Tests;

public sealed class FileNamingTests
{
    [Fact]
    public void GetCleanFileName_StripsSpecialCharsButKeepsWordCharsAndDots()
    {
        Assert.Equal("report2.pdf", FileNaming.GetCleanFileName("re port@2!.pdf"));
    }

    [Fact]
    public void GetCleanFileName_PreservesExtensionDot()
    {
        Assert.Equal("my_notes.txt", FileNaming.GetCleanFileName("my_notes.txt"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(12)]
    [InlineData(32)]
    public void GenerateRandomString_HasRequestedLengthAndAlphabet(int length)
    {
        var value = FileNaming.GenerateRandomString(length);

        Assert.Equal(length, value.Length);
        Assert.All(value, c => Assert.True(char.IsLower(c) || char.IsDigit(c)));
    }

    [Fact]
    public void GenerateRandomString_IsNotConstant()
    {
        Assert.NotEqual(FileNaming.GenerateRandomString(24), FileNaming.GenerateRandomString(24));
    }
}
