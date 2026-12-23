using Microsoft.EntityFrameworkCore;
using Platform.Modules.Assignments.Domain;
using Platform.Modules.Chat.Domain;
using Platform.Modules.Projects.Domain;
using Platform.Modules.Workflow.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Chat.Application;

/// <summary>What a caller may do in a project's chat. <see cref="ReadCutoff"/> is set for a reassigned freelancer (DA-02).</summary>
public sealed record ChatAccess(Guid ProjectId, string Role, bool CanWrite, DateTimeOffset? ReadCutoff);

/// <summary>
/// DA-02 for the chat. Client: own submitted project. Admin: every submitted project. Freelancer: a project where a service is
/// offered or assigned to them, and read-only (up to the moment the assignment ended) after a reassignment. A DRAFT project has
/// no chat. Everyone else gets "not found" (404), like the projects.
/// </summary>
public sealed class ChatAccessResolver(AppDbContext db)
{
    public async Task<ChatAccess?> ResolveAsync(CurrentUser user, Guid projectId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var clientId = await db.Set<Project>().AsNoTracking()
            .Where(p => p.Id == projectId && p.Status != ProjectStatuses.Draft)
            .Select(p => (Guid?)p.ClientId).FirstOrDefaultAsync(ct);
        if (clientId is null)
        {
            return null;
        }

        var role = ChatSenderRoles.For(user);
        if (role == ChatSenderRoles.Admin)
        {
            return new ChatAccess(projectId, role, true, null);
        }

        if (role == ChatSenderRoles.Client)
        {
            return clientId == user.Id ? new ChatAccess(projectId, role, true, null) : null;
        }

        var me = user.Id;
        var current = await db.Set<ProjectServiceItem>().AsNoTracking().AnyAsync(
            s => s.ProjectId == projectId && s.CurrentFreelancerId == me && s.Status != ServiceStatuses.Draft && s.Status != ServiceStatuses.Cancelled, ct);
        if (current)
        {
            return new ChatAccess(projectId, role, true, null);
        }

        var endedAt = await db.Set<ServiceAssignment>().AsNoTracking()
            .Where(a => a.ProjectId == projectId && a.FreelancerId == me && a.EndReason == "REASSIGNED" && a.EndedAt != null)
            .MaxAsync(a => a.EndedAt, ct);
        return endedAt is null ? null : new ChatAccess(projectId, role, false, endedAt);
    }

    /// <summary>For the file rule: may the caller read a file attached to a chat message (not a hidden one, not one after their access ended)?</summary>
    public async Task<bool> CanReadAttachmentAsync(CurrentUser user, Guid fileId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var row = await (from a in db.Set<ChatMessageAttachment>().AsNoTracking()
                         join m in db.Set<ChatMessage>() on a.MessageId equals m.Id
                         join c in db.Set<Conversation>() on m.ConversationId equals c.Id
                         where a.FileId == fileId
                         select new { c.ProjectId, m.IsHidden, m.CreatedAt }).FirstOrDefaultAsync(ct);
        if (row is null)
        {
            return false;
        }

        var grant = await ResolveAsync(user, row.ProjectId, ct);
        if (grant is null || (row.IsHidden && grant.Role != ChatSenderRoles.Admin))
        {
            return false;
        }

        return grant.ReadCutoff is not { } cutoff || row.CreatedAt <= cutoff;
    }
}
