using MiniRag.Core.Configuration;
using MiniRag.Infrastructure.Features.Documents.Services;
using Xunit;

namespace MiniRag.Tests;

public sealed class FileStorageTests : IDisposable
{
    private readonly string _root;
    private readonly FileStorage _storage;

    public FileStorageTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "minirag-tests-" + Guid.NewGuid().ToString("N"));
        var settings = new AppSettings();
        settings.Storage.AssetsRootPath = _root;
        _storage = new FileStorage(settings);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void DeleteFile_RemovesFileWithinProject()
    {
        var projectPath = _storage.GetProjectPath(1);
        var path = Path.Combine(projectPath, "key_doc.txt");
        File.WriteAllText(path, "hello");

        _storage.DeleteFile(1, "key_doc.txt");

        Assert.False(File.Exists(path));
    }

    [Fact]
    public void DeleteFile_DoesNotEscapeProjectDirectory()
    {
        _storage.GetProjectPath(1);
        var victim = Path.Combine(_root, "files", "victim.txt");
        File.WriteAllText(victim, "keep me");

        _storage.DeleteFile(1, Path.Combine("..", "victim.txt"));
        Assert.True(File.Exists(victim));
    }

    [Fact]
    public void DeleteProjectFiles_RemovesTheProjectDirectory()
    {
        var projectPath = _storage.GetProjectPath(2);
        File.WriteAllText(Path.Combine(projectPath, "a.txt"), "x");
        File.WriteAllText(Path.Combine(projectPath, "b.txt"), "y");

        _storage.DeleteProjectFiles(2);

        Assert.False(Directory.Exists(projectPath));
    }

    [Fact]
    public void DeleteProjectFiles_NoThrow_WhenMissing()
    {
        _storage.DeleteProjectFiles(999);
    }
}
