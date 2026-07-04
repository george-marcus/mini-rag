namespace MiniRag.Core.Constants;

public enum VectorDbProvider
{
    PgVector,
}

public enum DistanceMethod
{
    Cosine,
    Dot,
}

public static class PgVectorColumns
{
    public const string Id = "id";
    public const string Text = "text";
    public const string Vector = "vector";
    public const string ChunkId = "chunk_id";
    public const string Metadata = "metadata";
    public const string TextSearch = "text_search";
    public const string Prefix = "pgvector";
}

public static class PgVectorHybridSearch
{
    public const string TextSearchConfig = "english";
    public const int RrfK = 60;
    public const int MinCandidatePool = 50;
    public const int CandidateMultiplier = 5;
}

public static class PgVectorDistanceMethod
{
    public const string Cosine = "vector_cosine_ops";
    public const string Dot = "vector_ip_ops";
}

public static class PgVectorDistanceOperator
{
    public const string Cosine = "<=>";
    public const string Dot = "<#>";
}

public static class PgVectorIndexType
{
    public const string Hnsw = "hnsw";
    public const string IvfFlat = "ivfflat";
}
