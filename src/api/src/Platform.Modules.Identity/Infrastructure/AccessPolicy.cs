using Microsoft.EntityFrameworkCore;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Identity.Infrastructure;

/// <summary>
/// First implementation of <see cref="IAccessPolicy"/>: the DA-01/DA-02 rules written as SQL against the project tables
/// (the entities of those tables belong to later modules, so this reads them with parameterized SQL).
/// </summary>
public sealed class AccessPolicy(AppDbContext db) : IAccessPolicy
{
    public async Task<bool> CanViewProjectAsync(CurrentUser user, Guid projectId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var id = user.Id;
        if (user.IsInRole(Roles.Admin))
        {
            return await ExistsAsync(db.Database.SqlQuery<int>($"select 1 as \"Value\" from app.projects where id = {projectId}"), cancellationToken);
        }

        if (user.IsInRole(Roles.Client))
        {
            return await ExistsAsync(db.Database.SqlQuery<int>($"select 1 as \"Value\" from app.projects where id = {projectId} and client_id = {id}"), cancellationToken);
        }

        if (user.IsInRole(Roles.Freelancer))
        {
            return await ExistsAsync(db.Database.SqlQuery<int>(
                $"select 1 as \"Value\" from app.service_assignments where project_id = {projectId} and freelancer_id = {id} and state in ('OFFERED','AWAITING_CLIENT_APPROVAL','ACTIVE')"), cancellationToken);
        }

        return false;
    }

    public async Task<bool> CanActOnServiceAsync(CurrentUser user, Guid serviceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var id = user.Id;
        if (user.IsInRole(Roles.Admin))
        {
            return await ExistsAsync(db.Database.SqlQuery<int>($"select 1 as \"Value\" from app.project_services where id = {serviceId}"), cancellationToken);
        }

        if (user.IsInRole(Roles.Client))
        {
            return await ExistsAsync(db.Database.SqlQuery<int>(
                $"select 1 as \"Value\" from app.project_services s join app.projects p on p.id = s.project_id where s.id = {serviceId} and p.client_id = {id}"), cancellationToken);
        }

        if (user.IsInRole(Roles.Freelancer))
        {
            return await ExistsAsync(db.Database.SqlQuery<int>(
                $"select 1 as \"Value\" from app.project_services where id = {serviceId} and current_freelancer_id = {id}"), cancellationToken);
        }

        return false;
    }

    private static Task<bool> ExistsAsync(IQueryable<int> query, CancellationToken cancellationToken) => query.AnyAsync(cancellationToken);
}
