namespace Platform.Modules.Assignments.Domain;

/// <summary>Table <c>service_status_counts</c> (P7M3-1): number of services per status, kept by a trigger on <c>project_services</c>. Read only.</summary>
public sealed class ServiceStatusCount
{
    public string Status { get; set; } = string.Empty;

    public int ServicesCount { get; set; }
}

/// <summary>Table <c>client_wait_services</c> (P7M3-2): one row per service waiting for its client, kept by triggers on <c>project_services</c>. Read only.</summary>
public sealed class ClientWaitService
{
    public Guid ProjectServiceId { get; set; }

    public Guid ClientId { get; set; }

    public DateTimeOffset WaitingSince { get; set; }
}
