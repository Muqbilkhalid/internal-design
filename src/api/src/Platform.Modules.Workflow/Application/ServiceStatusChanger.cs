using Platform.Modules.Workflow.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Workflow.Application;

/// <summary>
/// The single entry point for every service status change (B2 M1 t1). It runs <see cref="ServiceStateMachine"/> and adds the
/// history row to the unit of work, so the status and its history row are saved by the caller's one <c>SaveChangesAsync</c>.
/// The workflow engine of t2 (accept, decline, deliver, revise, hold, cancel...) extends this class and the transition table.
/// </summary>
public sealed class ServiceStatusChanger(AppDbContext db, TimeProvider clock, IDomainEvents? events = null)
{
    public Result<ServiceStatusHistory> Change(
        ProjectServiceItem service,
        string transitionCode,
        StatusActor actor,
        string? reason = null,
        string? correlationId = null,
        Guid? triggeredByServiceId = null,
        Guid? newFreelancerId = null,
        Guid? newAssignmentId = null)
    {
        var freelancerBefore = service.CurrentFreelancerId;
        var result = ServiceStateMachine.Apply(service, transitionCode, actor, clock.GetUtcNow(), reason, correlationId, triggeredByServiceId, newFreelancerId, newAssignmentId);
        if (result.IsSuccess)
        {
            db.Set<ServiceStatusHistory>().Add(result.Value);
            RaiseEvents(service, transitionCode, actor, freelancerBefore);
        }

        return result;
    }

    /// <summary>Writes the N-events of the transition into the outbox (ids and codes only), in the same unit of work as the status.</summary>
    private void RaiseEvents(ProjectServiceItem service, string transitionCode, StatusActor actor, Guid? freelancerBefore)
    {
        if (events is null)
        {
            return;
        }

        var limitReached = transitionCode == ServiceTransitions.T14 && service.RevisionsUsed >= service.RevisionsAllowed;
        foreach (var code in TransitionEvents.For(transitionCode, limitReached))
        {
            events.Raise(code, "PROJECT_SERVICE", service.Id, new Dictionary<string, string?>
            {
                ["transition"] = transitionCode,
                ["projectId"] = service.ProjectId.ToString(),
                ["serviceId"] = service.Id.ToString(),
                ["actorUserId"] = actor.UserId?.ToString(),
                ["actorRole"] = actor.Role,
                ["freelancerBefore"] = freelancerBefore?.ToString(),
                ["freelancerAfter"] = service.CurrentFreelancerId?.ToString(),
            });
        }
    }
}
