using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Platform.Modules.Identity.Domain;
using Platform.Modules.Projects.Domain;
using Platform.Modules.Workflow.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Notifications.Application;

/// <summary>Turns stored ids into text and links when a notification is read or sent, in the reader's language (FR-60, DBA-13).</summary>
public sealed class NotificationRenderer(AppDbContext db)
{
    public sealed record Item(string EventCode, IReadOnlyDictionary<string, string> Params);

    public sealed record Rendered(string Title, string Body, NotificationLinkDto Link);

    public static Dictionary<string, string> ParseParams(string json)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
        foreach (var p in doc.RootElement.EnumerateObject())
        {
            if (p.Value.ValueKind == JsonValueKind.String)
            {
                result[p.Name] = p.Value.GetString()!;
            }
        }

        return result;
    }

    /// <summary>Renders many items with one lookup of the references and names.</summary>
    public async Task<IReadOnlyList<Rendered>> RenderAsync(IReadOnlyList<Item> items, string language, string recipientRole, CancellationToken ct)
    {
        var serviceIds = items.Select(i => Id(i.Params, "serviceId")).Where(x => x is not null).Select(x => x!.Value).Distinct().ToList();
        var projectIds = items.Select(i => Id(i.Params, "projectId")).Where(x => x is not null).Select(x => x!.Value).Distinct().ToList();
        var nameIds = items.Select(i => Id(i.Params, "freelancerId")).Where(x => x is not null).Select(x => x!.Value).Distinct().ToList();
        var serviceRefs = await db.Set<ProjectServiceItem>().AsNoTracking().Where(s => serviceIds.Contains(s.Id)).Select(s => new { s.Id, s.Reference }).ToDictionaryAsync(s => s.Id, s => s.Reference, ct);
        var projectRefs = await db.Set<Project>().AsNoTracking().Where(p => projectIds.Contains(p.Id)).Select(p => new { p.Id, p.Reference }).ToDictionaryAsync(p => p.Id, p => p.Reference, ct);
        var names = await db.Set<AppUser>().AsNoTracking().Where(u => nameIds.Contains(u.Id) && u.AnonymizedAt == null && u.Status != UserStatus.Deleted)
            .Select(u => new { u.Id, u.FullName }).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        var list = new List<Rendered>(items.Count);
        foreach (var item in items)
        {
            var serviceId = Id(item.Params, "serviceId");
            var projectId = Id(item.Params, "projectId");
            var reference = serviceId is { } sid && serviceRefs.TryGetValue(sid, out var sr) ? sr
                : projectId is { } pid && projectRefs.TryGetValue(pid, out var pr) ? pr : string.Empty;
            string? name = Id(item.Params, "freelancerId") is { } fid && names.TryGetValue(fid, out var n) ? n : null;
            item.Params.TryGetValue("variant", out var variant);
            item.Params.TryGetValue("audience", out var audience);
            var text = NotificationTemplates.Find(item.EventCode, variant, audience);
            var (title, body) = NotificationTemplates.Render(text, language, reference, name);
            list.Add(new Rendered(title, body, Link(item.EventCode, projectId, serviceId, recipientRole, variant)));
        }

        return list;
    }

    private static Guid? Id(IReadOnlyDictionary<string, string> p, string key) => p.TryGetValue(key, out var v) && Guid.TryParse(v, out var g) ? g : null;

    /// <summary>The route hint follows the web app's routes: client <c>/projects/..</c>, freelancer <c>/offers/..</c> or <c>/work/..</c>, admin <c>/admin/..</c> (assumed prefix).</summary>
    public static NotificationLinkDto Link(string eventCode, Guid? projectId, Guid? serviceId, string role, string? variant)
    {
        if (serviceId is null)
        {
            var route = role switch
            {
                Roles.Admin => eventCode == "N-01" ? "/admin/queue" : "/admin/queue",
                Roles.Freelancer => projectId is null ? "/work" : $"/projects/{projectId}",
                _ => projectId is null ? "/projects" : $"/projects/{projectId}",
            };
            return new NotificationLinkDto(projectId is null ? "none" : "project", projectId, null, route);
        }

        var offer = eventCode is "N-02" or "N-05" || (eventCode == "N-21" && variant == "OFFER_48H") || (eventCode == "N-18" && role == Roles.Freelancer);
        var path = role switch
        {
            Roles.Admin => $"/admin/services/{serviceId}",
            Roles.Freelancer => offer && eventCode != "N-18" ? $"/offers/{serviceId}" : $"/work/{serviceId}",
            _ => $"/projects/{projectId}/services/{serviceId}",
        };
        return new NotificationLinkDto("service", projectId, serviceId, path);
    }
}
