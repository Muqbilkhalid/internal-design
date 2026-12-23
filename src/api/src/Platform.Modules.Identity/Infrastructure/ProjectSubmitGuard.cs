using Microsoft.EntityFrameworkCore;
using Platform.Modules.Identity.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Identity.Infrastructure;

/// <summary>FR-01: an account with an email must have verified it before its first project is submitted.</summary>
public sealed class ProjectSubmitGuard(AppDbContext db) : IProjectSubmitGuard
{
    public async Task<bool> CanSubmitAsync(Guid userId, CancellationToken cancellationToken)
        => await db.Set<AppUser>().AsNoTracking()
            .AnyAsync(u => u.Id == userId && u.Status == UserStatus.Active && (u.Email == null || u.EmailConfirmed), cancellationToken);
}
