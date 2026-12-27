namespace Platform.Modules.Workflow.Domain;

/// <summary>
/// Who sees which history row (SRS AUD-05, BR-28). Admins see everything. A freelancer sees their own assignment events and the
/// status changes made while they were assigned. A client sees status changes and the freelancer only once they accepted; offers,
/// declines and decline reasons of other freelancers are never shown.
/// </summary>
public static class TimelineRules
{
    /// <summary>A status-history row is visible to the client unless it records a decline of an offer (T-05).</summary>
    public static bool ClientSeesStatusRow(string transitionCode) => transitionCode != ServiceTransitions.T05;

    /// <summary>The freelancer on a row is shown to the client only when they had accepted the service (never for offers, declines or cancelled offers).</summary>
    public static bool ClientSeesRowFreelancer(string transitionCode, string? fromStatus, Guid? freelancerId)
    {
        if (freelancerId is null)
        {
            return false;
        }

        if (transitionCode is ServiceTransitions.T03 or ServiceTransitions.T05 or ServiceTransitions.T06 or ServiceTransitions.T21)
        {
            return false;
        }

        return !(transitionCode is ServiceTransitions.T19 or ServiceTransitions.T20
                 && fromStatus is ServiceStatuses.PendingAcceptance or ServiceStatuses.PendingClientApproval);
    }

    /// <summary>Reasons of offers and admin re-routing stay internal: the client sees reasons only of their own cancel and of holds.</summary>
    public static bool ClientSeesReason(string transitionCode)
        => transitionCode is ServiceTransitions.T10 or ServiceTransitions.T11 or ServiceTransitions.T14 or ServiceTransitions.T17 or ServiceTransitions.T19 or ServiceTransitions.T20;

    /// <summary>
    /// BR-27: the freelancer currently assigned to a service sees its full status history. Another freelancer's name is hidden,
    /// and so are the reasons of offers, declines and re-routing (T-03, T-05, T-21) on rows that are not theirs.
    /// </summary>
    public static bool FreelancerSeesRowFreelancer(Guid? rowFreelancerId, Guid freelancerId) => rowFreelancerId == freelancerId;

    /// <summary>See <see cref="FreelancerSeesRowFreelancer"/>.</summary>
    public static bool FreelancerSeesReason(string transitionCode, Guid? rowFreelancerId, Guid freelancerId)
        => rowFreelancerId == freelancerId || transitionCode is not (ServiceTransitions.T03 or ServiceTransitions.T05 or ServiceTransitions.T10 or ServiceTransitions.T21);

    /// <summary>UAT-10: the admin's reason on an assignment event (reassign) is for the freelancer it sent the service to, never for the one it replaced.</summary>
    public static bool FreelancerSeesAssignmentReason(Guid toFreelancerId, Guid freelancerId) => toFreelancerId == freelancerId;

    /// <summary>A freelancer sees an assignment event when they are the one it is about (offered, withdrawn from).</summary>
    public static bool FreelancerSeesAssignmentEvent(Guid? fromFreelancerId, Guid toFreelancerId, Guid freelancerId)
        => toFreelancerId == freelancerId || fromFreelancerId == freelancerId;
}
