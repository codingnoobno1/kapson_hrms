using System.Globalization;
using System.Text.RegularExpressions;
using Vispl.HRManagement.BM.ITF.Mobile;
using Vispl.HRManagement.BM.ITF.Recruitment;
using Vispl.HRManagement.Contracts.Mobile.Recruitment;
using Vispl.HRManagement.Contracts.Mobile.Shared;
using Vispl.HRManagement.Contracts.Recruitment;
using Vispl.HRManagement.DL.ITF.Recruitment;

namespace Vispl.HRManagement.BM.Mobile;

/// <summary>
/// Real mobile job authoring, publication and status lifecycle backed by <see cref="IJobOpeningService"/>.
/// Jobs saved as Active (or published) are immediately visible on the public career page
/// (<c>GET api/public/v1/openings</c> and <c>kapson.com/careers</c>).
/// </summary>
public sealed partial class MobileJobService(
    IJobOpeningService openings,
    IApplicationRepository applications) : IMobileJobService
{
    private const string ViewPermission = "RECRUITMENT.VIEW";
    private const string ManagePermission = "RECRUITMENT.MANAGE";
    private const string PublishPermission = "RECRUITMENT.PUBLISH";

    public async Task<CursorPage<JobListItemDto>> ListAsync(
        MobileCallerContext caller, JobListQuery query, CancellationToken ct)
    {
        Require(caller, ViewPermission);
        var all = await openings.GetAllAsync(caller.TenantKey, ct);
        IEnumerable<JobOpeningDto> filtered = all;

        if (!string.IsNullOrWhiteSpace(query.Query))
        {
            filtered = filtered.Where(item =>
                item.Title.Contains(query.Query, StringComparison.OrdinalIgnoreCase) ||
                item.Department.Contains(query.Query, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(query.Department))
        {
            filtered = filtered.Where(item =>
                string.Equals(item.Department, query.Department, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(query.Location))
        {
            filtered = filtered.Where(item =>
                string.Equals(item.Location, query.Location, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            filtered = filtered.Where(item =>
                string.Equals(item.Status, query.Status, StringComparison.OrdinalIgnoreCase));
        }

        var ordered = filtered.OrderByDescending(i => i.UpdatedUtc).ThenBy(i => i.Title).ToList();
        var items = ordered.Take(Math.Clamp(query.PageSize, 1, 100)).Select(MapListItem).ToList();
        return new CursorPage<JobListItemDto>(items, null, false, query.PageSize, ordered.Count);
    }

    public async Task<JobDetailDto> GetAsync(MobileCallerContext caller, long jobId, CancellationToken ct)
    {
        Require(caller, ViewPermission);
        var opening = await RequireOwnedOpeningAsync(caller, jobId, ct);
        return new JobDetailDto(
            opening.Id,
            opening.Slug,
            opening.Title,
            opening.Department,
            opening.Location,
            opening.EmploymentType,
            opening.WorkMode,
            opening.Experience,
            opening.Summary,
            opening.Responsibilities,
            opening.Requirements,
            opening.IsPublished,
            opening.PublishedUtc,
            opening.UpdatedUtc,
            [
                new("edit", caller.Has(ManagePermission), null),
                new(opening.IsPublished ? "withdraw" : "publish", caller.Has(PublishPermission), null)
            ],
            opening.Status,
            opening.ExpiresOn,
            FormatSalary(opening),
            DateOnly.FromDateTime((opening.StatusChangedUtc ?? opening.UpdatedUtc).LocalDateTime));
    }

    public async Task<MutationResultDto> SaveDraftAsync(
        MobileCallerContext caller, long? jobId, SaveJobRequest request, CancellationToken ct)
    {
        Require(caller, ManagePermission);

        var existing = jobId is { } id ? await RequireOwnedOpeningAsync(caller, id, ct) : null;
        var title = request.Title.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new MobileValidationException("TITLE_REQUIRED", "Job title is required.");
        }

        var allOpenings = await openings.GetAllAsync(caller.TenantKey, ct);
        var slug = existing?.Slug ?? MakeUniqueSlug(title, allOpenings.Select(o => o.Slug));

        var requestedStatus = string.IsNullOrWhiteSpace(request.Status)
            ? (request.PublishImmediately ? "Active" : existing?.Status ?? "Draft")
            : request.Status.Trim();

        var isActive = string.Equals(requestedStatus, "Active", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(requestedStatus, "Published", StringComparison.OrdinalIgnoreCase) ||
                       request.PublishImmediately;

        var effectiveStatus = isActive ? "Active" : requestedStatus;
        var (parsedMin, parsedMax) = ParseSalaryRange(request.SalaryMinimum, request.SalaryMaximum, request.SalaryRange);

        var requirements = request.Requirements
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .ToList();
        var skills = request.Skills
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .ToList();
        if (skills.Count > 0)
        {
            requirements.Add($"Key Skills: {string.Join(", ", skills)}");
        }

        var dto = new JobOpeningDto
        {
            Id = existing?.Id ?? 0,
            TenantKey = caller.TenantKey,
            Slug = slug,
            Title = title,
            Department = request.Department.Trim(),
            Location = request.Location.Trim(),
            EmploymentType = string.IsNullOrWhiteSpace(request.EmploymentType) ? "Full-time" : request.EmploymentType.Trim(),
            WorkMode = string.IsNullOrWhiteSpace(request.WorkMode) ? "On-site" : request.WorkMode.Trim(),
            Experience = request.Experience?.Trim() ?? string.Empty,
            Summary = request.Summary?.Trim() ?? string.Empty,
            Responsibilities = request.Responsibilities.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).ToList(),
            Requirements = requirements,
            Status = effectiveStatus,
            IsPublished = isActive,
            ExpiresOn = request.ClosesOn,
            SalaryMinimum = parsedMin ?? existing?.SalaryMinimum,
            SalaryMaximum = parsedMax ?? existing?.SalaryMaximum,
            SalaryCurrencyCode = "INR"
        };

        var savedId = await openings.SaveAsync(dto, ct);
        var now = DateTimeOffset.UtcNow;

        return new MutationResultDto(
            savedId.ToString(CultureInfo.InvariantCulture),
            effectiveStatus,
            null,
            now,
            isActive
                ? $"Job opening \"{title}\" created and published to the Careers page."
                : $"Job opening \"{title}\" saved as {effectiveStatus}.",
            new Dictionary<string, string>
            {
                ["slug"] = slug,
                ["isPublished"] = isActive ? "true" : "false"
            });
    }

    public async Task<MutationResultDto> SaveCompensationAsync(
        MobileCallerContext caller, long jobId, SaveJobCompensationRequest request, CancellationToken ct)
    {
        Require(caller, ManagePermission);
        var opening = await RequireOwnedOpeningAsync(caller, jobId, ct);
        opening.SalaryMinimum = request.Minimum;
        opening.SalaryMaximum = request.Maximum;
        opening.SalaryCurrencyCode = string.IsNullOrWhiteSpace(request.CurrencyCode) ? "INR" : request.CurrencyCode.Trim().ToUpperInvariant();
        await openings.SaveAsync(opening, ct);
        return new MutationResultDto(jobId.ToString(CultureInfo.InvariantCulture), opening.Status, null, DateTimeOffset.UtcNow);
    }

    public async Task<IReadOnlyList<ApiWarningDto>> ValidateAsync(
        MobileCallerContext caller, long jobId, CancellationToken ct)
    {
        Require(caller, ManagePermission);
        var opening = await RequireOwnedOpeningAsync(caller, jobId, ct);
        var warnings = new List<ApiWarningDto>();
        if (string.IsNullOrWhiteSpace(opening.Summary))
        {
            warnings.Add(new ApiWarningDto("SUMMARY_EMPTY", "Add a job description before publishing.", "summary"));
        }
        return warnings;
    }

    public async Task<MutationResultDto> PublishAsync(
        MobileCallerContext caller, long jobId, PublishJobRequest request, CancellationToken ct)
    {
        Require(caller, PublishPermission);
        var opening = await RequireOwnedOpeningAsync(caller, jobId, ct);
        opening.Status = "Active";
        opening.IsPublished = true;
        await openings.SaveAsync(opening, ct);
        return new MutationResultDto(
            jobId.ToString(CultureInfo.InvariantCulture),
            "Active",
            null,
            DateTimeOffset.UtcNow,
            $"\"{opening.Title}\" is now live on the Careers page.");
    }

    public async Task<MutationResultDto> ChangeStatusAsync(
        MobileCallerContext caller, long jobId, ChangeJobStatusRequest request, CancellationToken ct)
    {
        Require(caller, PublishPermission);
        var opening = await RequireOwnedOpeningAsync(caller, jobId, ct);
        var target = request.Status.Trim();
        var isActive = string.Equals(target, "Active", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(target, "Published", StringComparison.OrdinalIgnoreCase);

        opening.Status = isActive ? "Active" : target;
        opening.IsPublished = isActive;
        await openings.SaveAsync(opening, ct);

        return new MutationResultDto(
            jobId.ToString(CultureInfo.InvariantCulture),
            opening.Status,
            null,
            DateTimeOffset.UtcNow,
            $"Job status updated to {opening.Status}.");
    }

    public async Task<MutationResultDto> DuplicateAsync(
        MobileCallerContext caller, long jobId, CancellationToken ct)
    {
        Require(caller, ManagePermission);
        var opening = await RequireOwnedOpeningAsync(caller, jobId, ct);
        var all = await openings.GetAllAsync(caller.TenantKey, ct);
        var copyTitle = $"{opening.Title} (Copy)";
        var copy = new JobOpeningDto
        {
            Id = 0,
            TenantKey = caller.TenantKey,
            Slug = MakeUniqueSlug(copyTitle, all.Select(o => o.Slug)),
            Title = copyTitle,
            Department = opening.Department,
            Location = opening.Location,
            EmploymentType = opening.EmploymentType,
            WorkMode = opening.WorkMode,
            Experience = opening.Experience,
            Summary = opening.Summary,
            Responsibilities = [.. opening.Responsibilities],
            Requirements = [.. opening.Requirements],
            Status = "Draft",
            IsPublished = false,
            ExpiresOn = opening.ExpiresOn,
            SalaryMinimum = opening.SalaryMinimum,
            SalaryMaximum = opening.SalaryMaximum,
            SalaryCurrencyCode = opening.SalaryCurrencyCode
        };
        var newId = await openings.SaveAsync(copy, ct);
        return new MutationResultDto(newId.ToString(CultureInfo.InvariantCulture), "Draft", null, DateTimeOffset.UtcNow);
    }

    public async Task<JobAnalyticsDto> GetAnalyticsAsync(
        MobileCallerContext caller, long jobId, JobAnalyticsQuery query, CancellationToken ct)
    {
        Require(caller, ViewPermission);
        await RequireOwnedOpeningAsync(caller, jobId, ct);
        var allApps = await applications.GetSummariesAsync(caller.TenantKey, null, null, ct);
        var mine = allApps.Where(a => a.Application.JobOpeningId == jobId).ToList();
        var byStage = mine.GroupBy(a => a.Application.Stage).ToDictionary(g => g.Key, g => g.Count());
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return new JobAnalyticsDto(
            jobId,
            new DateRangeDto(query.From ?? today.AddDays(-30), query.To ?? today, "UTC"),
            mine.Count,
            mine.Count,
            mine.Count == 0 ? 0m : 100m,
            0,
            new Dictionary<string, int> { ["CareerSite"] = mine.Count },
            byStage);
    }

    private async Task<JobOpeningDto> RequireOwnedOpeningAsync(
        MobileCallerContext caller, long jobId, CancellationToken ct)
    {
        var opening = await openings.GetByIdAsync(jobId, ct);
        if (opening is null || !string.Equals(opening.TenantKey, caller.TenantKey, StringComparison.OrdinalIgnoreCase))
        {
            throw new MobileNotFoundException($"Job opening {jobId} was not found.");
        }
        return opening;
    }

    private static (decimal? Min, decimal? Max) ParseSalaryRange(decimal? min, decimal? max, string? text)
    {
        if (min.HasValue || max.HasValue)
        {
            return (min ?? max, max ?? min);
        }
        if (string.IsNullOrWhiteSpace(text))
        {
            return (null, null);
        }

        var numbers = SalaryNumberRegex().Matches(text)
            .Select(m => m.Value.Replace(",", string.Empty))
            .Select(s => decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : (decimal?)null)
            .Where(v => v.HasValue && v.Value > 0)
            .Select(v => v!.Value)
            .ToList();

        return numbers.Count switch
        {
            0 => (null, null),
            1 => (numbers[0], numbers[0]),
            _ => (Math.Min(numbers[0], numbers[1]), Math.Max(numbers[0], numbers[1]))
        };
    }

    private static string MakeUniqueSlug(string title, IEnumerable<string> existingSlugs)
    {
        var baseSlug = NonSlugRegex().Replace(title.Trim().ToLowerInvariant(), "-").Trim('-');
        if (string.IsNullOrWhiteSpace(baseSlug))
        {
            baseSlug = "job-opening";
        }

        var taken = new HashSet<string>(existingSlugs, StringComparer.OrdinalIgnoreCase);
        if (!taken.Contains(baseSlug))
        {
            return baseSlug;
        }

        for (var i = 2; i < 1000; i++)
        {
            var candidate = $"{baseSlug}-{i}";
            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }
        return $"{baseSlug}-{Guid.NewGuid().ToString("N")[..6]}";
    }

    private static JobListItemDto MapListItem(JobOpeningDto opening) => new(
        opening.Id,
        opening.Slug,
        opening.Title,
        opening.Department,
        opening.Location,
        opening.EmploymentType,
        opening.WorkMode,
        opening.Experience,
        opening.Summary,
        opening.IsPublished,
        opening.PublishedUtc,
        opening.UpdatedUtc,
        opening.Status,
        opening.ExpiresOn,
        FormatSalary(opening),
        DateOnly.FromDateTime((opening.StatusChangedUtc ?? opening.UpdatedUtc).LocalDateTime));

    private static string? FormatSalary(JobOpeningDto opening)
    {
        if (opening.SalaryMinimum is not { } minimum || opening.SalaryMaximum is not { } maximum)
        {
            return null;
        }
        var culture = CultureInfo.GetCultureInfo("en-IN");
        var symbol = string.IsNullOrWhiteSpace(opening.SalaryCurrencyCode) || opening.SalaryCurrencyCode == "INR"
            ? "₹"
            : opening.SalaryCurrencyCode + " ";
        return $"{symbol}{minimum.ToString("#,##0", culture)} - {symbol}{maximum.ToString("#,##0", culture)} p.a.";
    }

    private static void Require(MobileCallerContext caller, string permission)
    {
        if (!caller.Has(permission))
        {
            throw new MobileAccessDeniedException(permission);
        }
    }

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NonSlugRegex();

    [GeneratedRegex(@"\d[\d,]*(?:\.\d+)?")]
    private static partial Regex SalaryNumberRegex();
}
