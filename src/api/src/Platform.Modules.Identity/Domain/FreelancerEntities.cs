namespace Platform.Modules.Identity.Domain;

/// <summary>Table <c>freelancer_profiles</c> (one row per freelancer account).</summary>
public sealed class FreelancerProfile
{
    public Guid UserId { get; set; }

    public string? Bio { get; set; }
}

/// <summary>Table <c>freelancer_work_roles</c>: DESIGNER or IMPLEMENTER (BR-03: at least one).</summary>
public sealed class FreelancerWorkRole
{
    public Guid FreelancerId { get; set; }

    public string WorkRole { get; set; } = string.Empty;

    public DateTimeOffset GrantedAt { get; set; }

    public Guid? GrantedBy { get; set; }
}

/// <summary>Table <c>freelancer_services</c>: catalog services the freelancer may do (FR-12).</summary>
public sealed class FreelancerServiceLink
{
    public Guid FreelancerId { get; set; }

    public Guid CatalogServiceId { get; set; }

    public DateTimeOffset EnabledAt { get; set; }

    public Guid? EnabledBy { get; set; }
}

/// <summary>Table <c>freelancer_cities</c>.</summary>
public sealed class FreelancerCityLink
{
    public Guid FreelancerId { get; set; }

    public Guid CityId { get; set; }
}

/// <summary>Table <c>freelancer_rating_summary</c> (admin only): count, sum and average of a freelancer's ratings, kept by a trigger on <c>ratings</c> (P6M2-6). Read only.</summary>
public sealed class FreelancerRatingSummary
{
    public Guid FreelancerId { get; set; }

    public int RatingsCount { get; set; }

    public decimal AvgRating { get; set; }
}

/// <summary>Table <c>freelancer_workload</c> (P7M3-3): open assignments and pending offers per freelancer, kept by a trigger on <c>service_assignments</c>. Read only.</summary>
public sealed class FreelancerWorkload
{
    public Guid FreelancerId { get; set; }

    public int OpenWorkload { get; set; }

    public int PendingOffers { get; set; }
}

/// <summary>View <c>v_freelancer_overview</c> (admin only, OQ-5): workload and rating of a freelancer.</summary>
public sealed class FreelancerOverview
{
    public Guid FreelancerId { get; set; }

    /// <summary>Assignments in AWAITING_CLIENT_APPROVAL or ACTIVE.</summary>
    public int OpenWorkload { get; set; }

    /// <summary>Assignments in OFFERED.</summary>
    public int PendingOffers { get; set; }

    public decimal? AvgRating { get; set; }

    public int RatingsCount { get; set; }
}
