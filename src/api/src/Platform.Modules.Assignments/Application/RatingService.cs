using Microsoft.EntityFrameworkCore;
using Platform.Modules.Assignments.Domain;
using Platform.Modules.Identity.Domain;
using Platform.Modules.Projects.Application;
using Platform.Modules.Projects.Domain;
using Platform.Modules.Workflow.Domain;
using Platform.Persistence;
using Platform.SharedKernel;

namespace Platform.Modules.Assignments.Application;

/// <summary>
/// Ratings of completed services (FR-61..64, OQ-5). The client of the project gives 1-5 stars and an optional comment once; it is final. Only admins
/// can read ratings; no freelancer-facing query or notification exists. An admin can hide a comment (reason required, audited).
/// </summary>
public sealed class RatingService(AppDbContext db, IAuditLog audit, TimeProvider clock)
{
    private const int CommentMax = 2000;

    /// <summary>The client of a COMPLETED service rates the freelancer who did the work. 409 <c>service_not_completed</c> / <c>already_rated</c>.</summary>
    public async Task<Result<RatingReceiptDto>> RateAsync(CurrentUser user, Guid serviceId, RateRequest? request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        var service = await db.Set<ProjectServiceItem>().AsNoTracking().FirstOrDefaultAsync(s => s.Id == serviceId && s.Status != ServiceStatuses.Draft, ct);
        var project = service is null ? null : await db.Set<Project>().AsNoTracking().FirstAsync(p => p.Id == service.ProjectId, ct);
        if (service is null || project is null || project.ClientId != user.Id) { return Result.Failure<RatingReceiptDto>(DeliveryErrors.NotFound); }

        var errors = new Dictionary<string, string[]>();
        if (request?.Stars is null or < 1 or > 5) { errors["stars"] = ["range_1_5"]; }
        var comment = string.IsNullOrWhiteSpace(request?.Comment) ? null : request!.Comment!.Trim();
        if (comment is { Length: > CommentMax }) { errors["comment"] = ["max_2000"]; }
        if (errors.Count > 0) { return Result.Failure<RatingReceiptDto>(ProjectErrors.Invalid(errors)); }

        if (service.Status != ServiceStatuses.Completed || service.CurrentFreelancerId is null) { return Result.Failure<RatingReceiptDto>(DeliveryErrors.NotCompleted); }
        if (await db.Set<Rating>().AnyAsync(r => r.ProjectServiceId == serviceId, ct)) { return Result.Failure<RatingReceiptDto>(DeliveryErrors.AlreadyRated); }

        var now = clock.GetUtcNow();
        var rating = new Rating
        {
            Id = Guid.CreateVersion7(),
            ProjectServiceId = service.Id,
            ProjectId = service.ProjectId,
            FreelancerId = service.CurrentFreelancerId.Value,
            ClientId = user.Id,
            Stars = (short)request!.Stars!.Value,
            Comment = comment,
            CreatedAt = now,
        };
        db.Set<Rating>().Add(rating);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ServiceWorkflowService.IsConcurrencyConflict(ex))
        {
            return Result.Failure<RatingReceiptDto>(DeliveryErrors.AlreadyRated);   // two parallel ratings: the unique index lets one win
        }

        return Result.Success(new RatingReceiptDto(service.Id, rating.Stars, now));
    }

    /// <summary>The rating of one service (admin only), or 404.</summary>
    public async Task<Result<RatingDto>> GetForServiceAsync(Guid serviceId, CancellationToken ct)
    {
        var rows = await QueryAsync(r => r.ProjectServiceId == serviceId, 1, 1, ct);
        return rows.Items.Count == 0 ? Result.Failure<RatingDto>(DeliveryErrors.NotFound) : Result.Success(rows.Items[0]);
    }

    /// <summary>Ratings, newest first, optionally of one freelancer (admin only).</summary>
    public async Task<Result<PagedResult<RatingDto>>> ListAsync(Guid? freelancerId, int page, int pageSize, CancellationToken ct)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            return Result.Failure<PagedResult<RatingDto>>(ProjectErrors.Invalid(new Dictionary<string, string[]> { [page < 1 ? "page" : "pageSize"] = [page < 1 ? "min_1" : "range_1_100"] }));
        }

        return Result.Success(await QueryAsync(r => freelancerId == null || r.FreelancerId == freelancerId, page, pageSize, ct));
    }

    /// <summary>Hides a comment from every report (reason 10-500 characters). The stars stay. Audited as <c>RATING_COMMENT_HIDDEN</c>.</summary>
    public async Task<Result<RatingDto>> HideCommentAsync(CurrentUser admin, Guid ratingId, HideCommentRequest? request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(admin);
        var rating = await db.Set<Rating>().FirstOrDefaultAsync(r => r.Id == ratingId, ct);
        if (rating is null) { return Result.Failure<RatingDto>(DeliveryErrors.NotFound); }

        var reason = request?.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length is < 10 or > 500)
        {
            return Result.Failure<RatingDto>(ProjectErrors.Invalid(new Dictionary<string, string[]> { ["reason"] = [string.IsNullOrEmpty(reason) ? "required" : "length_10_500"] }));
        }

        if (rating.Comment is null) { return Result.Failure<RatingDto>(DeliveryErrors.NoComment); }
        if (rating.CommentHidden) { return Result.Failure<RatingDto>(DeliveryErrors.AlreadyHidden); }

        rating.CommentHidden = true;
        rating.CommentHiddenAt = clock.GetUtcNow();
        rating.CommentHiddenBy = admin.Id;
        rating.CommentHiddenReason = reason;
        audit.Record(admin, new AuditEntry("RATING_COMMENT_HIDDEN", "RATING", rating.Id, new { commentHidden = false }, new { commentHidden = true }, reason, rating.ProjectId));
        await db.SaveChangesAsync(ct);
        return await GetForServiceAsync(rating.ProjectServiceId, ct);
    }

    private async Task<PagedResult<RatingDto>> QueryAsync(System.Linq.Expressions.Expression<Func<Rating, bool>> filter, int page, int pageSize, CancellationToken ct)
    {
        var query = db.Set<Rating>().AsNoTracking().Where(filter);
        var total = await query.CountAsync(ct);
        var rows = await (from r in query
                          join s in db.Set<ProjectServiceItem>().AsNoTracking() on r.ProjectServiceId equals s.Id
                          join u in db.Set<AppUser>().AsNoTracking() on r.FreelancerId equals u.Id
                          orderby r.CreatedAt descending, r.Id descending
                          select new { r, s.Reference, u.FullName }).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var items = rows.Select(x => new RatingDto(
            x.r.Id, x.r.ProjectServiceId, x.Reference, x.r.FreelancerId, x.FullName, x.r.ClientId, x.r.Stars,
            x.r.CommentHidden ? null : x.r.Comment, x.r.CommentHidden, x.r.CommentHiddenReason, x.r.CreatedAt)).ToList();
        return new PagedResult<RatingDto>(items, page, pageSize, total);
    }
}
