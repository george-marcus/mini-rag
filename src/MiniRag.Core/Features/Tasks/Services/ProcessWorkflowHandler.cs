using Microsoft.Extensions.Logging;
using MiniRag.Core.Features.Tasks.Models;

namespace MiniRag.Core.Features.Tasks.Services;

public sealed class ProcessWorkflowHandler
{
    private readonly FileProcessingHandler _fileProcessing;
    private readonly DataIndexingHandler _dataIndexing;
    private readonly ILogger<ProcessWorkflowHandler> _logger;

    public ProcessWorkflowHandler(FileProcessingHandler fileProcessing, DataIndexingHandler dataIndexing, ILogger<ProcessWorkflowHandler> logger)
    {
        _fileProcessing = fileProcessing;
        _dataIndexing = dataIndexing;
        _logger = logger;
    }

    public async Task RunAsync(ProcessAndPushWorkflowMessage message, string taskId, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Workflow started for project {ProjectId}", message.ProjectId);

        var processResult = await _fileProcessing.ProcessAsync(new ProcessProjectFilesMessage
        {
            ProjectId = message.ProjectId,
            FileId = message.FileId,
            ChunkSize = message.ChunkSize,
            OverlapSize = message.OverlapSize,
            DoReset = message.DoReset,
        }, taskId, cancellationToken);

        var projectId = processResult.TryGetValue("project_id", out var pid) && pid is not null ? Convert.ToInt32(pid) : message.ProjectId;
        var doReset = processResult.TryGetValue("do_reset", out var dr) && dr is not null ? Convert.ToInt32(dr) : message.DoReset;

        await _dataIndexing.IndexAsync(new IndexDataContentMessage { ProjectId = projectId, DoReset = doReset }, taskId, cancellationToken);
    }
}
