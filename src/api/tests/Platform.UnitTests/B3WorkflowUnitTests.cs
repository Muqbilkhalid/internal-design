using Platform.Modules.Workflow.Domain;

namespace Platform.UnitTests;

/// <summary>p6 M1: transitions T-06..T-16 on the pure state machine, with their 409 (wrong status), 403 (wrong role) and 400 (reason) cases.</summary>
public class B3WorkflowUnitTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid Fl = Guid.NewGuid();
    private const string Reason = "A valid reason text";

    private static StatusActor Admin => StatusActor.Admin(Guid.NewGuid());
    private static StatusActor Client => StatusActor.Client(Guid.NewGuid());
    private static StatusActor Freelancer => StatusActor.Freelancer(Fl);
    private static StatusActor System => StatusActor.System("DESIGN_COMPLETED");

    private static ProjectServiceItem Svc(string status, bool handover = false)
        => new()
        {
            Id = Guid.NewGuid(), ProjectId = Guid.NewGuid(), Status = status, CurrentFreelancerId = Fl, CurrentAssignmentId = Guid.NewGuid(), IsHandoverOffer = handover,
            AwaitingReturnStatus = status == ServiceStatuses.AwaitingClient ? ServiceStatuses.InProgress : null,
        };

    [Fact]
    public void T06_system_offers_the_handover_to_the_designer_and_flags_it()
    {
        var s = Svc(ServiceStatuses.WaitingForDesign);
        s.CurrentFreelancerId = null;
        s.CurrentAssignmentId = null;
        var a = Guid.NewGuid();
        var r = ServiceStateMachine.Apply(s, ServiceTransitions.T06, System, Now, null, null, Guid.NewGuid(), Fl, a);
        Assert.True(r.IsSuccess);
        Assert.Equal((ServiceStatuses.PendingAcceptance, true, Fl, a), (s.Status, s.IsHandoverOffer, s.CurrentFreelancerId, s.CurrentAssignmentId));
        Assert.Equal(("SYSTEM", "DESIGN_COMPLETED"), (r.Value.ActorType, r.Value.TriggerEvent));
    }

    [Fact]
    public void T06_T07_are_system_only_and_need_waiting_for_design()
    {
        Assert.Equal("forbidden", ServiceStateMachine.Check(Svc(ServiceStatuses.WaitingForDesign), ServiceTransitions.T06, Admin, null).Error.Code);
        Assert.Equal("forbidden", ServiceStateMachine.Check(Svc(ServiceStatuses.WaitingForDesign), ServiceTransitions.T07, Client, null).Error.Code);
        Assert.Equal("service_not_waiting_for_design", ServiceStateMachine.Check(Svc(ServiceStatuses.Submitted), ServiceTransitions.T07, System, null).Error.Code);
        Assert.Equal(ServiceStatuses.Submitted, Apply(ServiceStatuses.WaitingForDesign, ServiceTransitions.T07, System).Status);
    }

    [Fact]
    public void T08_freelancer_accepts_handover_then_T09_client_approves_and_work_starts()
    {
        var s = Svc(ServiceStatuses.PendingAcceptance, true);
        Assert.True(ServiceStateMachine.Apply(s, ServiceTransitions.T08, Freelancer, Now).IsSuccess);
        Assert.Equal(ServiceStatuses.PendingClientApproval, s.Status);
        Assert.True(ServiceStateMachine.Apply(s, ServiceTransitions.T09, Client, Now).IsSuccess);
        Assert.Equal((ServiceStatuses.InProgress, false, Now), (s.Status, s.IsHandoverOffer, s.StartedAt));
    }

    [Fact]
    public void T08_T09_wrong_role_is_403_and_wrong_status_is_409()
    {
        Assert.Equal("forbidden", ServiceStateMachine.Check(Svc(ServiceStatuses.PendingAcceptance, true), ServiceTransitions.T08, Client, null).Error.Code);
        Assert.Equal("offer_not_pending", ServiceStateMachine.Check(Svc(ServiceStatuses.InProgress), ServiceTransitions.T08, Freelancer, null).Error.Code);
        Assert.Equal("forbidden", ServiceStateMachine.Check(Svc(ServiceStatuses.PendingClientApproval), ServiceTransitions.T09, Admin, null).Error.Code);
        Assert.Equal("forbidden", ServiceStateMachine.Check(Svc(ServiceStatuses.PendingClientApproval), ServiceTransitions.T09, Freelancer, null).Error.Code);
        Assert.Equal("approval_not_pending", ServiceStateMachine.Check(Svc(ServiceStatuses.PendingAcceptance), ServiceTransitions.T09, Client, null).Error.Code);
    }

    [Fact]
    public void T10_client_declines_with_a_reason_and_the_service_returns_to_the_queue()
    {
        var s = Svc(ServiceStatuses.PendingClientApproval, true);
        Assert.Equal("validation_failed", ServiceStateMachine.Check(s, ServiceTransitions.T10, Client, null).Error.Code);
        Assert.Equal("validation_failed", ServiceStateMachine.Check(s, ServiceTransitions.T10, Client, "short").Error.Code);
        Assert.Equal("forbidden", ServiceStateMachine.Check(s, ServiceTransitions.T10, Admin, Reason).Error.Code);
        var r = ServiceStateMachine.Apply(s, ServiceTransitions.T10, Client, Now, Reason);
        Assert.True(r.IsSuccess);
        Assert.Equal((ServiceStatuses.Submitted, null, false, Fl), (s.Status, s.CurrentFreelancerId, s.IsHandoverOffer, r.Value.FreelancerId));
        Assert.Equal("approval_not_pending", ServiceStateMachine.Check(Svc(ServiceStatuses.InProgress), ServiceTransitions.T10, Client, Reason).Error.Code);
    }

    [Theory]
    [InlineData(ServiceStatuses.InProgress)]
    [InlineData(ServiceStatuses.Revision)]
    public void T11_T12_ask_remembers_where_it_came_from_and_the_reply_returns_there(string from)
    {
        var s = Svc(from);
        Assert.Equal("validation_failed", ServiceStateMachine.Check(s, ServiceTransitions.T11, Freelancer, null).Error.Code);
        Assert.Equal("forbidden", ServiceStateMachine.Check(s, ServiceTransitions.T11, Client, Reason).Error.Code);
        Assert.True(ServiceStateMachine.Apply(s, ServiceTransitions.T11, Freelancer, Now, Reason).IsSuccess);
        Assert.Equal((ServiceStatuses.AwaitingClient, from), (s.Status, s.AwaitingReturnStatus));
        Assert.Equal("forbidden", ServiceStateMachine.Check(s, ServiceTransitions.T12, Freelancer, null).Error.Code);
        Assert.Equal("forbidden", ServiceStateMachine.Check(s, ServiceTransitions.T12, Admin, null).Error.Code);
        Assert.True(ServiceStateMachine.Apply(s, ServiceTransitions.T12, Client, Now).IsSuccess);
        Assert.Equal((from, null), (s.Status, s.AwaitingReturnStatus));
    }

    [Fact]
    public void T11_T12_wrong_status_is_409()
    {
        Assert.Equal("service_not_askable", ServiceStateMachine.Check(Svc(ServiceStatuses.Delivered), ServiceTransitions.T11, Freelancer, Reason).Error.Code);
        Assert.Equal("service_not_awaiting_client", ServiceStateMachine.Check(Svc(ServiceStatuses.InProgress), ServiceTransitions.T12, Client, null).Error.Code);
    }

    [Fact]
    public void T13_T15_deliver_and_redeliver_by_the_freelancer_only()
    {
        Assert.Equal(ServiceStatuses.Delivered, Apply(ServiceStatuses.InProgress, ServiceTransitions.T13, Freelancer).Status);
        Assert.Equal(ServiceStatuses.Delivered, Apply(ServiceStatuses.Revision, ServiceTransitions.T15, Freelancer).Status);
        Assert.Equal("forbidden", ServiceStateMachine.Check(Svc(ServiceStatuses.InProgress), ServiceTransitions.T13, Client, null).Error.Code);
        Assert.Equal("forbidden", ServiceStateMachine.Check(Svc(ServiceStatuses.Revision), ServiceTransitions.T15, Admin, null).Error.Code);
        Assert.Equal("service_not_in_progress", ServiceStateMachine.Check(Svc(ServiceStatuses.Revision), ServiceTransitions.T13, Freelancer, null).Error.Code);
        Assert.Equal("service_not_in_revision", ServiceStateMachine.Check(Svc(ServiceStatuses.InProgress), ServiceTransitions.T15, Freelancer, null).Error.Code);
    }

    [Fact]
    public void T14_revision_counts_a_round_needs_a_reason_and_stops_at_the_limit()
    {
        var s = Svc(ServiceStatuses.Delivered);
        Assert.Equal("validation_failed", ServiceStateMachine.Check(s, ServiceTransitions.T14, Client, null).Error.Code);
        Assert.Equal("forbidden", ServiceStateMachine.Check(s, ServiceTransitions.T14, Freelancer, Reason).Error.Code);
        for (var i = 1; i <= 3; i++)
        {
            s.Status = ServiceStatuses.Delivered;
            var r = ServiceStateMachine.Apply(s, ServiceTransitions.T14, Client, Now, Reason);
            Assert.True(r.IsSuccess);
            Assert.Equal((ServiceStatuses.Revision, i, (short)i), (s.Status, (int)s.RevisionsUsed, r.Value.RevisionsUsed));
        }

        s.Status = ServiceStatuses.Delivered;
        Assert.Equal("revision_limit_reached", ServiceStateMachine.Check(s, ServiceTransitions.T14, Client, Reason).Error.Code);
        s.RevisionsAllowed = 4;   // an admin granted one more round
        Assert.True(ServiceStateMachine.Check(s, ServiceTransitions.T14, Client, Reason).IsSuccess);
        Assert.Equal("service_not_delivered", ServiceStateMachine.Check(Svc(ServiceStatuses.InProgress), ServiceTransitions.T14, Client, Reason).Error.Code);
    }

    [Fact]
    public void T16_only_the_client_accepts_and_the_service_completes()
    {
        var s = Svc(ServiceStatuses.Delivered);
        Assert.Equal("forbidden", ServiceStateMachine.Check(s, ServiceTransitions.T16, Admin, null).Error.Code);
        Assert.Equal("forbidden", ServiceStateMachine.Check(s, ServiceTransitions.T16, Freelancer, null).Error.Code);
        Assert.Equal("service_not_delivered", ServiceStateMachine.Check(Svc(ServiceStatuses.InProgress), ServiceTransitions.T16, Client, null).Error.Code);
        Assert.True(ServiceStateMachine.Apply(s, ServiceTransitions.T16, Client, Now).IsSuccess);
        Assert.Equal((ServiceStatuses.Completed, Now), (s.Status, s.CompletedAt));
        Assert.Equal("service_final", ServiceStateMachine.Check(s, ServiceTransitions.T14, Client, Reason).Error.Code);
    }

    [Fact]
    public void Allowed_actions_follow_the_status_and_the_revision_budget()
    {
        Assert.Contains("accept-delivery", ServiceRules.AllowedActions("CLIENT", false, ServiceStatuses.Delivered, false, "DESIGN", 2, 3));
        Assert.Contains("request-revision", ServiceRules.AllowedActions("CLIENT", false, ServiceStatuses.Delivered, false, "DESIGN", 2, 3));
        Assert.DoesNotContain("request-revision", ServiceRules.AllowedActions("CLIENT", false, ServiceStatuses.Delivered, false, "DESIGN", 3, 3));
        Assert.Contains("approve-handover", ServiceRules.AllowedActions("CLIENT", false, ServiceStatuses.PendingClientApproval, true, "IMPLEMENTATION"));
        Assert.Contains("reply", ServiceRules.AllowedActions("CLIENT", false, ServiceStatuses.AwaitingClient, false, "DESIGN"));
        Assert.Contains("deliver", ServiceRules.AllowedActions("FREELANCER", true, ServiceStatuses.Revision, false, "DESIGN"));
        Assert.DoesNotContain("accept-delivery", ServiceRules.AllowedActions("ADMIN", false, ServiceStatuses.Delivered, false, "DESIGN"));
        Assert.Contains("grant-revisions", ServiceRules.AllowedActions("ADMIN", false, ServiceStatuses.Delivered, false, "DESIGN"));
        Assert.Contains("accept", ServiceRules.AllowedActions("FREELANCER", true, ServiceStatuses.PendingAcceptance, true, "IMPLEMENTATION"));
    }

    [Fact]
    public void Timeline_hides_the_offered_freelancer_and_other_peoples_reasons()
    {
        Assert.False(TimelineRules.ClientSeesRowFreelancer(ServiceTransitions.T06, ServiceStatuses.WaitingForDesign, Fl));
        Assert.True(TimelineRules.ClientSeesRowFreelancer(ServiceTransitions.T08, ServiceStatuses.PendingAcceptance, Fl));
        Assert.True(TimelineRules.ClientSeesReason(ServiceTransitions.T14));
        Assert.False(TimelineRules.FreelancerSeesReason(ServiceTransitions.T10, Guid.NewGuid(), Fl));
        Assert.True(TimelineRules.FreelancerSeesReason(ServiceTransitions.T14, Guid.NewGuid(), Fl));
    }

    private static ProjectServiceItem Apply(string from, string code, StatusActor actor)
    {
        var s = Svc(from);
        Assert.True(ServiceStateMachine.Apply(s, code, actor, Now, code == ServiceTransitions.T14 ? Reason : null).IsSuccess);
        return s;
    }
}
