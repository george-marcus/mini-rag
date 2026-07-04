using Microsoft.AspNetCore.Authorization;
using MiniRag.Api.Features.Security.Services;
using MiniRag.Core.Common;
using MiniRag.Core.Configuration;
using MiniRag.Core.Features.Documents.Contracts;
using MiniRag.Core.Features.Documents.Requests;
using MiniRag.Core.Features.Documents.Services;
using MiniRag.Core.Features.Projects.Contracts;
using MiniRag.Core.Features.Security;
using System.Net;
using System.Text;
using tusdotnet;
using tusdotnet.Interfaces;
using tusdotnet.Models;
using tusdotnet.Models.Configuration;
using tusdotnet.Stores;

namespace MiniRag.Api.Features.Documents.Services;

public static class TusUploadConfiguration
{
    public static IEndpointConventionBuilder MapTusUploadEndpoint(this WebApplication app)
    {
        var settings = app.Services.GetRequiredService<AppSettings>();
        var storagePath = Path.GetFullPath(settings.Storage.TusUploadPath);
        Directory.CreateDirectory(storagePath);
        return app.MapTus("/api/v1/data/tus", _ => Task.FromResult(BuildConfiguration(storagePath, settings))).DisableRateLimiting();
    }

    private static DefaultTusConfiguration BuildConfiguration(string storagePath, AppSettings settings)
    {
        return new DefaultTusConfiguration
        {
            Store = new TusDiskStore(storagePath),
            MaxAllowedUploadSizeInBytesLong = (long)settings.Files.MaxSizeMb * 1_048_576,
            Events = new Events
            {
                OnAuthorizeAsync = OnAuthorizeAsync,
                OnBeforeCreateAsync = OnBeforeCreateAsync,
                OnFileCompleteAsync = OnFileCompleteAsync,
            },
        };
    }

    private static Task OnAuthorizeAsync(AuthorizeContext eventContext)
    {
        if (eventContext.HttpContext.Request.Method == "OPTIONS")
        {
            return Task.CompletedTask;
        }

        var user = eventContext.HttpContext.User;
        if (!(user.Identity?.IsAuthenticated ?? false))
        {
            eventContext.FailRequest(HttpStatusCode.Unauthorized);
            return Task.CompletedTask;
        }

        if (!user.IsInRole(Permissions.AdminRole))
        {
            eventContext.FailRequest(HttpStatusCode.Forbidden, "Only administrators can upload files.");
        }

        return Task.CompletedTask;
    }

    private static async Task OnBeforeCreateAsync(BeforeCreateContext eventContext)
    {
        var services = eventContext.HttpContext.RequestServices;
        var user = eventContext.HttpContext.User;

        var projectUuidStr = GetMetadataValue(eventContext.Metadata, "projectUuid");
        if (!Guid.TryParse(projectUuidStr, out var projectUuid))
        {
            eventContext.FailRequest("A valid 'projectUuid' metadata value is required.");
            return;
        }

        var contentType = GetMetadataValue(eventContext.Metadata, "filetype");
        var dataService = services.GetRequiredService<IDataService>();
        var (isValid, signal) = dataService.ValidateUploadedFile(new UploadValidationRequest
        {
            ContentType = contentType,
            SizeBytes = eventContext.UploadLength,
        });
        if (!isValid)
        {
            eventContext.FailRequest(signal);
            return;
        }

        var projects = services.GetRequiredService<IProjectRepository>();
        var authorization = services.GetRequiredService<IAuthorizationService>();

        var project = await projects.GetProjectByUuidAsync(projectUuid, eventContext.CancellationToken);
        if (project is null)
        {
            eventContext.FailRequest(HttpStatusCode.NotFound, "Project not found.");
            return;
        }
        var authorized = await authorization.AuthorizeAsync(user, project, ResourceOperations.Access);
        if (!authorized.Succeeded)
        {
            eventContext.FailRequest(HttpStatusCode.Forbidden, "You do not have access to this project.");
        }
    }

    private static async Task OnFileCompleteAsync(FileCompleteContext eventContext)
    {
        var services = eventContext.HttpContext.RequestServices;
        var logger = services.GetRequiredService<ILogger<DocumentService>>();

        ITusFile file = await eventContext.GetFileAsync();
        var metadata = await file.GetMetadataAsync(eventContext.CancellationToken);

        var projectUuidStr = GetMetadataValue(metadata, "projectUuid");
        if (!Guid.TryParse(projectUuidStr, out var projectUuid))
        {
            logger.LogError("TUS upload {FileId} completed without a valid projectUuid; discarding.", file.Id);
            await DeleteTusFileAsync(eventContext, file);
            return;
        }

        var fileName = GetMetadataValue(metadata, "filename") ?? "upload";
        var contentType = GetMetadataValue(metadata, "filetype");
        var requiredPermission = GetMetadataValue(metadata, "requiredPermission");

        var documents = services.GetRequiredService<DocumentService>();
        var content = await file.GetContentAsync(eventContext.CancellationToken);
        var size = content.Length;

        // Reuses the same authorize → validate → store → record → audit path as the multipart upload.
        var result = await documents.CreateAssetAsync(eventContext.HttpContext.User, projectUuid, content,
            fileName, contentType, size, requiredPermission, eventContext.CancellationToken);

        if (result.Status != ResultStatus.Ok)
        {
            logger.LogError("TUS upload {FileId} for project {ProjectUuid} failed to persist (status {Status}).",
                file.Id, projectUuid, result.Status);
            return;
        }

        logger.LogInformation("TUS upload complete: stored asset for project {ProjectUuid}.", projectUuid);
        await DeleteTusFileAsync(eventContext, file);
    }

    private static async Task DeleteTusFileAsync(FileCompleteContext eventContext, ITusFile file)
    {
        if (eventContext.Store is ITusTerminationStore terminationStore)
        {
            await terminationStore.DeleteFileAsync(file.Id, eventContext.CancellationToken);
        }
    }

    private static string? GetMetadataValue(Dictionary<string, Metadata> metadata, string key)
    {
        return metadata.TryGetValue(key, out var value) ? value.GetString(Encoding.UTF8) : null;
    }
}
