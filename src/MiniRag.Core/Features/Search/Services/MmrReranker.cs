using MiniRag.Core.Domain.Models;
using MiniRag.Core.Features.Search.Contracts;

namespace MiniRag.Core.Features.Search.Services;

public sealed class MmrReranker : IReranker
{
    private readonly double _lambda;

    public MmrReranker(double lambda = 0.7) => _lambda = Math.Clamp(lambda, 0.0, 1.0);

    public IReadOnlyList<RetrievedDocument> Rerank(string query, IReadOnlyList<RetrievedDocument> candidates, int limit)
    {
        if (limit <= 0)
        {
            return Array.Empty<RetrievedDocument>();
        }
        if (candidates.Count <= 1 || candidates.Count <= limit)
        {
            return candidates.Take(limit).ToList();
        }

        var tokens = candidates.Select(c => Tokenize(c.Text)).ToList();

        var scores = candidates.Select(c => c.Score).ToList();
        var min = scores.Min();
        var max = scores.Max();
        double Relevance(int i) => max > min ? (scores[i] - min) / (max - min) : 1.0;

        var take = Math.Min(limit, candidates.Count);
        var selected = new List<int>(take);
        var remaining = Enumerable.Range(0, candidates.Count).ToList();

        while (selected.Count < take && remaining.Count > 0)
        {
            var bestIdx = remaining[0];
            var bestScore = double.NegativeInfinity;

            foreach (var i in remaining)
            {
                var maxSim = selected.Count == 0 ? 0.0 : selected.Max(j => Jaccard(tokens[i], tokens[j]));
                var mmr = (_lambda * Relevance(i)) - ((1 - _lambda) * maxSim);
                if (mmr > bestScore)
                {
                    bestScore = mmr;
                    bestIdx = i;
                }
            }

            selected.Add(bestIdx);
            remaining.Remove(bestIdx);
        }

        return selected.Select(i => candidates[i]).ToList();
    }

    private static double Jaccard(IReadOnlySet<string> a, IReadOnlySet<string> b)
    {
        if (a.Count == 0 || b.Count == 0)
        {
            return 0.0;
        }
        var intersection = a.Count <= b.Count ? a.Count(b.Contains) : b.Count(a.Contains);
        var union = a.Count + b.Count - intersection;
        return union == 0 ? 0.0 : (double)intersection / union;
    }

    private static IReadOnlySet<string> Tokenize(string text)
    {
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var token = new string(raw.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            if (token.Length > 1)
            {
                tokens.Add(token);
            }
        }
        return tokens;
    }
}
