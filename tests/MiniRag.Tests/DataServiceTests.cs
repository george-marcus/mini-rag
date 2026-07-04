using MiniRag.Core.Configuration;
using MiniRag.Core.Constants;
using MiniRag.Core.Features.Documents.Requests;
using MiniRag.Core.Features.Documents.Services;
using Xunit;

namespace MiniRag.Tests;

public sealed class DataServiceTests
{
    private static DataService Service()
    {
        var settings = new AppSettings();
        settings.Files.AllowedTypes = new List<string> { "text/plain" };
        settings.Files.MaxSizeMb = 10;
        return new DataService(settings);
    }

    [Fact]
    public void ValidFile_IsAccepted()
    {
        var (isValid, signal) = Service().ValidateUploadedFile(new UploadValidationRequest
        {
            ContentType = "text/plain",
            SizeBytes = 5 * 1_048_576,
        });

        Assert.True(isValid);
        Assert.Equal(ResponseSignal.FileValidatedSuccess, signal);
    }

    [Fact]
    public void NullContentType_IsRejected()
    {
        var (isValid, signal) = Service().ValidateUploadedFile(new UploadValidationRequest
        {
            ContentType = null,
            SizeBytes = 1,
        });

        Assert.False(isValid);
        Assert.Equal(ResponseSignal.FileTypeNotSupported, signal);
    }

    [Fact]
    public void DisallowedContentType_IsRejected()
    {
        var (isValid, signal) = Service().ValidateUploadedFile(new UploadValidationRequest
        {
            ContentType = "application/x-msdownload",
            SizeBytes = 1,
        });

        Assert.False(isValid);
        Assert.Equal(ResponseSignal.FileTypeNotSupported, signal);
    }

    [Fact]
    public void OversizeFile_IsRejected()
    {
        var (isValid, signal) = Service().ValidateUploadedFile(new UploadValidationRequest
        {
            ContentType = "text/plain",
            SizeBytes = 11L * 1_048_576,
        });

        Assert.False(isValid);
        Assert.Equal(ResponseSignal.FileSizeExceeded, signal);
    }

    [Fact]
    public void SizeExactlyAtLimit_IsAccepted()
    {
        var (isValid, _) = Service().ValidateUploadedFile(new UploadValidationRequest
        {
            ContentType = "text/plain",
            SizeBytes = 10L * 1_048_576,
        });

        Assert.True(isValid);
    }
}
