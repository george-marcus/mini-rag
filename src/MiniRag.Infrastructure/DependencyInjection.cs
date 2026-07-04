using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using MiniRag.Core.Configuration;
using MiniRag.Core.Features.Audit.Contracts;
using MiniRag.Core.Features.Documents.Contracts;
using MiniRag.Core.Features.Documents.Services;
using MiniRag.Core.Features.Projects.Contracts;
using MiniRag.Core.Features.Search.Contracts;
using MiniRag.Core.Features.Search.Services;
using MiniRag.Core.Features.Security.Contracts;
using MiniRag.Core.Features.Tasks.Contracts;
using MiniRag.Infrastructure.Common.Caching;
using MiniRag.Infrastructure.Features.Audit.Services;
using MiniRag.Infrastructure.Features.Documents.Services;
using MiniRag.Infrastructure.Features.Projects.Services;
using MiniRag.Infrastructure.Features.Search.Services;
using MiniRag.Infrastructure.Features.Security.Services;
using MiniRag.Infrastructure.Features.Tasks.Services;
using MiniRag.Infrastructure.Persistence;
using Npgsql;
using Polly;
using StackExchange.Redis;

namespace MiniRag.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddMiniRagInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = new AppSettings();
        configuration.GetSection(AppSettings.SectionName).Bind(settings);
        services.AddSingleton(settings);

        var connectionString = settings.Database.BuildConnectionString();
        services.AddDbContextFactory<MiniRagDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<MiniRagDbContext>>().CreateDbContext());
        services.AddSingleton(_ => new NpgsqlDataSourceBuilder(connectionString).Build());

        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(settings.Tasks.BuildRedisConfiguration()));

        services.AddHttpClient("ollama").AddStandardResilienceHandler(ConfigureLlmResilience);

        services.AddSingleton<ILlmProviderFactory, LlmProviderFactory>();
        services.AddSingleton<IVectorDbProviderFactory, VectorDbProviderFactory>();

        services.AddSingleton<ICacheStore, RedisCacheStore>();

        services.AddSingleton<LlmClients>(sp =>
        {
            var factory = sp.GetRequiredService<ILlmProviderFactory>();
            var s = sp.GetRequiredService<AppSettings>();

            var generation = factory.Create(s.Llm.GenerationBackend) ?? throw new InvalidOperationException($"Unknown generation backend: {s.Llm.GenerationBackend}");
            var embedding = factory.Create(s.Llm.EmbeddingBackend) ?? throw new InvalidOperationException($"Unknown embedding backend: {s.Llm.EmbeddingBackend}");

            if (s.Cache.Enabled)
            {
                var cache = sp.GetRequiredService<ICacheStore>();
                generation = new CachingLlmProvider(generation, cache, s.Cache, s.Llm);
                embedding = new CachingLlmProvider(embedding, cache, s.Cache, s.Llm);
            }

            generation.SetGenerationModel(s.Llm.GenerationModelId ?? throw new InvalidOperationException("GenerationModelId is not configured"));
            embedding.SetEmbeddingModel(s.Llm.EmbeddingModelId ?? throw new InvalidOperationException("EmbeddingModelId is not configured"), s.Llm.EmbeddingModelSize ?? 0);

            return new LlmClients { Generation = generation, Embedding = embedding };
        });

        services.AddSingleton<IVectorDbProvider>(sp =>
        {
            var factory = sp.GetRequiredService<IVectorDbProviderFactory>();
            var s = sp.GetRequiredService<AppSettings>();
            return factory.Create(s.VectorDb.Backend) ?? throw new InvalidOperationException($"Unknown vector db backend: {s.VectorDb.Backend}");
        });

        services.AddSingleton<ITemplateParser>(_ => new TemplateParser(settings.Localization.PrimaryLang, settings.Localization.DefaultLang));
        services.AddSingleton(settings.Retrieval);
        services.AddSingleton<IReranker>(_ => new MmrReranker(settings.Retrieval.MmrLambda));

        services.AddScoped<IProjectRepository, ProjectRepository>();
        services.AddScoped<IChunkRepository, ChunkRepository>();
        services.AddScoped<IAssetRepository, AssetRepository>();
        services.AddScoped<IIdempotencyManager, IdempotencyManager>();
        services.AddScoped<IAuditLogger, AuditLogger>();

        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();
        services.AddSingleton<IBruteForceProtectionService, BruteForceProtectionService>();

        services.AddSingleton<IFileStorage, FileStorage>();
        services.AddSingleton<IDocumentExtractor, FileDocumentExtractor>();
        services.AddSingleton<IProcessingService, ProcessingService>();
        services.AddSingleton<IDataService, DataService>();
        services.AddSingleton<INlpService, NlpService>();

        services.AddSingleton<ITaskResultStore, RedisTaskResultStore>();
        services.AddSingleton<IConversationStore, RedisConversationStore>();
        services.AddSingleton<ITaskQueuePublisher, MassTransitTaskPublisher>();

        return services;
    }

    private static void ConfigureLlmResilience(HttpStandardResilienceOptions options)
    {
        options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(60);
        options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(180);
        options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(120);
        options.Retry.MaxRetryAttempts = 3;
        options.Retry.BackoffType = DelayBackoffType.Exponential;
        options.Retry.UseJitter = true;
    }
}
