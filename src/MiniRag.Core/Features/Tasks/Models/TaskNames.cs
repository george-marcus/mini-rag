namespace MiniRag.Core.Features.Tasks.Models;

public static class TaskNames
{
    public const string ProcessProjectFiles = "tasks.file_processing.process_project_files";
    public const string IndexDataContent = "tasks.data_indexing.index_data_content";
    public const string ProcessAndPushWorkflow = "tasks.process_workflow.process_and_push_workflow";
    public const string CleanExecutionsTable = "tasks.maintenance.clean_celery_executions_table";
}
