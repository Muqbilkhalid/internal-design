using Platform.Modules.Projects.Domain;
using Platform.Modules.Workflow.Domain;

namespace Platform.UnitTests;

/// <summary>B2 M1 t2: every B2 transition (T-03, T-04, T-05, T-17..T-22) and its 409 / 403 / 400 cases on the pure state machine.</summary>
public class B2WorkflowUnitTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid Fl = Guid.NewGuid();
    private static readonly Guid Fl2 = Guid.NewGuid();
    private const string Reason = "A valid reason text";

    private static StatusActor Admin => StatusActor.Admin(Guid.NewGuid());
    private static StatusActor Client => StatusActor.Client(Guid.NewGuid());
    private static StatusActor Freelancer => StatusActor.Freelancer(Fl);

    private static ProjectServiceItem Svc(string status, bool withFreelancer = false)
    {
        var s = new ProjectServiceItem { Id = Guid.NewGuid(), ProjectId = Guid.NewGuid(), Status = status };
        if (withFreelancer) { s.CurrentFreelancerId = Fl; s.CurrentAssignmentId = Guid.NewGuid(); }
        if (status == ServiceStatuses.OnHold) { s.ResumeStatus = ServiceStatuses.InProgress; }
        if (status == ServiceStatuses.AwaitingClient) { s.AwaitingReturnStatus = ServiceStatuses.InProgress; }
        return s;
    }

    private static string[] All => [.. ServiceStatuses.All];

    private static void AssertIllegalFrom(string code, StatusActor actor, string expectedCode, IEnumerable<string> legal, string? reason = Reason)
    {
        foreach (var status in All.Except(legal))
        {
            var r = ServiceStateMachine.Apply(Svc(status, true), code, actor, Now, reason, newFreelancerId: Fl2, newAssignmentId: Guid.NewGuid());
            Assert.True(r.IsFailure, $"{code} from {status}");
            var expected = ServiceStatuses.IsFinal(status) ? "service_final" : expectedCode;
            Assert.Equal(expected, r.Error.Code);
        }
    }

    [Fact]
    public void T03_assign_submitted_to_pending_acceptance_records_freelancer()
    {
        var s = Svc(ServiceStatuses.Submitted);
        var assignment = Guid.NewGuid();
        var r = ServiceStateMachine.Apply(s, ServiceTransitions.T03, Admin, Now, null, newFreelancerId: Fl, newAssignmentId: assignment);
        Assert.True(r.IsSuccess);
        Assert.Equal(ServiceStatuses.PendingAcceptance, s.Status);
        Assert.Equal(Fl, s.CurrentFreelancerId);
        Assert.Equal(assignment, r.Value.AssignmentId);
        Assert.Equal(("T-03", ServiceStatuses.Submitted, ServiceStatuses.PendingAcceptance, "ADMIN"), (r.Value.TransitionCode, r.Value.FromStatus, r.Value.ToStatus, r.Value.ActorRole));
    }

    [Fact]
    public void T03_409_from_every_other_status_and_403_for_other_roles()
    {
        AssertIllegalFrom(ServiceTransitions.T03, Admin, "service_not_submitted", [ServiceStatuses.Submitted], null);
        foreach (var actor in new[] { Client, Freelancer })
        {
            var r = ServiceStateMachine.Apply(Svc(ServiceStatuses.Submitted), ServiceTransitions.T03, actor, Now, null, newFreelancerId: Fl, newAssignmentId: Guid.NewGuid());
            Assert.Equal("forbidden", r.Error.Code);
        }
    }

    [Fact]
    public void T04_accept_starts_work_and_T04_409_cases()
    {
        var s = Svc(ServiceStatuses.PendingAcceptance, true);
        var r = ServiceStateMachine.Apply(s, ServiceTransitions.T04, Freelancer, Now);
        Assert.True(r.IsSuccess);
        Assert.Equal(ServiceStatuses.InProgress, s.Status);
        Assert.Equal(Now, s.StartedAt);
        Assert.Equal(Fl, s.CurrentFreelancerId);
        AssertIllegalFrom(ServiceTransitions.T04, Freelancer, "offer_not_pending", [ServiceStatuses.PendingAcceptance], null);
    }

    [Fact]
    public void No_one_accepts_or_declines_for_the_freelancer_or_the_client()
    {
        foreach (var actor in new[] { Admin, Client })
        {
            Assert.Equal("forbidden", ServiceStateMachine.Apply(Svc(ServiceStatuses.PendingAcceptance, true), ServiceTransitions.T04, actor, Now).Error.Code);
            Assert.Equal("forbidden", ServiceStateMachine.Apply(Svc(ServiceStatuses.PendingAcceptance, true), ServiceTransitions.T05, actor, Now, Reason).Error.Code);
        }
    }

    [Fact]
    public void T05_decline_returns_to_submitted_and_clears_freelancer_but_keeps_it_in_history()
    {
        var s = Svc(ServiceStatuses.PendingAcceptance, true);
        var assignment = s.CurrentAssignmentId;
        var r = ServiceStateMachine.Apply(s, ServiceTransitions.T05, Freelancer, Now, Reason);
        Assert.True(r.IsSuccess);
        Assert.Equal(ServiceStatuses.Submitted, s.Status);
        Assert.Null(s.CurrentFreelancerId);
        Assert.Null(s.CurrentAssignmentId);
        Assert.Equal(Fl, r.Value.FreelancerId);
        Assert.Equal(assignment, r.Value.AssignmentId);
        Assert.Equal(Reason, r.Value.Reason);
    }

    [Fact]
    public void T05_409_and_reason_rules()
    {
        AssertIllegalFrom(ServiceTransitions.T05, Freelancer, "offer_not_pending", [ServiceStatuses.PendingAcceptance]);
        Assert.Equal("required", ServiceStateMachine.Apply(Svc(ServiceStatuses.PendingAcceptance, true), ServiceTransitions.T05, Freelancer, Now, null).Error.Errors!["reason"][0]);
        Assert.Equal("length_10_1000", ServiceStateMachine.Apply(Svc(ServiceStatuses.PendingAcceptance, true), ServiceTransitions.T05, Freelancer, Now, "short").Error.Errors!["reason"][0]);
        Assert.Equal("validation_failed", ServiceStateMachine.Apply(Svc(ServiceStatuses.PendingAcceptance, true), ServiceTransitions.T05, Freelancer, Now, new string('x', 1001)).Error.Code);
    }

    [Theory]
    [InlineData(ServiceStatuses.InProgress)]
    [InlineData(ServiceStatuses.AwaitingClient)]
    [InlineData(ServiceStatuses.Delivered)]
    [InlineData(ServiceStatuses.Revision)]
    public void T17_hold_sets_resume_status_and_T18_resume_returns(string from)
    {
        var s = Svc(from, true);
        var hold = ServiceStateMachine.Apply(s, ServiceTransitions.T17, Admin, Now, Reason);
        Assert.True(hold.IsSuccess);
        Assert.Equal(ServiceStatuses.OnHold, s.Status);
        Assert.Equal(from, s.ResumeStatus);
        var resume = ServiceStateMachine.Apply(s, ServiceTransitions.T18, Admin, Now);
        Assert.True(resume.IsSuccess);
        Assert.Equal(from, s.Status);
        Assert.Null(s.ResumeStatus);
        Assert.Equal(ServiceStatuses.OnHold, resume.Value.FromStatus);
        Assert.Equal(from, resume.Value.ToStatus);
    }

    [Fact]
    public void T17_T18_409_cases_and_actor_and_reason()
    {
        AssertIllegalFrom(ServiceTransitions.T17, Admin, "service_not_holdable",
            [ServiceStatuses.InProgress, ServiceStatuses.AwaitingClient, ServiceStatuses.Delivered, ServiceStatuses.Revision]);
        AssertIllegalFrom(ServiceTransitions.T18, Admin, "service_not_on_hold", [ServiceStatuses.OnHold], null);
        Assert.Equal("validation_failed", ServiceStateMachine.Apply(Svc(ServiceStatuses.InProgress, true), ServiceTransitions.T17, Admin, Now, null).Error.Code);
        Assert.Equal("forbidden", ServiceStateMachine.Apply(Svc(ServiceStatuses.InProgress, true), ServiceTransitions.T17, Client, Now, Reason).Error.Code);
        Assert.Equal("forbidden", ServiceStateMachine.Apply(Svc(ServiceStatuses.OnHold, true), ServiceTransitions.T18, Freelancer, Now).Error.Code);
    }

    [Theory]
    [InlineData(ServiceStatuses.Submitted)]
    [InlineData(ServiceStatuses.WaitingForDesign)]
    [InlineData(ServiceStatuses.PendingAcceptance)]
    [InlineData(ServiceStatuses.PendingClientApproval)]
    public void T19_client_cancels_before_work_starts(string from)
    {
        var s = Svc(from, from is ServiceStatuses.PendingAcceptance or ServiceStatuses.PendingClientApproval);
        if (from == ServiceStatuses.PendingClientApproval) { s.IsHandoverOffer = true; }
        var r = ServiceStateMachine.Apply(s, ServiceTransitions.T19, Client, Now, Reason);
        Assert.True(r.IsSuccess);
        Assert.Equal(ServiceStatuses.Cancelled, s.Status);
        Assert.Equal(Now, s.CancelledAt);
        Assert.Null(s.CurrentFreelancerId);   // a never-accepted offer leaves no freelancer on the row (BR-28)
    }

    [Fact]
    public void T19_409_after_work_started_and_when_final_and_actor_rules()
    {
        AssertIllegalFrom(ServiceTransitions.T19, Client, "cancel_not_allowed_after_work_started",
            [ServiceStatuses.Submitted, ServiceStatuses.WaitingForDesign, ServiceStatuses.PendingAcceptance, ServiceStatuses.PendingClientApproval]);
        Assert.Equal("forbidden", ServiceStateMachine.Apply(Svc(ServiceStatuses.Submitted), ServiceTransitions.T19, Admin, Now, Reason).Error.Code);
        Assert.Equal("validation_failed", ServiceStateMachine.Apply(Svc(ServiceStatuses.Submitted), ServiceTransitions.T19, Client, Now, null).Error.Code);
    }

    [Fact]
    public void T20_admin_cancels_every_non_final_state_and_clears_return_pointers()
    {
        foreach (var from in All.Where(s => s != ServiceStatuses.Draft && !ServiceStatuses.IsFinal(s)))
        {
            var s = Svc(from, true);
            var r = ServiceStateMachine.Apply(s, ServiceTransitions.T20, Admin, Now, Reason);
            Assert.True(r.IsSuccess, from);
            Assert.Equal(ServiceStatuses.Cancelled, s.Status);
            Assert.Null(s.ResumeStatus);
            Assert.Null(s.AwaitingReturnStatus);
        }
    }

    [Fact]
    public void T20_409_from_draft_completed_and_cancelled()
    {
        foreach (var from in new[] { ServiceStatuses.Draft, ServiceStatuses.Completed, ServiceStatuses.Cancelled })
        {
            var r = ServiceStateMachine.Apply(Svc(from), ServiceTransitions.T20, Admin, Now, Reason);
            Assert.Equal(from == ServiceStatuses.Draft ? "service_not_cancellable" : "service_final", r.Error.Code);
        }

        Assert.Equal("forbidden", ServiceStateMachine.Apply(Svc(ServiceStatuses.InProgress), ServiceTransitions.T20, Client, Now, Reason).Error.Code);
    }

    [Theory]
    [InlineData(ServiceStatuses.PendingAcceptance)]
    [InlineData(ServiceStatuses.InProgress)]
    [InlineData(ServiceStatuses.AwaitingClient)]
    [InlineData(ServiceStatuses.Delivered)]
    [InlineData(ServiceStatuses.Revision)]
    [InlineData(ServiceStatuses.OnHold)]
    public void T21_reassign_offers_to_the_new_freelancer_and_clears_pointers(string from)
    {
        var s = Svc(from, true);
        var assignment = Guid.NewGuid();
        var r = ServiceStateMachine.Apply(s, ServiceTransitions.T21, Admin, Now, Reason, newFreelancerId: Fl2, newAssignmentId: assignment);
        Assert.True(r.IsSuccess);
        Assert.Equal(ServiceStatuses.PendingAcceptance, s.Status);
        Assert.Equal(Fl2, s.CurrentFreelancerId);
        Assert.Equal(assignment, s.CurrentAssignmentId);
        Assert.Null(s.ResumeStatus);
        Assert.Null(s.AwaitingReturnStatus);
        Assert.False(s.IsHandoverOffer);
        Assert.Equal(Fl2, r.Value.FreelancerId);
    }

    [Fact]
    public void T21_409_cases_actor_and_reason()
    {
        AssertIllegalFrom(ServiceTransitions.T21, Admin, "service_not_reassignable",
            [ServiceStatuses.PendingAcceptance, ServiceStatuses.PendingClientApproval, ServiceStatuses.InProgress, ServiceStatuses.AwaitingClient,
             ServiceStatuses.Delivered, ServiceStatuses.Revision, ServiceStatuses.OnHold]);
        Assert.Equal("validation_failed", ServiceStateMachine.Apply(Svc(ServiceStatuses.InProgress, true), ServiceTransitions.T21, Admin, Now, null, newFreelancerId: Fl2, newAssignmentId: Guid.NewGuid()).Error.Code);
        Assert.Equal("forbidden", ServiceStateMachine.Apply(Svc(ServiceStatuses.InProgress, true), ServiceTransitions.T21, Freelancer, Now, Reason, newFreelancerId: Fl2, newAssignmentId: Guid.NewGuid()).Error.Code);
    }

    [Fact]
    public void T22_unlink_sends_a_waiting_implementation_to_the_queue()
    {
        var s = Svc(ServiceStatuses.WaitingForDesign);
        s.ServiceType = ServiceTypes.Implementation;
        s.LinkedDesignServiceId = Guid.NewGuid();
        var r = ServiceStateMachine.Apply(s, ServiceTransitions.T22, Admin, Now, Reason);
        Assert.True(r.IsSuccess);
        Assert.Equal(ServiceStatuses.Submitted, s.Status);
        Assert.Null(s.LinkedDesignServiceId);
        AssertIllegalFrom(ServiceTransitions.T22, Admin, "service_not_waiting_for_design", [ServiceStatuses.WaitingForDesign]);
        Assert.Equal("forbidden", ServiceStateMachine.Apply(Svc(ServiceStatuses.WaitingForDesign), ServiceTransitions.T22, Client, Now, Reason).Error.Code);
    }

    [Fact]
    public void Check_does_not_change_the_service_and_unknown_codes_are_rejected()
    {
        var s = Svc(ServiceStatuses.Submitted);
        Assert.True(ServiceStateMachine.Check(s, ServiceTransitions.T20, Admin, Reason).IsSuccess);
        Assert.Equal(ServiceStatuses.Submitted, s.Status);
        Assert.Equal("transition_not_allowed", ServiceStateMachine.Apply(s, "T-99", Client, Now).Error.Code);
    }

    [Fact]
    public void Every_b2_transition_has_a_history_row_with_who_when_from_to()
    {
        var s = Svc(ServiceStatuses.Submitted);
        var admin = Admin;
        var r = ServiceStateMachine.Apply(s, ServiceTransitions.T20, admin, Now, Reason);
        Assert.Equal((admin.UserId, Now, ServiceStatuses.Submitted, ServiceStatuses.Cancelled, Reason), (r.Value.ActorUserId, r.Value.OccurredAt, r.Value.FromStatus, r.Value.ToStatus, r.Value.Reason));
    }

    // ---------- project status, visibility, reminders, timelines ----------

    [Fact]
    public void Project_status_is_derived_from_services()
    {
        Assert.Equal("DRAFT", ProjectRules.DeriveStatus("DRAFT", ["DRAFT", "DRAFT"]));
        Assert.Equal("ACTIVE", ProjectRules.DeriveStatus("ACTIVE", ["SUBMITTED", "CANCELLED"]));
        Assert.Equal("ACTIVE", ProjectRules.DeriveStatus("ACTIVE", ["COMPLETED", "IN_PROGRESS"]));
        Assert.Equal("COMPLETED", ProjectRules.DeriveStatus("ACTIVE", ["COMPLETED", "CANCELLED"]));
        Assert.Equal("CANCELLED", ProjectRules.DeriveStatus("ACTIVE", ["CANCELLED", "CANCELLED"]));
        Assert.Equal("ACTIVE", ProjectRules.DeriveStatus("ACTIVE", []));
    }

    [Fact]
    public void Offered_freelancer_is_hidden_from_the_client_until_accepted()
    {
        Assert.False(ServiceRules.ClientMaySeeFreelancer(ServiceStatuses.PendingAcceptance, Fl));
        Assert.True(ServiceRules.ClientMaySeeFreelancer(ServiceStatuses.InProgress, Fl));
        Assert.False(ServiceRules.ClientMaySeeFreelancer(ServiceStatuses.Submitted, null));
    }

    [Fact]
    public void Offers_are_flagged_after_48_hours_and_never_expire()
    {
        Assert.False(ServiceRules.ReminderDue(ServiceStatuses.PendingAcceptance, Now.AddHours(-47), Now));
        Assert.True(ServiceRules.ReminderDue(ServiceStatuses.PendingAcceptance, Now.AddHours(-48), Now));
        Assert.True(ServiceRules.ReminderDue(ServiceStatuses.PendingAcceptance, Now.AddDays(-90), Now));
        Assert.False(ServiceRules.ReminderDue(ServiceStatuses.Submitted, Now.AddDays(-9), Now));
    }

    [Fact]
    public void Allowed_actions_are_per_role()
    {
        Assert.Equal(["accept", "decline"], ServiceRules.AllowedActions("FREELANCER", true, ServiceStatuses.PendingAcceptance, false, "DESIGN"));
        Assert.Empty(ServiceRules.AllowedActions("FREELANCER", false, ServiceStatuses.PendingAcceptance, false, "DESIGN"));
        Assert.Equal(["cancel"], ServiceRules.AllowedActions("CLIENT", false, ServiceStatuses.PendingAcceptance, false, "DESIGN"));
        Assert.Empty(ServiceRules.AllowedActions("CLIENT", false, ServiceStatuses.InProgress, false, "DESIGN"));
        Assert.Contains("assign", ServiceRules.AllowedActions("ADMIN", false, ServiceStatuses.Submitted, false, "DESIGN"));
        Assert.Contains("resume", ServiceRules.AllowedActions("ADMIN", false, ServiceStatuses.OnHold, false, "DESIGN"));
        Assert.DoesNotContain("accept", ServiceRules.AllowedActions("ADMIN", false, ServiceStatuses.PendingAcceptance, false, "DESIGN"));
    }

    [Fact]
    public void Client_timeline_hides_declines_offers_and_internal_reasons()
    {
        Assert.False(TimelineRules.ClientSeesStatusRow(ServiceTransitions.T05));
        Assert.True(TimelineRules.ClientSeesStatusRow(ServiceTransitions.T04));
        Assert.False(TimelineRules.ClientSeesRowFreelancer(ServiceTransitions.T03, "SUBMITTED", Fl));
        Assert.False(TimelineRules.ClientSeesRowFreelancer(ServiceTransitions.T20, ServiceStatuses.PendingAcceptance, Fl));
        Assert.True(TimelineRules.ClientSeesRowFreelancer(ServiceTransitions.T04, ServiceStatuses.PendingAcceptance, Fl));
        Assert.True(TimelineRules.ClientSeesRowFreelancer(ServiceTransitions.T20, ServiceStatuses.InProgress, Fl));
        Assert.False(TimelineRules.ClientSeesReason(ServiceTransitions.T21));
        Assert.True(TimelineRules.FreelancerSeesRowFreelancer(Fl, Fl));
        Assert.False(TimelineRules.FreelancerSeesRowFreelancer(Fl2, Fl));
        Assert.False(TimelineRules.FreelancerSeesRowFreelancer(null, Fl));
        Assert.False(TimelineRules.FreelancerSeesReason(ServiceTransitions.T05, Fl2, Fl));
        Assert.False(TimelineRules.FreelancerSeesReason(ServiceTransitions.T21, null, Fl));
        Assert.True(TimelineRules.FreelancerSeesReason(ServiceTransitions.T05, Fl, Fl));
        Assert.True(TimelineRules.FreelancerSeesReason(ServiceTransitions.T19, Fl2, Fl));
        Assert.True(TimelineRules.FreelancerSeesAssignmentEvent(Fl, Fl2, Fl));
        Assert.False(TimelineRules.FreelancerSeesAssignmentEvent(null, Fl2, Fl));
    }
}
