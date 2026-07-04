using MiniRag.Core.Constants;

namespace MiniRag.Core.Configuration;

public sealed class AppSettings
{
    public const string SectionName = "MiniRag";

    public string AppName { get; set; } = "Mini-RAG";
    public string AppVersion { get; set; } = "0.1";

    public FileSettings Files { get; set; } = new();
    public DatabaseSettings Database { get; set; } = new();
    public StorageSettings Storage { get; set; } = new();
    public LlmSettings Llm { get; set; } = new();
    public VectorDbSettings VectorDb { get; set; } = new();
    public RetrievalSettings Retrieval { get; set; } = new();
    public CacheSettings Cache { get; set; } = new();
    public LocalizationSettings Localization { get; set; } = new();
    public TaskSettings Tasks { get; set; } = new();
    public ApiSettings Api { get; set; } = new();
    public JwtSettings Jwt { get; set; } = new();
}

public sealed class FileSettings
{
    public List<string> AllowedTypes { get; set; } = new()
    {
        "text/plain",
        "application/pdf",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
    };
    public int MaxSizeMb { get; set; } = 10;
}

public sealed class DatabaseSettings
{
    public bool ApplyMigrationsOnStartup { get; set; }

    public string Username { get; set; } = "postgres";
    public string Password { get; set; } = "";
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5432;
    public string MainDatabase { get; set; } = "minirag";

    public string BuildConnectionString() =>
        $"Host={Host};Port={Port};Database={MainDatabase};Username={Username};Password={Password}";
}

public sealed class StorageSettings
{
    public string AssetsRootPath { get; set; } = "assets";
    public string TusUploadPath { get; set; } = "assets/uploads/tus";
}

public sealed class LlmSettings
{
    public LlmProvider GenerationBackend { get; set; } = LlmProvider.OpenAI;
    public LlmProvider EmbeddingBackend { get; set; } = LlmProvider.OpenAI;

    public string? OpenAiApiKey { get; set; }
    public string? OpenAiApiUrl { get; set; }
    public string? AnthropicApiKey { get; set; }
    public string? AnthropicApiUrl { get; set; }
    public string? OllamaApiUrl { get; set; }

    public List<string>? GenerationModelIdLiteral { get; set; }
    public string? GenerationModelId { get; set; }
    public string? EmbeddingModelId { get; set; }
    public int? EmbeddingModelSize { get; set; }

    public int InputDefaultMaxCharacters { get; set; } = 1024;
    public int GenerationDefaultMaxTokens { get; set; } = 1024;
    public float GenerationDefaultTemperature { get; set; } = 0.1f;
}

public sealed class VectorDbSettings
{
    public List<string>? BackendLiteral { get; set; }
    public VectorDbProvider Backend { get; set; } = VectorDbProvider.PgVector;
    public DistanceMethod DistanceMethod { get; set; } = DistanceMethod.Cosine;
    public int PgVecIndexThreshold { get; set; } = 100;
}

public sealed class RetrievalSettings
{
    public bool EnableReranking { get; set; } = true;
    public int RerankCandidateMultiplier { get; set; } = 3;
    public double MmrLambda { get; set; } = 0.7;
}

public sealed class CacheSettings
{
    public bool Enabled { get; set; } = true;
    public bool CacheEmbeddings { get; set; } = true;
    public bool CacheGeneration { get; set; } = true;

    public int EmbeddingTtlSeconds { get; set; } = 604800;
    public int GenerationTtlSeconds { get; set; } = 86400;

    public float GenerationMaxTemperatureToCache { get; set; } = 0.3f;
}

public sealed class LocalizationSettings
{
    public string PrimaryLang { get; set; } = "en";
    public string DefaultLang { get; set; } = "en";
}

public sealed class TaskSettings
{
    public string BrokerHost { get; set; } = "localhost";
    public int BrokerPort { get; set; } = 5672;
    public string BrokerUser { get; set; } = "guest";
    public string BrokerPassword { get; set; } = "";
    public string BrokerVHost { get; set; } = "/";

    public string RedisHost { get; set; } = "localhost";
    public int RedisPort { get; set; } = 6379;
    public string RedisPassword { get; set; } = "";
    public int RedisDatabase { get; set; }

    public int TimeLimit { get; set; } = 600;
    public int ResultExpiresSeconds { get; set; } = 3600;
    public int ConversationExpiresSeconds { get; set; } = 86400;
    public int WorkerConcurrency { get; set; } = 2;

    public MaintenanceSettings Maintenance { get; set; } = new();

    public string BuildRedisConfiguration()
    {
        var config = $"{RedisHost}:{RedisPort},defaultDatabase={RedisDatabase}";
        if (!string.IsNullOrEmpty(RedisPassword))
        {
            config += $",password={RedisPassword}";
        }
        return config;
    }
}

public sealed class MaintenanceSettings
{
    public int IntervalSeconds { get; set; } = 3600;
    public int RetentionSeconds { get; set; } = 86400;
}

public sealed class ApiSettings
{
    public List<string> CorsAllowedOrigins { get; set; } = new();
    public bool AllowCrossSiteCookies { get; set; }
    public RateLimitSettings RateLimit { get; set; } = new();
}

public sealed class RateLimitSettings
{
    public int PermitPerMinute { get; set; } = 120;
    public int AuthPermitPerMinute { get; set; } = 10;
    public int LlmPermitPerMinute { get; set; } = 20;
}

public sealed class JwtSettings
{
    public string Issuer { get; set; } = "MiniRag";
    public string Audience { get; set; } = "MiniRag";
    public string Key { get; set; } = "";
    public int AccessTokenMinutes { get; set; } = 10;
    public int RefreshTokenDays { get; set; } = 30;
    public int MaxActiveTokensPerUser { get; set; } = 5;
}
