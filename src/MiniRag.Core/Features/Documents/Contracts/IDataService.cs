using MiniRag.Core.Features.Documents;
using MiniRag.Core.Features.Documents.Contracts;
using MiniRag.Core.Features.Documents.Services;
using MiniRag.Core.Features.Documents.Requests;
namespace MiniRag.Core.Features.Documents.Contracts;

public interface IDataService
{
    (bool IsValid, string Signal) ValidateUploadedFile(UploadValidationRequest request);
}
