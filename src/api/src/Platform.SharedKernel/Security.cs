namespace Platform.SharedKernel;

/// <summary>Platform roles as they appear in tokens and authorization policies (database values are upper case).</summary>
public static class Roles
{
    public const string Client = "Client";
    public const string Freelancer = "Freelancer";
    public const string Admin = "Admin";

    /// <summary>Maps a <c>role_grants.role</c> value (CLIENT, FREELANCER, ADMIN) to the token / policy name.</summary>
    public static string FromGrant(string grantRole) => grantRole switch
    {
        "CLIENT" => Client,
        "FREELANCER" => Freelancer,
        "ADMIN" => Admin,
        _ => throw new ArgumentOutOfRangeException(nameof(grantRole), grantRole, "Unknown role grant"),
    };
}

/// <summary>Names of the authorization policies (architecture section 3).</summary>
public static class Policies
{
    public const string Client = "Client";
    public const string Freelancer = "Freelancer";
    public const string Admin = "Admin";

    /// <summary>Client, or an admin with the second factor.</summary>
    public const string ClientOrAdmin = "ClientOrAdmin";

    /// <summary>Any signed-in role (an admin needs the second factor).</summary>
    public const string AnyRole = "AnyRole";
}

/// <summary>The authenticated caller as seen by business code.</summary>
public sealed record CurrentUser(Guid Id, IReadOnlyCollection<string> Roles)
{
    public bool IsInRole(string role) => Roles.Contains(role, StringComparer.Ordinal);
}

/// <summary>
/// Record-level authorization (architecture section 3, layer 2). Role policies say what kind of caller may use an
/// endpoint; this says whether the caller may see or act on one particular record. A denied check on a record the
/// caller may not know about is reported as 404 by the caller of this interface.
/// </summary>
public interface IAccessPolicy
{
    /// <summary>Owner client, a freelancer with an open offer or assignment on a service of the project, or an admin (DA-02).</summary>
    Task<bool> CanViewProjectAsync(CurrentUser user, Guid projectId, CancellationToken cancellationToken);

    /// <summary>Owner client, the current offered or assigned freelancer, or an admin.</summary>
    Task<bool> CanActOnServiceAsync(CurrentUser user, Guid serviceId, CancellationToken cancellationToken);
}
