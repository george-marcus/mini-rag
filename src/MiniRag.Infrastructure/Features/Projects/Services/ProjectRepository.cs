using Microsoft.EntityFrameworkCore;
using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Features.Projects.Contracts;
using MiniRag.Infrastructure.Persistence;

namespace MiniRag.Infrastructure.Features.Projects.Services;

public sealed class ProjectRepository : IProjectRepository
{
    private readonly IDbContextFactory<MiniRagDbContext> _factory;

    public ProjectRepository(IDbContextFactory<MiniRagDbContext> factory) => _factory = factory;

    public async Task<Project> CreateProjectAsync(Project project, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        db.Projects.Add(project);
        await db.SaveChangesAsync(cancellationToken);
        return project;
    }

    public async Task<Project?> GetProjectByUuidAsync(Guid projectUuid, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.Projects.FirstOrDefaultAsync(p => p.ProjectUuid == projectUuid, cancellationToken);
    }

    public async Task<Project?> GetProjectAsync(int projectId, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.Projects.FirstOrDefaultAsync(p => p.ProjectId == projectId, cancellationToken);
    }

    public async Task<bool> DeleteProjectAsync(int projectId, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var deleted = await db.Projects.Where(p => p.ProjectId == projectId).ExecuteDeleteAsync(cancellationToken);
        return deleted > 0;
    }

    public async Task<(IReadOnlyList<Project> Projects, int TotalPages)> GetAllProjectsAsync(int page = 1,
        int pageSize = 10, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var total = await db.Projects.CountAsync(cancellationToken);
        var totalPages = total / pageSize + (total % pageSize > 0 ? 1 : 0);

        var projects = await db.Projects
            .OrderBy(p => p.ProjectId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (projects, totalPages);
    }

    public async Task<bool> SetProjectPermissionAsync(int projectId, string? permission,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var project = await db.Projects.FirstOrDefaultAsync(p => p.ProjectId == projectId, cancellationToken);
        if (project is null)
            return false;

        project.RequiredPermission = permission;
        project.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
