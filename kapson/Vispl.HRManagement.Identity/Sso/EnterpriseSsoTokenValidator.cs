using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Vispl.HRManagement.Contracts.Admin;

namespace Vispl.HRManagement.Identity.Sso;

public sealed record ServiceTokenValidationResult(
    bool Succeeded,
    ClaimsPrincipal? Principal,
    int StatusCode,
    string? Error);

public interface IEnterpriseSsoTokenValidator
{
    Task<ServiceTokenValidationResult> ValidateServiceTokenAsync(
        string? authorizationHeader,
        string requiredScope,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Validates RS256 M2M Bearer JWTs issued by the Enterprise OIDC IdP using live cached OIDC Discovery / JWKS.
/// Zero shared symmetric secret: HRMS only holds the IdP's public keys and cannot forge service tokens.
/// </summary>
public sealed class EnterpriseSsoTokenValidator : IEnterpriseSsoTokenValidator
{
    private readonly EnterpriseSsoOptions _options;
    private readonly ILogger<EnterpriseSsoTokenValidator> _logger;
    private readonly ConfigurationManager<OpenIdConnectConfiguration>? _configManager;

    public EnterpriseSsoTokenValidator(
        IOptions<EnterpriseSsoOptions> options,
        ILogger<EnterpriseSsoTokenValidator> logger,
        IHttpClientFactory? httpClientFactory = null)
    {
        _options = options.Value;
        _logger = logger;

        if (_options.Enabled && !string.IsNullOrWhiteSpace(_options.Authority))
        {
            var metadataAddress = $"{_options.Authority.Trim().TrimEnd('/')}/.well-known/openid-configuration";
            var httpClient = httpClientFactory?.CreateClient("EnterpriseOidcDiscovery") ?? new HttpClient();
            var retriever = new HttpDocumentRetriever(httpClient)
            {
                RequireHttps = _options.RequireHttpsMetadata
            };
            _configManager = new ConfigurationManager<OpenIdConnectConfiguration>(
                metadataAddress,
                new OpenIdConnectConfigurationRetriever(),
                retriever);
        }
    }

    public async Task<ServiceTokenValidationResult> ValidateServiceTokenAsync(
        string? authorizationHeader,
        string requiredScope,
        CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled || _configManager is null)
        {
            return new(false, null, 404, "Enterprise SSO federation is disabled on this HRMS instance.");
        }

        if (string.IsNullOrWhiteSpace(authorizationHeader) ||
            !authorizationHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return new(false, null, 401, "Missing Bearer authorization header.");
        }

        var rawToken = authorizationHeader["Bearer ".Length..].Trim();
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return new(false, null, 401, "Empty Bearer token.");
        }

        try
        {
            var oidcConfig = await _configManager.GetConfigurationAsync(cancellationToken);
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var validationParams = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = _options.EffectiveIssuer,
                ValidateAudience = true,
                ValidAudience = string.IsNullOrWhiteSpace(_options.ServiceTokenAudience) ? "vispl.hr.api" : _options.ServiceTokenAudience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKeys = oidcConfig.SigningKeys,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30)
            };

            var principal = handler.ValidateToken(rawToken, validationParams, out _);
            var authZone = principal.FindFirst("auth_zone")?.Value;
            if (!string.Equals(authZone, "enterprise_service", StringComparison.Ordinal))
            {
                return new(false, null, 403, "Token is not an authorized enterprise service token.");
            }

            if (!HasScope(principal, requiredScope))
            {
                return new(false, null, 403, $"Required scope '{requiredScope}' is missing.");
            }

            return new(true, principal, 200, null);
        }
        catch (SecurityTokenException ex)
        {
            _logger.LogWarning(ex, "Rejected invalid Enterprise RS256 service token.");
            return new(false, null, 401, "Invalid or expired service token.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to validate Enterprise RS256 service token against IdP JWKS.");
            return new(false, null, 503, "Unable to reach Enterprise Identity Provider JWKS.");
        }
    }

    private static bool HasScope(ClaimsPrincipal principal, string requiredScope)
    {
        if (principal.FindAll("scp").Any(c => string.Equals(c.Value, requiredScope, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        var scopeClaim = principal.FindFirst("scope")?.Value;
        if (string.IsNullOrWhiteSpace(scopeClaim)) return false;

        return scopeClaim.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(s => string.Equals(s, requiredScope, StringComparison.OrdinalIgnoreCase));
    }
}
