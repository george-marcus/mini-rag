using Microsoft.Extensions.Configuration;

namespace MiniRag.Infrastructure.Common.Configuration;

public static class SecretsConfiguration
{
    public const string DefaultSecretsDirectory = "/run/secrets";

    public static IConfigurationBuilder AddDockerSecrets(this IConfigurationBuilder builder, string? directory = null)
    {
        directory ??= Environment.GetEnvironmentVariable("MINIRAG_SECRETS_DIR") ?? DefaultSecretsDirectory;
        if (!Directory.Exists(directory))
        {
            return builder;
        }

        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(directory))
        {
            var key = Path.GetFileName(file).Replace("__", ConfigurationPath.KeyDelimiter);
            values[key] = File.ReadAllText(file).TrimEnd('\r', '\n');
        }

        return builder.AddInMemoryCollection(values);
    }
}
