using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Platform.SharedKernel;

namespace Platform.Api.Problems;

/// <summary>RFC 9457 problem details with a stable <c>code</c> (architecture section 11.4).</summary>
public static class ApiProblems
{
    public const string ContentType = "application/problem+json";

    public static int StatusFor(string code) => code switch
    {
        "validation_failed" or "body_or_attachment_required" or "otp_attempts_exceeded" =>StatusCodes.Status400BadRequest,
        "unauthenticated" or "token_expired" => StatusCodes.Status401Unauthorized,
        "forbidden" or "chat_read_only" or "account_deactivated" or "account_locked" or "mfa_required" or "reauth_required"
            or "email_not_verified" or "external_sign_in_not_allowed" => StatusCodes.Status403Forbidden,
        "not_found" => StatusCodes.Status404NotFound,
        "status_changed" or "transition_not_allowed" or "email_already_registered" or "account_has_active_services" or "provider_already_linked"
            or "mobile_already_registered" or "freelancer_has_active_assignments" or "last_active_admin" or "cannot_deactivate_self"
            or "code_already_exists" or "name_already_exists" or "catalog_service_locked" or "lookup_code_locked"
            or "project_not_draft" or "project_edit_locked" or "service_not_draft" or "service_not_editable"
            or "service_final" or "service_not_submitted" or "offer_not_pending" or "service_not_holdable" or "service_not_on_hold"
            or "cancel_not_allowed_after_work_started" or "service_not_cancellable" or "service_not_reassignable"
            or "service_not_waiting_for_design" or "approval_not_pending" or "service_not_askable" or "service_not_awaiting_client"
            or "service_not_in_progress" or "service_not_in_revision" or "service_not_delivered" or "revision_limit_reached"
            or "service_not_deliverable" or "deliverable_frozen" or "service_not_completed" or "already_rated" or "no_comment"
            or "already_hidden" or "concurrency_conflict" or "service_not_started" or "invitation_already_used" or "email_already_verified" => StatusCodes.Status409Conflict,
        "scanner_unavailable" => StatusCodes.Status503ServiceUnavailable,
        "rate_limited" => StatusCodes.Status429TooManyRequests,
        "internal_error" => StatusCodes.Status500InternalServerError,
        _ => StatusCodes.Status422UnprocessableEntity,
    };

    public static ProblemDetails Create(HttpContext context, string code, string title, IReadOnlyDictionary<string, string[]>? errors = null, IReadOnlyDictionary<string, object?>? extensions = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        var problem = new ProblemDetails
        {
            Type = "https://errors.platform.sa/" + code,
            Title = title,
            Status = StatusFor(code),
        };
        Decorate(context, problem, code, errors);
        if (extensions is not null)
        {
            foreach (var (key, value) in extensions)
            {
                problem.Extensions[key] = value;   // e.g. account_locked: lockedUntil, supportEmail
            }
        }

        return problem;
    }

    public static void Decorate(HttpContext context, ProblemDetails problem, string code, IReadOnlyDictionary<string, string[]>? errors = null)
    {
        problem.Extensions["code"] = code;
        problem.Extensions["traceId"] = System.Diagnostics.Activity.Current?.Id ?? context.TraceIdentifier;
        if (errors is { Count: > 0 })
        {
            problem.Extensions["errors"] = errors;
        }
    }

    public static ObjectResult ToResult(this ControllerBase controller, Error error)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(error);
        var problem = Create(controller.HttpContext, error.Code, error.Message, error.Errors, error.Extensions);
        var result = new ObjectResult(problem) { StatusCode = problem.Status };
        result.ContentTypes.Add(ContentType);
        return result;
    }

    public static CurrentUser ToCurrentUser(this ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        var sub = principal.FindFirstValue("sub") ?? throw new InvalidOperationException("The token has no sub claim.");
        var roles = principal.FindAll("roles").Select(c => c.Value).ToArray();
        return new CurrentUser(Guid.Parse(sub), roles);
    }
}
