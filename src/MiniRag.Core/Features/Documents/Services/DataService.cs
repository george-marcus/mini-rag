using MiniRag.Core.Configuration;
using MiniRag.Core.Constants;
using MiniRag.Core.Features.Documents.Contracts;
using MiniRag.Core.Features.Documents.Requests;

namespace MiniRag.Core.Features.Documents.Services;

public sealed class DataService : IDataService
{
    private const long SizeScale = 1_048_576;
    private readonly AppSettings _settings;

    public DataService(AppSettings settings) => _settings = settings;

    public (bool IsValid, string Signal) ValidateUploadedFile(UploadValidationRequest request)
    {
        if (request.ContentType is null || !_settings.Files.AllowedTypes.Contains(request.ContentType))
        {
            return (false, ResponseSignal.FileTypeNotSupported);
        }

        if (request.SizeBytes > _settings.Files.MaxSizeMb * SizeScale)
        {
            return (false, ResponseSignal.FileSizeExceeded);
        }

        return (true, ResponseSignal.FileValidatedSuccess);
    }
}
