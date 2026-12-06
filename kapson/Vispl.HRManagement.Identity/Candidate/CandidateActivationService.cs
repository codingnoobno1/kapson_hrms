using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Vispl.HRManagement.BM.ITF.Recruitment;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.Identity.Admin;

namespace Vispl.HRManagement.Identity.Candidate;

public enum ActivationFailure { None, InvalidToken, WeakPassword, AlreadyActivated }

public sealed record ActivationResult(ActivationFailure Failure, IReadOnlyList<string> Errors)
{
    public bool Succeeded => Failure == ActivationFailure.None;
    public static ActivationResult Ok() => new(ActivationFailure.None, []);
    public static ActivationResult Fail(ActivationFailure failure, params string[] errors) => new(failure, errors);
}

public interface ICandidateActivationService
{
    /// <summary>
    /// Issues a one-time activation link if a candidate with this address exists. Returns the
    /// raw token only so the caller can deliver it; it is never returned to the requester,
    /// because that would let anyone activate someone else's account.
    /// </summary>
    Task<string?> RequestAsync(string tenantKey, string email, CancellationToken cancellationToken = default);

    Task<ActivationResult> ActivateAsync(
        string tenantKey, string token, string password, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates or resets a candidate's mobile onboarding login with a readable temporary ID
    /// and a policy-compliant temporary password, linking the candidate record immediately.
    /// </summary>
    Task<(string LoginId, string TemporaryPassword)> ProvisionTemporaryLoginAsync(
        string tenantKey,
        long candidateId,
        string email,
        string fullName,
        CancellationToken cancellationToken = default);
}

public sealed class CandidateActivationService(
    AdminIdentityDbContext dbContext,
    UserManager<AdminUser> userManager,
    ICandidateDirectory candidates,
    ILogger<CandidateActivationService> logger) : ICandidateActivationService
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    public async Task<string?> RequestAsync(
        string tenantKey, string email, CancellationToken cancellationToken = default)
    {
        var normalized = email.Trim().ToLowerInvariant();
        var candidate = await candidates.FindByEmailAsync(tenantKey, normalized, cancellationToken);

        // No candidate, or already activated: the caller is told nothing either way.
        if (candidate is null || !string.IsNullOrWhiteSpace(candidate.AccountId))
        {
            return null;
        }

        var now = DateTimeOffset.UtcNow;

        // Requesting a new link invalidates any outstanding one, so only the newest works.
        var outstanding = await dbContext.CandidateActivations
            .Where(item => item.TenantKey == tenantKey &&
                           item.CandidateId == candidate.CandidateId &&
                           item.ConsumedUtc == null &&
                           item.InvalidatedUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var item in outstanding)
        {
            item.InvalidatedUtc = now;
        }

        var raw = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

        dbContext.CandidateActivations.Add(new CandidateActivationEntity
        {
            TokenHash = Hash(raw),
            TenantKey = tenantKey,
            CandidateId = candidate.CandidateId,
            Email = normalized,
            CreatedUtc = now,
            ExpiresUtc = now.Add(Lifetime)
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        return raw;
    }

    public async Task<ActivationResult> ActivateAsync(
        string tenantKey, string token, string password, CancellationToken cancellationToken = default)
    {
        var hash = Hash(token);
        var now = DateTimeOffset.UtcNow;

        var activation = await dbContext.CandidateActivations
            .FirstOrDefaultAsync(item => item.TokenHash == hash && item.TenantKey == tenantKey, cancellationToken);

        if (activation is null || !activation.IsUsable(now))
        {
            return ActivationResult.Fail(ActivationFailure.InvalidToken, "This link is not valid or has expired.");
        }

        var candidate = await candidates.FindByEmailAsync(tenantKey, activation.Email, cancellationToken);
        if (candidate is null)
        {
            return ActivationResult.Fail(ActivationFailure.InvalidToken, "This link is not valid or has expired.");
        }

        if (!string.IsNullOrWhiteSpace(candidate.AccountId))
        {
            activation.ConsumedUtc = now;
            await dbContext.SaveChangesAsync(cancellationToken);
            return ActivationResult.Fail(ActivationFailure.AlreadyActivated, "This account is already active.");
        }

        var user = new AdminUser
        {
            // Identity usernames are globally unique, but the same person may apply to two
            // tenants with one address, so the tenant is part of the username. The separator
            // must be inside Identity's default AllowedUserNameCharacters, which excludes ':'.
            UserName = CandidateUserName(tenantKey, activation.Email),
            Email = activation.Email,
            DisplayName = candidate.FullName,
            TenantKey = tenantKey,
            Portal = AccountPortal.Candidate,
            CandidateId = candidate.CandidateId,
            IsActive = true,
            // The candidate chose this password themselves, so there is nothing to force.
            MustChangePassword = false,
            CreatedUtc = now,
            UpdatedUtc = now
        };

        // The same password policy as every other account: length, complexity, and lockout.
        var created = await userManager.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            return ActivationResult.Fail(
                ActivationFailure.WeakPassword,
                created.Errors.Select(error => error.Description).ToArray());
        }

        activation.ConsumedUtc = now;
        await dbContext.SaveChangesAsync(cancellationToken);

        await candidates.LinkAccountAsync(tenantKey, candidate.CandidateId, user.Id, cancellationToken);

        logger.LogInformation(
            "Candidate {CandidateId} activated an account for tenant {TenantKey}.",
            candidate.CandidateId, tenantKey);

        return ActivationResult.Ok();
    }

    /// <summary>The login a candidate signs in with. The mobile app composes the same value.</summary>
    public static string CandidateUserName(string tenantKey, string email) =>
        $"{tenantKey.Trim().ToLowerInvariant()}_{email.Trim().ToLowerInvariant()}";

    public async Task<(string LoginId, string TemporaryPassword)> ProvisionTemporaryLoginAsync(
        string tenantKey,
        long candidateId,
        string email,
        string fullName,
        CancellationToken cancellationToken = default)
    {
        var normalizedTenant = tenantKey.Trim().ToLowerInvariant();
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var tempPassword = GenerateTemporaryPassword();
        var now = DateTimeOffset.UtcNow;

        var existing = await userManager.Users.FirstOrDefaultAsync(
            u => u.Portal == AccountPortal.Candidate &&
                 u.TenantKey == normalizedTenant &&
                 (u.CandidateId == candidateId || u.NormalizedEmail == userManager.NormalizeEmail(normalizedEmail)),
            cancellationToken);

        if (existing is not null)
        {
            existing.CandidateId = candidateId;
            existing.DisplayName = string.IsNullOrWhiteSpace(fullName) ? existing.DisplayName : fullName.Trim();
            existing.IsActive = true;
            existing.MobileAccessEnabled = true;
            existing.MustChangePassword = false;
            existing.UpdatedUtc = now;

            var resetToken = await userManager.GeneratePasswordResetTokenAsync(existing);
            var reset = await userManager.ResetPasswordAsync(existing, resetToken, tempPassword);
            if (!reset.Succeeded)
            {
                throw new InvalidOperationException(
                    "Could not reset temporary candidate password: " +
                    string.Join(" ", reset.Errors.Select(e => e.Description)));
            }

            await userManager.ResetAccessFailedCountAsync(existing);
            await userManager.SetLockoutEndDateAsync(existing, null);
            await userManager.UpdateAsync(existing);
            await candidates.LinkAccountAsync(normalizedTenant, candidateId, existing.Id, cancellationToken);
            return (existing.UserName ?? normalizedEmail, tempPassword);
        }

        var loginId = $"KAP-ONB-{candidateId:D4}";
        if (await userManager.FindByNameAsync(loginId) is not null)
        {
            loginId = $"KAP-ONB-{candidateId:D4}-{RandomNumberGenerator.GetInt32(10, 99)}";
        }

        var user = new AdminUser
        {
            UserName = loginId,
            Email = normalizedEmail,
            EmailConfirmed = true,
            DisplayName = string.IsNullOrWhiteSpace(fullName) ? normalizedEmail : fullName.Trim(),
            TenantKey = normalizedTenant,
            Portal = AccountPortal.Candidate,
            CandidateId = candidateId,
            IsActive = true,
            MobileAccessEnabled = true,
            MustChangePassword = false,
            LockoutEnabled = true,
            CreatedUtc = now,
            UpdatedUtc = now
        };

        var created = await userManager.CreateAsync(user, tempPassword);
        if (!created.Succeeded)
        {
            throw new InvalidOperationException(
                "Could not create temporary candidate login: " +
                string.Join(" ", created.Errors.Select(e => e.Description)));
        }

        await candidates.LinkAccountAsync(normalizedTenant, candidateId, user.Id, cancellationToken);
        logger.LogInformation(
            "Provisioned temporary onboarding login {LoginId} for candidate {CandidateId} in tenant {TenantKey}.",
            loginId, candidateId, normalizedTenant);

        return (loginId, tempPassword);
    }

    private static string GenerateTemporaryPassword()
    {
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string lower = "abcdefghijkmnopqrstuvwxyz";
        const string digits = "23456789";
        const string symbols = "@#$%&*!";
        var pool = upper + lower + digits + symbols;

        var chars = new List<char>
        {
            upper[RandomNumberGenerator.GetInt32(upper.Length)],
            lower[RandomNumberGenerator.GetInt32(lower.Length)],
            digits[RandomNumberGenerator.GetInt32(digits.Length)],
            symbols[RandomNumberGenerator.GetInt32(symbols.Length)]
        };
        while (chars.Count < 12)
        {
            chars.Add(pool[RandomNumberGenerator.GetInt32(pool.Length)]);
        }
        for (var i = chars.Count - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }
        return new string([.. chars]);
    }

    private static string Hash(string value) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
