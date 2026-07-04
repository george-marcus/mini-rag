using Microsoft.Extensions.Logging;
using MiniRag.Core.Configuration;
using MiniRag.Core.Constants;
using MiniRag.Core.Features.Search.Contracts;
using Npgsql;

namespace MiniRag.Infrastructure.Features.Search.Services;

public sealed class VectorDbProviderFactory : IVectorDbProviderFactory
{
    private readonly AppSettings _config;
    private readonly NpgsqlDataSource _dataSource;
    private readonly ILoggerFactory _loggerFactory;

    public VectorDbProviderFactory(AppSettings config, NpgsqlDataSource dataSource,
        ILoggerFactory loggerFactory)
    {
        _config = config;
        _dataSource = dataSource;
        _loggerFactory = loggerFactory;
    }

    public IVectorDbProvider? Create(VectorDbProvider provider)
    {
        return provider switch
        {
            VectorDbProvider.PgVector => new PgVectorProvider(
                dataSource: _dataSource,
                defaultVectorSize: _config.Llm.EmbeddingModelSize ?? 0,
                distanceMethod: _config.VectorDb.DistanceMethod,
                indexThreshold: _config.VectorDb.PgVecIndexThreshold,
                logger: _loggerFactory.CreateLogger<PgVectorProvider>()),

            _ => null,
        };
    }
}
