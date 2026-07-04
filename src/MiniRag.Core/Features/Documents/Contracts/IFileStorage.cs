namespace MiniRag.Core.Features.Documents.Contracts;

public interface IFileStorage
{
    string GetProjectPath(int projectId);
    string GetDatabasePath(string dbName);
    (string FilePath, string FileId) GenerateUniqueFilePath(string originalFileName, int projectId);
    void DeleteProjectFiles(int projectId);
    void DeleteFile(int projectId, string fileId);
}
