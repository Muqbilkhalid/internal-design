using Microsoft.EntityFrameworkCore;
using Platform.Modules.Chat.Domain;
using Platform.Modules.Projects.Application;
using Platform.Modules.Projects.Domain;
using Platform.Modules.Workflow.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Chat.Application;

/// <summary>
/// The chat fields of the project list (contract G2) and the unread filter / total of the dashboards, in batch queries (no query per project).
/// Same access rules as <c>GET /chats/unread</c>: a client sees their own projects, an admin every submitted one, a freelancer the projects where
/// a service is currently offered or assigned to them; a reassigned freelancer gets no chat fields (they have no new messages).
/// </summary>
public sealed class ProjectChatInfoProvider(AppDbContext db) : IProjectChatInfoProvider
{
    public async Task<IReadOnlyDictionary<Guid, ProjectChatInfo>> GetAsync(CurrentUser user, IReadOnlyCollection<Guid> projectIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(projectIds);
        if (projectIds.Count == 0)
        {
            return new Dictionary<Guid, ProjectChatInfo>();
        }

        var me = user.Id;
        var ids = projectIds.ToList();
        var accessible = Accessible(user).Where(p => ids.Contains(p.Id));
        var conversations = await (from c in db.Set<Conversation>().AsNoTracking()
                                   join p in accessible on c.ProjectId equals p.Id
                                   let read = db.Set<ChatReadMarker>().Where(k => k.ConversationId == c.Id && k.UserId == me).Select(k => k.LastReadSeq).FirstOrDefault()
                                   select new
                                   {
                                       c.Id,
                                       c.ProjectId,
                                       c.LastMessageSeq,
                                       c.LastMessageAt,
                                       Unread = db.Set<ChatMessage>().Count(m => m.ConversationId == c.Id && m.Seq > read && m.SenderUserId != me && !m.IsHidden),
                                   }).ToListAsync(ct);
        var withMessages = conversations.Where(c => c.LastMessageSeq > 0).ToList();
        var conversationIds = withMessages.Select(c => c.Id).ToList();
        var lastMessages = conversationIds.Count == 0
            ? []
            : await (from m in db.Set<ChatMessage>().AsNoTracking()
                     join c in db.Set<Conversation>() on new { ConversationId = m.ConversationId, m.Seq } equals new { ConversationId = c.Id, Seq = c.LastMessageSeq }
                     where conversationIds.Contains(c.Id)
                     select new
                     {
                         m.ConversationId,
                         m.Body,
                         m.IsHidden,
                         HasAttachments = db.Set<ChatMessageAttachment>().Any(a => a.MessageId == m.Id),
                     }).ToDictionaryAsync(x => x.ConversationId, ct);

        var result = new Dictionary<Guid, ProjectChatInfo>();
        foreach (var c in conversations)
        {
            var preview = string.Empty;
            if (lastMessages.TryGetValue(c.Id, out var last))
            {
                preview = ChatRules.Preview(last.Body, last.HasAttachments, last.IsHidden);
            }

            result[c.ProjectId] = new ProjectChatInfo(c.Unread, c.LastMessageAt, preview);
        }

        return result;
    }

    public async Task<IReadOnlyCollection<Guid>> UnreadProjectIdsAsync(CurrentUser user, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var me = user.Id;
        return await (from c in db.Set<Conversation>().AsNoTracking()
                      join p in Accessible(user) on c.ProjectId equals p.Id
                      let read = db.Set<ChatReadMarker>().Where(k => k.ConversationId == c.Id && k.UserId == me).Select(k => k.LastReadSeq).FirstOrDefault()
                      where db.Set<ChatMessage>().Any(m => m.ConversationId == c.Id && m.Seq > read && m.SenderUserId != me && !m.IsHidden)
                      select p.Id).ToListAsync(ct);
    }

    public async Task<int> UnreadTotalAsync(CurrentUser user, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var me = user.Id;
        return await (from c in db.Set<Conversation>().AsNoTracking()
                      join p in Accessible(user) on c.ProjectId equals p.Id
                      let read = db.Set<ChatReadMarker>().Where(k => k.ConversationId == c.Id && k.UserId == me).Select(k => k.LastReadSeq).FirstOrDefault()
                      select db.Set<ChatMessage>().Count(m => m.ConversationId == c.Id && m.Seq > read && m.SenderUserId != me && !m.IsHidden)).SumAsync(ct);
    }

    private IQueryable<Project> Accessible(CurrentUser user)
    {
        var me = user.Id;
        var projects = db.Set<Project>().AsNoTracking().Where(p => p.Status != ProjectStatuses.Draft);
        var role = ChatSenderRoles.For(user);
        if (role == ChatSenderRoles.Client)
        {
            return projects.Where(p => p.ClientId == me);
        }

        return role == ChatSenderRoles.Freelancer
            ? projects.Where(p => db.Set<ProjectServiceItem>().Any(
                s => s.ProjectId == p.Id && s.CurrentFreelancerId == me && s.Status != ServiceStatuses.Draft && s.Status != ServiceStatuses.Cancelled))
            : projects;
    }
}
