using MiniRag.Core.Domain.Entities;

namespace MiniRag.Core.Features.Projects.Contracts;

public interface IProjectRepository
{
    Task<Project> CreateProjectAsync(Project project, CancellationToken cancellationToken = default);
    Task<Project?> GetProjectByUuidAsync(Guid projectUuid, CancellationToken cancellationToken = default);
    Task<Project?> GetProjectAsync(int projectId, CancellationToken cancellationToken = default);
    Task<(IReadOnlyList<Project> Projects, int TotalPages)> GetAllProjectsAsync(int page = 1, int pageSize = 10, CancellationToken cancellationToken = default);
    Task<bool> SetProjectPermissionAsync(int projectId, string? permission, CancellationToken cancellationToken = default);
    Task<bool> DeleteProjectAsync(int projectId, CancellationToken cancellationToken = default);
}
