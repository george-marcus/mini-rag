using Microsoft.Extensions.Logging;
using MiniRag.Core.Constants;
using MiniRag.Core.Domain.Models;
using MiniRag.Core.Features.Search.Contracts;
using Npgsql;
using System.Text;
using System.Text.Json;

namespace MiniRag.Infrastructure.Features.Search.Services;

public sealed class PgVectorProvider : IVectorDbProvider
{
    private readonly NpgsqlDataSource _dataSource;
    private readonly ILogger<PgVectorProvider> _logger;
    private readonly int _indexThreshold;
    private readonly DistanceMethod _distanceMethod;
    private readonly string? _distanceOpClass;
    private readonly string _distanceOperator;
    private const string TablePrefix = PgVectorColumns.Prefix;
    private const int MaxInsertBatchSize = 1000;

    public PgVectorProvider(NpgsqlDataSource dataSource, int defaultVectorSize, DistanceMethod distanceMethod, int indexThreshold, ILogger<PgVectorProvider> logger)
    {
        _dataSource = dataSource;
        DefaultVectorSize = defaultVectorSize;
        _indexThreshold = indexThreshold;
        _logger = logger;

        _distanceMethod = distanceMethod;
        _distanceOpClass = distanceMethod switch
        {
            DistanceMethod.Cosine => PgVectorDistanceMethod.Cosine,
            DistanceMethod.Dot => PgVectorDistanceMethod.Dot,
            _ => null,
        };
        _distanceOperator = distanceMethod switch
        {
            DistanceMethod.Dot => PgVectorDistanceOperator.Dot,
            _ => PgVectorDistanceOperator.Cosine,
        };
    }

    public int DefaultVectorSize { get; }

    private string SimilarityScoreSql(string vectorParam) => _distanceMethod == DistanceMethod.Dot
        ? $"({PgVectorColumns.Vector} {_distanceOperator} {vectorParam}) * -1"
        : $"1 - ({PgVectorColumns.Vector} {_distanceOperator} {vectorParam})";

    private static string IndexName(string collectionName) => $"{collectionName}_vector_idx";

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
            await using (var check = new NpgsqlCommand("SELECT 1 FROM pg_extension WHERE extname = 'vector'", conn))
            {
                var exists = await check.ExecuteScalarAsync(cancellationToken);
                if (exists is null)
                {
                    await using var create = new NpgsqlCommand("CREATE EXTENSION vector", conn);
                    await create.ExecuteNonQueryAsync(cancellationToken);
                }
            }
        }
        catch (Exception e)
        {
            _logger.LogWarning("Vector extension setup: {Message}", e.Message);
        }
    }

    public Task DisconnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public async Task<bool> IsCollectionExistedAsync(string collectionName, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand("SELECT 1 FROM pg_tables WHERE tablename = @name", conn);
        cmd.Parameters.AddWithValue("name", collectionName);
        var result = await cmd.ExecuteScalarAsync(cancellationToken);
        return result is not null;
    }

    public async Task<IReadOnlyList<string>> ListAllCollectionsAsync(CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand("SELECT tablename FROM pg_tables WHERE tablename LIKE @prefix", conn);
        cmd.Parameters.AddWithValue("prefix", TablePrefix);
        var records = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            records.Add(reader.GetString(0));
        return records;
    }

    public async Task<object?> GetCollectionInfoAsync(string collectionName, CancellationToken cancellationToken = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        await using (var existsCmd = new NpgsqlCommand("SELECT 1 FROM pg_tables WHERE tablename = @name", conn))
        {
            existsCmd.Parameters.AddWithValue("name", collectionName);
            if (await existsCmd.ExecuteScalarAsync(cancellationToken) is null)
                return null;
        }

        await using var countCmd = new NpgsqlCommand($"SELECT COUNT(*) FROM {collectionName}", conn);
        var count = Convert.ToInt64(await countCmd.ExecuteScalarAsync(cancellationToken));

        return new Dictionary<string, object?>
        {
            ["name"] = collectionName,
            ["record_count"] = count,
            ["has_records"] = count > 0,
        };
    }

    public async Task<bool> DeleteCollectionAsync(string collectionName, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Deleting collection: {Collection}", collectionName);
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand($"DROP TABLE IF EXISTS {collectionName}", conn);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
        return true;
    }

    public async Task<bool> CreateCollectionAsync(string collectionName, int embeddingSize, bool doReset = false, CancellationToken cancellationToken = default)
    {
        if (doReset)
        {
            await DeleteCollectionAsync(collectionName, cancellationToken);
        }

        if (await IsCollectionExistedAsync(collectionName, cancellationToken))
        {
            return false;
        }

        _logger.LogInformation("Creating collection: {Collection}", collectionName);
        var sql =
            $"CREATE TABLE {collectionName} (" +
            $"{PgVectorColumns.Id} bigserial PRIMARY KEY," +
            $"{PgVectorColumns.Text} text, " +
            $"{PgVectorColumns.Vector} vector({embeddingSize}), " +
            $"{PgVectorColumns.Metadata} jsonb DEFAULT '{{}}', " +
            $"{PgVectorColumns.ChunkId} integer, " +
            $"FOREIGN KEY ({PgVectorColumns.ChunkId}) REFERENCES \"Chunks\"(\"ChunkId\"))";

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(cancellationToken);

        await EnsureFullTextObjectsAsync(conn, collectionName, cancellationToken);
        return true;
    }

    private static string FullTextIndexName(string collectionName) => $"{collectionName}_ts_idx";

    private static async Task EnsureFullTextObjectsAsync(NpgsqlConnection conn, string collectionName, CancellationToken cancellationToken)
    {
        await using (var colCheck = new NpgsqlCommand(
            "SELECT 1 FROM information_schema.columns WHERE table_name = @table AND column_name = @column", conn))
        {
            colCheck.Parameters.AddWithValue("table", collectionName);
            colCheck.Parameters.AddWithValue("column", PgVectorColumns.TextSearch);
            if (await colCheck.ExecuteScalarAsync(cancellationToken) is null)
            {
                var addColumn =
                    $"ALTER TABLE {collectionName} ADD COLUMN {PgVectorColumns.TextSearch} tsvector " +
                    $"GENERATED ALWAYS AS (to_tsvector('{PgVectorHybridSearch.TextSearchConfig}', " +
                    $"coalesce({PgVectorColumns.Text}, ''))) STORED";
                await using var alter = new NpgsqlCommand(addColumn, conn);
                await alter.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        var indexSql = $"CREATE INDEX IF NOT EXISTS {FullTextIndexName(collectionName)} " +
                       $"ON {collectionName} USING GIN ({PgVectorColumns.TextSearch})";
        await using var index = new NpgsqlCommand(indexSql, conn);
        await index.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<bool> IsIndexExistedAsync(string collectionName, CancellationToken cancellationToken)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var cmd = new NpgsqlCommand(
            "SELECT 1 FROM pg_indexes WHERE tablename = @name AND indexname = @index", conn);
        cmd.Parameters.AddWithValue("name", collectionName);
        cmd.Parameters.AddWithValue("index", IndexName(collectionName));
        return await cmd.ExecuteScalarAsync(cancellationToken) is not null;
    }

    private async Task<bool> CreateVectorIndexAsync(string collectionName,
        string indexType = PgVectorIndexType.Hnsw, CancellationToken cancellationToken = default)
    {
        if (await IsIndexExistedAsync(collectionName, cancellationToken))
            return false;

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);

        await using (var countCmd = new NpgsqlCommand($"SELECT COUNT(*) FROM {collectionName}", conn))
        {
            var count = Convert.ToInt64(await countCmd.ExecuteScalarAsync(cancellationToken));
            if (count < _indexThreshold)
                return false;
        }

        _logger.LogInformation("START: Creating vector index for collection: {Collection}", collectionName);
        var sql = $"CREATE INDEX {IndexName(collectionName)} ON {collectionName} " +
                  $"USING {indexType} ({PgVectorColumns.Vector} {_distanceOpClass})";
        await using (var cmd = new NpgsqlCommand(sql, conn))
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        _logger.LogInformation("END: Created vector index for collection: {Collection}", collectionName);
        return true;
    }

    public async Task<bool> InsertOneAsync(string collectionName, string text, IReadOnlyList<float> vector,
        IReadOnlyDictionary<string, object?>? metadata = null, string? recordId = null,
        CancellationToken cancellationToken = default)
    {
        if (!await IsCollectionExistedAsync(collectionName, cancellationToken))
        {
            _logger.LogError("Can not insert new record to non-existed collection: {Collection}", collectionName);
            return false;
        }
        if (string.IsNullOrEmpty(recordId))
        {
            _logger.LogError("Can not insert new record without chunk_id: {Collection}", collectionName);
            return false;
        }

        var metadataJson = metadata is not null ? JsonSerializer.Serialize(metadata) : "{}";

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        var sql = $"INSERT INTO {collectionName} " +
                  $"({PgVectorColumns.Text}, {PgVectorColumns.Vector}, {PgVectorColumns.Metadata}, {PgVectorColumns.ChunkId}) " +
                  "VALUES (@text, @vector::vector, @metadata::jsonb, @chunk_id)";
        await using (var cmd = new NpgsqlCommand(sql, conn))
        {
            cmd.Parameters.AddWithValue("text", text);
            cmd.Parameters.AddWithValue("vector", FormatVector(vector));
            cmd.Parameters.AddWithValue("metadata", metadataJson);
            cmd.Parameters.AddWithValue("chunk_id", int.Parse(recordId));
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }

        await CreateVectorIndexAsync(collectionName, cancellationToken: cancellationToken);
        return true;
    }

    public async Task<bool> InsertManyAsync(string collectionName, IReadOnlyList<string> texts,
        IReadOnlyList<float[]> vectors, IReadOnlyList<string?>? metadata = null,
        IReadOnlyList<int>? recordIds = null, int batchSize = 50, CancellationToken cancellationToken = default)
    {
        if (!await IsCollectionExistedAsync(collectionName, cancellationToken))
        {
            _logger.LogError("Can not insert new records to non-existed collection: {Collection}", collectionName);
            return false;
        }
        if (recordIds is null || vectors.Count != recordIds.Count)
        {
            _logger.LogError("Invalid data items for collection: {Collection}", collectionName);
            return false;
        }

        var meta = metadata is { Count: > 0 } ? metadata : Enumerable.Repeat<string?>(null, texts.Count).ToList();

        batchSize = Math.Clamp(batchSize, 1, MaxInsertBatchSize);

        var insertPrefix = $"INSERT INTO {collectionName} " +
                           $"({PgVectorColumns.Text}, {PgVectorColumns.Vector}, {PgVectorColumns.Metadata}, {PgVectorColumns.ChunkId}) VALUES ";

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using (var transaction = await conn.BeginTransactionAsync(cancellationToken))
        {
            for (var i = 0; i < texts.Count; i += batchSize)
            {
                var end = Math.Min(i + batchSize, texts.Count);
                var values = new StringBuilder(insertPrefix);
                await using var cmd = new NpgsqlCommand { Connection = conn, Transaction = transaction };

                for (var j = i; j < end; j++)
                {
                    if (j > i)
                    {
                        values.Append(", ");
                    }
                    values.Append($"(@text{j}, @vector{j}::vector, @metadata{j}::jsonb, @chunk_id{j})");
                    cmd.Parameters.AddWithValue($"text{j}", texts[j]);
                    cmd.Parameters.AddWithValue($"vector{j}", FormatVector(vectors[j]));
                    cmd.Parameters.AddWithValue($"metadata{j}", string.IsNullOrEmpty(meta[j]) ? "{}" : meta[j]!);
                    cmd.Parameters.AddWithValue($"chunk_id{j}", recordIds[j]);
                }

                cmd.CommandText = values.ToString();
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        await CreateVectorIndexAsync(collectionName, cancellationToken: cancellationToken);
        return true;
    }

    public async Task<bool> DeleteByChunkIdsAsync(string collectionName, IReadOnlyList<int> chunkIds,
        CancellationToken cancellationToken = default)
    {
        if (chunkIds.Count == 0)
        {
            return true;
        }
        if (!await IsCollectionExistedAsync(collectionName, cancellationToken))
        {
            return false;
        }

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        var sql = $"DELETE FROM {collectionName} WHERE {PgVectorColumns.ChunkId} = ANY(@ids)";
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("ids", chunkIds.ToArray());
        await cmd.ExecuteNonQueryAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<RetrievedDocument>?> SearchByVectorAsync(string collectionName,
        IReadOnlyList<float> vector, int limit, CancellationToken cancellationToken = default)
    {
        if (!await IsCollectionExistedAsync(collectionName, cancellationToken))
        {
            _logger.LogError("Can not search for records in a non-existed collection: {Collection}", collectionName);
            return null;
        }

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        var sql = $"SELECT {PgVectorColumns.Text} as text, " +
                  $"{SimilarityScoreSql("@vector::vector")} as score, " +
                  $"{PgVectorColumns.ChunkId} as chunk_id " +
                  $"FROM {collectionName} ORDER BY score DESC LIMIT @limit";
        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("vector", FormatVector(vector));
        cmd.Parameters.AddWithValue("limit", limit);

        var results = new List<RetrievedDocument>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            results.Add(new RetrievedDocument
            {
                Text = reader.GetString(0),
                Score = reader.GetDouble(1),
                ChunkId = reader.IsDBNull(2) ? null : reader.GetInt32(2),
            });

        return results;
    }

    public async Task<IReadOnlyList<RetrievedDocument>?> SearchHybridAsync(string collectionName, IReadOnlyList<float> vector, string queryText, int limit, CancellationToken cancellationToken = default)
    {
        if (!await IsCollectionExistedAsync(collectionName, cancellationToken))
        {
            _logger.LogError("Can not search for records in a non-existed collection: {Collection}", collectionName);
            return null;
        }

        if (string.IsNullOrWhiteSpace(queryText))
        {
            return await SearchByVectorAsync(collectionName, vector, limit, cancellationToken);
        }

        await using var conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await EnsureFullTextObjectsAsync(conn, collectionName, cancellationToken);

        var candidates = Math.Max(limit * PgVectorHybridSearch.CandidateMultiplier, PgVectorHybridSearch.MinCandidatePool);

        var sql = $@"
WITH semantic AS (
    SELECT {PgVectorColumns.Id} AS id,
           ROW_NUMBER() OVER (ORDER BY {PgVectorColumns.Vector} {_distanceOperator} @vector::vector) AS rank
    FROM {collectionName}
    ORDER BY {PgVectorColumns.Vector} {_distanceOperator} @vector::vector
    LIMIT @candidates
),
lexical AS (
    SELECT {PgVectorColumns.Id} AS id,
           ROW_NUMBER() OVER (ORDER BY ts_rank_cd({PgVectorColumns.TextSearch}, q) DESC) AS rank
    FROM {collectionName}, plainto_tsquery('{PgVectorHybridSearch.TextSearchConfig}', @query) q
    WHERE {PgVectorColumns.TextSearch} @@ q
    ORDER BY ts_rank_cd({PgVectorColumns.TextSearch}, q) DESC
    LIMIT @candidates
),
fused AS (
    SELECT COALESCE(s.id, l.id) AS id,
           (COALESCE(1.0 / (@rrf_k + s.rank), 0.0) + COALESCE(1.0 / (@rrf_k + l.rank), 0.0))::double precision AS score
    FROM semantic s FULL OUTER JOIN lexical l ON s.id = l.id
)
SELECT c.{PgVectorColumns.Text} AS text, f.score AS score, c.{PgVectorColumns.ChunkId} AS chunk_id
FROM fused f JOIN {collectionName} c ON c.{PgVectorColumns.Id} = f.id
ORDER BY f.score DESC
LIMIT @limit";

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("vector", FormatVector(vector));
        cmd.Parameters.AddWithValue("query", queryText);
        cmd.Parameters.AddWithValue("candidates", candidates);
        cmd.Parameters.AddWithValue("rrf_k", PgVectorHybridSearch.RrfK);
        cmd.Parameters.AddWithValue("limit", limit);

        var results = new List<RetrievedDocument>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            results.Add(new RetrievedDocument
            {
                Text = reader.GetString(0),
                Score = reader.GetDouble(1),
                ChunkId = reader.IsDBNull(2) ? null : reader.GetInt32(2),
            });

        return results;
    }

    private static string FormatVector(IReadOnlyList<float> vector)
    {
        var sb = new StringBuilder("[");
        for (var i = 0; i < vector.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(vector[i].ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        sb.Append(']');
        return sb.ToString();
    }
}
