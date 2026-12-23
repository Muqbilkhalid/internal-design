using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Platform.Modules.Chat.Domain;
using Platform.Modules.Files.Application;
using Platform.Modules.Files.Domain;
using Platform.Modules.Identity.Domain;
using Platform.Modules.Projects.Domain;
using Platform.Modules.Workflow.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Chat.Application;

/// <summary>
/// The project chat (FR-53..55): list (newest first, cursor <c>before</c> = seq), send text and/or attachments, mark read, unread
/// counters and the admin hide. Messages are never edited or deleted. Anyone who is not a participant gets 404.
/// </summary>
public sealed class ChatService(
    AppDbContext db, ChatAccessResolver access, FileService files, IAuditLog audit, IChatEvents events, TimeProvider clock, ILogger<ChatService> logger)
{
    // ---------- list ----------

    public async Task<Result<ChatPageDto>> ListAsync(CurrentUser user, Guid projectId, long? before, int? limit, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var size = limit ?? ChatLimits.DefaultPageSize;
        if (size is < 1 or > ChatLimits.MaxPageSize)
        {
            return Result.Failure<ChatPageDto>(ChatErrors.Invalid("limit", "range_1_100"));
        }

        if (before is < 1)
        {
            return Result.Failure<ChatPageDto>(ChatErrors.Invalid("before", "min_1"));
        }

        var grant = await access.ResolveAsync(user, projectId, ct);
        if (grant is null)
        {
            return Result.Failure<ChatPageDto>(ChatErrors.NotFound);
        }

        var conversation = await FindConversationAsync(projectId, ct);
        if (conversation is null)
        {
            return Result.Success(new ChatPageDto([], null, 0, grant.CanWrite));
        }

        var query = VisibleMessages(conversation.Id, grant);
        if (before is { } cursor)
        {
            query = query.Where(m => m.Seq < cursor);
        }

        var rows = await query.OrderByDescending(m => m.Seq).Take(size + 1).ToListAsync(ct);
        var more = rows.Count > size;
        if (more)
        {
            rows.RemoveAt(rows.Count - 1);
        }

        var items = await ToDtosAsync(user, grant, rows, ct);
        var unread = await UnreadAsync(conversation.Id, user.Id, grant, ct);
        return Result.Success(new ChatPageDto(items, more ? rows[^1].Seq : null, unread, grant.CanWrite));
    }

    // ---------- send ----------

    public async Task<Result<ChatMessageDto>> SendAsync(CurrentUser user, Guid projectId, SendMessageRequest? request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var grant = await access.ResolveAsync(user, projectId, ct);
        if (grant is null)
        {
            return Result.Failure<ChatMessageDto>(ChatErrors.NotFound);
        }

        if (!grant.CanWrite)
        {
            return Result.Failure<ChatMessageDto>(ChatErrors.ReadOnly);
        }

        var body = ChatRules.CleanBody(request?.Body);
        var fileIds = (request?.FileIds ?? []).Distinct().ToList();
        if (ChatRules.ValidateNewMessage(body, fileIds) is { } invalid)
        {
            return Result.Failure<ChatMessageDto>(invalid);
        }

        var now = clock.GetUtcNow();
        var attachments = new List<FileRecord>();
        foreach (var fileId in fileIds)
        {
            // the file must be the sender's own, scanned clean (an infected or not yet scanned file is never attachable), purpose CHAT_ATTACHMENT, not yet used
            var file = await files.FindAttachableAsync(user.Id, fileId, FilePurposes.ChatAttachment, ct);
            if (file is null)
            {
                return Result.Failure<ChatMessageDto>(ChatErrors.Invalid("fileIds", "file_not_available"));
            }

            attachments.Add(file);
        }

        var conversation = await GetOrCreateConversationAsync(projectId, ct);
        var message = new ChatMessage
        {
            Id = Guid.CreateVersion7(),
            ConversationId = conversation.Id,
            SenderUserId = user.Id,
            SenderRole = grant.Role,
            Body = body,
            CreatedAt = now,
        };

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // the row lock taken by this UPDATE serialises the senders of one chat, so seq has no gaps and no duplicates
        var seqs = await db.Database.SqlQuery<long>(
            $"UPDATE app.conversations SET last_message_seq = last_message_seq + 1, last_message_at = {now} WHERE id = {conversation.Id} RETURNING last_message_seq AS \"Value\"")
            .ToListAsync(ct);
        message.Seq = seqs.Single();
        db.Set<ChatMessage>().Add(message);
        short order = 0;
        foreach (var file in attachments)
        {
            file.ProjectId = projectId;
            file.AttachedAt = now;
            db.Set<ChatMessageAttachment>().Add(new ChatMessageAttachment { MessageId = message.Id, FileId = file.Id, SortOrder = order++ });
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await RaiseAsync(() => events.MessageCreatedAsync(
            new ChatMessageCreated(message.Id, conversation.Id, projectId, message.Seq, user.Id, grant.Role, body is not null, attachments.Count, now), ct));
        var dto = (await ToDtosAsync(user, grant, [message], ct)).Single();
        return Result.Success(dto);
    }

    // ---------- read markers and counters ----------

    public async Task<Result<ChatUnreadDto>> MarkReadAsync(CurrentUser user, Guid projectId, MarkReadRequest? request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var grant = await access.ResolveAsync(user, projectId, ct);
        if (grant is null)
        {
            return Result.Failure<ChatUnreadDto>(ChatErrors.NotFound);
        }

        var conversation = await FindConversationAsync(projectId, ct);
        if (conversation is null)
        {
            return Result.Success(new ChatUnreadDto(projectId, 0, 0));
        }

        var visible = VisibleMessages(conversation.Id, grant);
        long target;
        if (request?.MessageId is { } messageId)
        {
            var found = await visible.Where(m => m.Id == messageId).Select(m => (long?)m.Seq).FirstOrDefaultAsync(ct);
            if (found is null)
            {
                return Result.Failure<ChatUnreadDto>(ChatErrors.Invalid("messageId", "not_found"));
            }

            target = found.Value;
        }
        else
        {
            target = await visible.MaxAsync(m => (long?)m.Seq, ct) ?? 0;
        }

        var now = clock.GetUtcNow();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var marker = await db.Set<ChatReadMarker>().FirstOrDefaultAsync(k => k.ConversationId == conversation.Id && k.UserId == user.Id, ct);
            if (marker is null)
            {
                db.Set<ChatReadMarker>().Add(new ChatReadMarker { ConversationId = conversation.Id, UserId = user.Id, LastReadSeq = target, LastReadAt = now });
            }
            else if (target > marker.LastReadSeq)
            {
                marker.LastReadSeq = target;
                marker.LastReadAt = now;
            }

            try
            {
                await db.SaveChangesAsync(ct);
                break;
            }
            catch (DbUpdateException) when (attempt == 0)
            {
                db.ChangeTracker.Clear();   // two requests created the marker at once: read it and update it
            }
        }

        var read = await db.Set<ChatReadMarker>().AsNoTracking()
            .Where(k => k.ConversationId == conversation.Id && k.UserId == user.Id).Select(k => k.LastReadSeq).FirstOrDefaultAsync(ct);
        var unreadNow = await UnreadAsync(conversation.Id, user.Id, grant, ct);
        await RaiseAsync(() => events.MessagesReadAsync(new ChatMessagesRead(projectId, user.Id, read, unreadNow), ct));
        return Result.Success(new ChatUnreadDto(projectId, read, unreadNow));
    }

    /// <summary>The caller's chats with unread messages (not their own, not hidden). Reassigned freelancers get no counters: they have no new messages.</summary>
    public async Task<MyChatsUnreadDto> MyUnreadAsync(CurrentUser user, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var me = user.Id;
        var role = ChatSenderRoles.For(user);
        var projects = db.Set<Project>().AsNoTracking().Where(p => p.Status != ProjectStatuses.Draft);
        if (role == ChatSenderRoles.Client)
        {
            projects = projects.Where(p => p.ClientId == me);
        }
        else if (role == ChatSenderRoles.Freelancer)
        {
            projects = projects.Where(p => db.Set<ProjectServiceItem>().Any(
                s => s.ProjectId == p.Id && s.CurrentFreelancerId == me && s.Status != ServiceStatuses.Draft && s.Status != ServiceStatuses.Cancelled));
        }

        var items = await (from c in db.Set<Conversation>().AsNoTracking()
                           join p in projects on c.ProjectId equals p.Id
                           let read = db.Set<ChatReadMarker>().Where(k => k.ConversationId == c.Id && k.UserId == me).Select(k => k.LastReadSeq).FirstOrDefault()
                           let unread = db.Set<ChatMessage>().Count(m => m.ConversationId == c.Id && m.Seq > read && m.SenderUserId != me && !m.IsHidden)
                           where unread > 0
                           orderby c.LastMessageAt descending
                           select new ChatUnreadItemDto(p.Id, p.Reference, p.Title, unread, c.LastMessageAt)).Take(200).ToListAsync(ct);
        return new MyChatsUnreadDto(items.Sum(i => i.Unread), items);
    }

    // ---------- hide (admin) ----------

    public async Task<Result<ChatMessageDto>> HideAsync(CurrentUser admin, Guid messageId, HideMessageRequest? request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(admin);
        var reason = ChatRules.CleanHideReason(request?.Reason);
        if (reason is null)
        {
            return Result.Failure<ChatMessageDto>(ChatErrors.Invalid("reason", "length_5_500"));
        }

        var message = await db.Set<ChatMessage>().FirstOrDefaultAsync(m => m.Id == messageId, ct);
        var conversation = message is null ? null : await db.Set<Conversation>().AsNoTracking().FirstAsync(c => c.Id == message.ConversationId, ct);
        var grant = conversation is null ? null : await access.ResolveAsync(admin, conversation.ProjectId, ct);
        if (message is null || conversation is null || grant is null)
        {
            return Result.Failure<ChatMessageDto>(ChatErrors.MessageNotFound);
        }

        if (message.IsHidden)
        {
            return Result.Failure<ChatMessageDto>(ChatErrors.AlreadyHidden);
        }

        var now = clock.GetUtcNow();
        message.IsHidden = true;
        message.HiddenAt = now;
        message.HiddenBy = admin.Id;
        message.HiddenReason = reason;
        // the audit row stores no message text: who hid which message, why, in which project
        audit.Record(admin, new AuditEntry("CHAT_MESSAGE_HIDDEN", "CHAT_MESSAGE", message.Id,
            new { isHidden = false }, new { isHidden = true, seq = message.Seq, senderRole = message.SenderRole }, reason, conversation.ProjectId));
        await db.SaveChangesAsync(ct);

        await RaiseAsync(() => events.MessageHiddenAsync(new ChatMessageHidden(message.Id, conversation.Id, conversation.ProjectId, admin.Id, now), ct));
        return Result.Success((await ToDtosAsync(admin, grant, [message], ct)).Single());
    }

    /// <summary>
    /// For the real-time push: everybody who may read the message right now (the client, the freelancers currently offered or assigned,
    /// the active admins; access is checked with the same rule as REST), each with their own shaped copy and unread counter.
    /// A freelancer whose assignment ended is not in the list, so a live connection stops receiving at once.
    /// </summary>
    public async Task<IReadOnlyList<ChatRecipientView>> RecipientsAsync(Guid messageId, CancellationToken ct)
    {
        var message = await db.Set<ChatMessage>().AsNoTracking().FirstOrDefaultAsync(m => m.Id == messageId, ct);
        if (message is null)
        {
            return [];
        }

        var projectId = await db.Set<Conversation>().AsNoTracking().Where(c => c.Id == message.ConversationId).Select(c => c.ProjectId).FirstAsync(ct);
        var clientId = await db.Set<Project>().AsNoTracking().Where(p => p.Id == projectId).Select(p => p.ClientId).FirstAsync(ct);
        var freelancers = await db.Set<ProjectServiceItem>().AsNoTracking()
            .Where(s => s.ProjectId == projectId && s.CurrentFreelancerId != null && s.Status != ServiceStatuses.Draft && s.Status != ServiceStatuses.Cancelled)
            .Select(s => s.CurrentFreelancerId!.Value).Distinct().ToListAsync(ct);
        var admins = await (from g in db.Set<RoleGrant>().AsNoTracking()
                            join u in db.Set<AppUser>() on g.UserId equals u.Id
                            where g.Role == "ADMIN" && g.RevokedAt == null && u.Status == UserStatus.Active
                            select g.UserId).Distinct().ToListAsync(ct);

        var candidates = new List<CurrentUser> { new(clientId, [Roles.Client]) };
        candidates.AddRange(freelancers.Where(f => f != clientId).Select(f => new CurrentUser(f, [Roles.Freelancer])));
        candidates.AddRange(admins.Select(a => new CurrentUser(a, [Roles.Admin])));

        var views = new List<ChatRecipientView>();
        foreach (var user in candidates)
        {
            var grant = await access.ResolveAsync(user, projectId, ct);
            if (grant is null)
            {
                continue;
            }

            var dto = (await ToDtosAsync(user, grant, [message], ct)).Single();
            views.Add(new ChatRecipientView(user.Id, dto, await UnreadAsync(message.ConversationId, user.Id, grant, ct)));
        }

        return views;
    }

    // ---------- helpers ----------

    private IQueryable<ChatMessage> VisibleMessages(Guid conversationId, ChatAccess grant)
    {
        var query = db.Set<ChatMessage>().AsNoTracking().Where(m => m.ConversationId == conversationId);
        return grant.ReadCutoff is { } cutoff ? query.Where(m => m.CreatedAt <= cutoff) : query;
    }

    private Task<Conversation?> FindConversationAsync(Guid projectId, CancellationToken ct)
        => db.Set<Conversation>().AsNoTracking().FirstOrDefaultAsync(c => c.ProjectId == projectId, ct);

    /// <summary>The chat is created with its first use after the project was submitted (one row per project, unique index).</summary>
    private async Task<Conversation> GetOrCreateConversationAsync(Guid projectId, CancellationToken ct)
    {
        if (await FindConversationAsync(projectId, ct) is { } existing)
        {
            return existing;
        }

        try
        {
            var created = new Conversation { Id = Guid.CreateVersion7(), ProjectId = projectId };
            db.Set<Conversation>().Add(created);
            await db.SaveChangesAsync(ct);
            db.Entry(created).State = EntityState.Detached;
            return created;
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();   // another request created it first
            return await FindConversationAsync(projectId, ct) ?? throw new InvalidOperationException("The conversation could not be created.");
        }
    }

    private async Task<int> UnreadAsync(Guid conversationId, Guid userId, ChatAccess grant, CancellationToken ct)
    {
        var read = await db.Set<ChatReadMarker>().AsNoTracking()
            .Where(k => k.ConversationId == conversationId && k.UserId == userId).Select(k => k.LastReadSeq).FirstOrDefaultAsync(ct);
        return await VisibleMessages(conversationId, grant).CountAsync(m => m.Seq > read && m.SenderUserId != userId && !m.IsHidden, ct);
    }

    private async Task<IReadOnlyList<ChatMessageDto>> ToDtosAsync(CurrentUser viewer, ChatAccess grant, IReadOnlyList<ChatMessage> messages, CancellationToken ct)
    {
        if (messages.Count == 0)
        {
            return [];
        }

        var isAdmin = grant.Role == ChatSenderRoles.Admin;
        var ids = messages.Select(m => m.Id).ToList();
        var senderIds = messages.Select(m => m.SenderUserId).Distinct().ToList();
        var names = await db.Set<AppUser>().AsNoTracking().Where(u => senderIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        // BR-27 and the offer rule: a freelancer never sees another freelancer's name; a client does not see the name of a freelancer
        // who has only a pending offer (the name is revealed when they accept).
        var offeredOnly = new HashSet<Guid>();
        if (grant.Role == ChatSenderRoles.Client)
        {
            var freelancerSenders = messages.Where(m => m.SenderRole == ChatSenderRoles.Freelancer).Select(m => m.SenderUserId).Distinct().ToList();
            if (freelancerSenders.Count > 0)
            {
                var rows = await db.Set<ProjectServiceItem>().AsNoTracking()
                    .Where(s => s.ProjectId == grant.ProjectId && s.CurrentFreelancerId != null && freelancerSenders.Contains(s.CurrentFreelancerId.Value))
                    .Select(s => new { Id = s.CurrentFreelancerId!.Value, s.Status }).ToListAsync(ct);
                foreach (var group in rows.GroupBy(r => r.Id).Where(g => g.All(r => r.Status == ServiceStatuses.PendingAcceptance)))
                {
                    offeredOnly.Add(group.Key);
                }
            }
        }

        var files = await (from a in db.Set<ChatMessageAttachment>().AsNoTracking()
                           join f in db.Set<FileRecord>() on a.FileId equals f.Id
                           where ids.Contains(a.MessageId)
                           orderby a.SortOrder
                           select new { a.MessageId, Dto = new ChatAttachmentDto(f.Id, f.OriginalName, f.ContentType, f.SizeBytes) }).ToListAsync(ct);
        var byMessage = files.GroupBy(x => x.MessageId).ToDictionary(g => g.Key, g => (IReadOnlyList<ChatAttachmentDto>)g.Select(x => x.Dto).ToList());

        return messages.Select(m =>
        {
            var hideContent = m.IsHidden && !isAdmin;
            string? name = names.GetValueOrDefault(m.SenderUserId);
            if (!isAdmin && m.SenderRole == ChatSenderRoles.Freelancer && m.SenderUserId != viewer.Id
                && (grant.Role == ChatSenderRoles.Freelancer || offeredOnly.Contains(m.SenderUserId)))
            {
                name = null;
            }

            return new ChatMessageDto(
                m.Id, m.Seq, m.SenderUserId, name, m.SenderRole,
                hideContent ? null : m.Body,
                hideContent ? [] : byMessage.GetValueOrDefault(m.Id) ?? [],
                m.CreatedAt, m.IsHidden,
                isAdmin ? m.HiddenReason : null,
                isAdmin ? m.HiddenAt : null,
                grant.ProjectId);
        }).ToList();
    }

    private async Task RaiseAsync(Func<Task> hook)
    {
        try
        {
            await hook();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "A chat event handler failed; the message itself was saved");
        }
    }
}
