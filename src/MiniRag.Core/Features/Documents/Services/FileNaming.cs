using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace MiniRag.Core.Features.Documents.Services;

public static partial class FileNaming
{
    private const string Alphabet = "abcdefghijklmnopqrstuvwxyz0123456789";

    public static string GenerateRandomString(int length = 12)
    {
        var chars = new char[length];
        for (var i = 0; i < length; i++)
        {
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }
        return new string(chars);
    }

    public static string GetCleanFileName(string originalFileName)
    {
        var cleaned = SpecialCharsRegex().Replace(originalFileName.Trim(), string.Empty);
        cleaned = cleaned.Replace(" ", "_");
        return cleaned;
    }

    [GeneratedRegex(@"[^\w.]")]
    private static partial Regex SpecialCharsRegex();
}
