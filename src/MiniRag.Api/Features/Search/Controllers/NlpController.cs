using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MiniRag.Api.Hosting;
using MiniRag.Core.Constants;
using MiniRag.Core.Features.Documents.Services;
using MiniRag.Core.Features.Search.Requests;
using MiniRag.Core.Features.Search.Services;
using System.Text.Json;

namespace MiniRag.Api.Features.Search.Controllers;

[Authorize]
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/nlp")]
public sealed class NlpController : ControllerBase
{
    private readonly NlpQueryService _nlp;
    private readonly DocumentService _documents;
    private readonly ILogger<NlpController> _logger;

    public NlpController(NlpQueryService nlp, DocumentService documents, ILogger<NlpController> logger)
    {
        _nlp = nlp;
        _documents = documents;
        _logger = logger;
    }

    [HttpGet("projects")]
    public async Task<IActionResult> ListProjects([FromQuery] int page = 1, [FromQuery] int pageSize = 100, CancellationToken ct = default)
    {
        var result = await _documents.ListProjectsAsync(User, page, pageSize, ct);
        return result.ToActionResult();
    }

    [EnableRateLimiting("llm")]
    [HttpPost("index/search/{projectUuid:guid}")]
    public async Task<IActionResult> SearchIndex(Guid projectUuid, [FromBody] SearchRequest request, CancellationToken ct)
    {
        var result = await _nlp.SearchAsync(User, projectUuid, request, ct);
        return result.ToActionResult();
    }

    [EnableRateLimiting("llm")]
    [HttpPost("index/answer/{projectUuid:guid}")]
    public async Task<IActionResult> AnswerRag(Guid projectUuid, [FromBody] ChatRequest request, CancellationToken ct)
    {
        var result = await _nlp.AnswerAsync(User, projectUuid, request, ct);
        return result.ToActionResult();
    }

    [EnableRateLimiting("llm")]
    [HttpPost("index/answer/stream/{projectUuid:guid}")]
    public async Task AnswerRagStream(Guid projectUuid, [FromBody] ChatRequest request, CancellationToken ct)
    {
        var prepared = await _nlp.StreamAnswerAsync(User, projectUuid, request, ct);

        if (prepared.Failure is not null)
        {
            Response.StatusCode = prepared.Failure.Status.ToStatusCode();
            await Response.WriteAsJsonAsync(prepared.Failure.Body, ct);
            return;
        }

        Response.ContentType = "text/event-stream";
        Response.Headers["Cache-Control"] = "no-cache";
        Response.Headers["X-Accel-Buffering"] = "no";

        try
        {
            await foreach (var evt in prepared.Events!.WithCancellation(ct))
            {
                await WriteSseAsync(evt.Event, evt.Data, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while streaming RAG answer for project {ProjectUuid}", projectUuid);
            await TryWriteSseErrorAsync(ct);
        }
    }

    private async Task TryWriteSseErrorAsync(CancellationToken ct)
    {
        try
        {
            await WriteSseAsync("error", new { signal = ResponseSignal.RagAnswerError }, ct);
        }
        catch
        {
        }
    }

    private async Task WriteSseAsync(string eventName, object payload, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(payload);
        await Response.WriteAsync($"event: {eventName}\ndata: {json}\n\n", ct);
        await Response.Body.FlushAsync(ct);
    }
}
