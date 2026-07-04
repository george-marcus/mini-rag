using MiniRag.Core.Configuration;
using MiniRag.Core.Features.Documents.Contracts;
using MiniRag.Core.Features.Documents.Services;

namespace MiniRag.Infrastructure.Features.Documents.Services;

public sealed class FileStorage : IFileStorage
{
    private readonly string _filesDir;
    private readonly string _databaseDir;

    public FileStorage(AppSettings settings)
    {
        var root = Path.GetFullPath(settings.Storage.AssetsRootPath);
        _filesDir = Path.Combine(root, "files");
        _databaseDir = Path.Combine(root, "database");
    }

    public string GetProjectPath(int projectId)
    {
        var dir = Path.Combine(_filesDir, projectId.ToString());
        Directory.CreateDirectory(dir);
        return dir;
    }

    public string GetDatabasePath(string dbName)
    {
        var dir = Path.Combine(_databaseDir, dbName);
        Directory.CreateDirectory(dir);
        return dir;
    }

    public (string FilePath, string FileId) GenerateUniqueFilePath(string originalFileName, int projectId)
    {
        var projectPath = GetProjectPath(projectId);
        var cleanedName = FileNaming.GetCleanFileName(originalFileName);

        var randomKey = FileNaming.GenerateRandomString();
        var fileId = randomKey + "_" + cleanedName;
        var newPath = Path.Combine(projectPath, fileId);

        while (File.Exists(newPath))
        {
            randomKey = FileNaming.GenerateRandomString();
            fileId = randomKey + "_" + cleanedName;
            newPath = Path.Combine(projectPath, fileId);
        }

        return (newPath, fileId);
    }

    public void DeleteProjectFiles(int projectId)
    {
        var dir = Path.Combine(_filesDir, projectId.ToString());
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    public void DeleteFile(int projectId, string fileId)
    {
        var projectPath = Path.GetFullPath(GetProjectPath(projectId));
        var fullPath = Path.GetFullPath(Path.Combine(projectPath, fileId));

        if (!fullPath.StartsWith(projectPath + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            return;
        }

        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }
    }
}
