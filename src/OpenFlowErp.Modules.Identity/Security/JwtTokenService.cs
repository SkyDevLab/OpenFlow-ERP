using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OpenFlowErp.Modules.Identity.Domain;

namespace OpenFlowErp.Modules.Identity.Security;

internal interface IJwtTokenService
{
    (string Token, DateTimeOffset ExpiresAtUtc) CreateAccessToken(UserAccount user);

    TokenValidationParameters GetValidationParameters();
}

internal sealed class JwtSigningKeyProvider
{
    private readonly byte[] _keyBytes;

    public JwtSigningKeyProvider(
        IOptions<IdentityJwtOptions> options,
        IHostEnvironment environment,
        ILogger<JwtSigningKeyProvider> logger)
    {
        var configured = options.Value.SigningKey;

        if (string.IsNullOrWhiteSpace(configured))
        {
            if (!environment.IsDevelopment())
            {
                throw new InvalidOperationException(
                    $"'{IdentityJwtOptions.SectionName}:SigningKey' must be configured in non-development environments " +
                    "via environment variables or mounted secrets.");
            }

            logger.LogWarning(
                "No '{Section}:SigningKey' configured in Development. Generating an ephemeral process-local signing key.",
                IdentityJwtOptions.SectionName);
            _keyBytes = RandomNumberGenerator.GetBytes(32);
            return;
        }

        var bytes = Encoding.UTF8.GetBytes(configured);
        if (bytes.Length < 32)
        {
            throw new InvalidOperationException(
                $"'{IdentityJwtOptions.SectionName}:SigningKey' must be at least 32 bytes (256 bits) for HS256.");
        }

        _keyBytes = bytes;
    }

    public SymmetricSecurityKey GetSigningKey() => new(_keyBytes);
}

internal sealed class JwtTokenService : IJwtTokenService
{
    public const string SecurityStampClaimType = "security_stamp";

    private readonly IdentityJwtOptions _options;
    private readonly JwtSigningKeyProvider _keyProvider;
    private readonly TimeProvider _timeProvider;
    private readonly JsonWebTokenHandler _tokenHandler = new();

    public JwtTokenService(
        IOptions<IdentityJwtOptions> options,
        JwtSigningKeyProvider keyProvider,
        TimeProvider timeProvider)
    {
        _options = options.Value;
        _keyProvider = keyProvider;
        _timeProvider = timeProvider;
    }

    public (string Token, DateTimeOffset ExpiresAtUtc) CreateAccessToken(UserAccount user)
    {
        var now = _timeProvider.GetUtcNow();
        var expires = now.AddMinutes(_options.AccessTokenMinutes > 0 ? _options.AccessTokenMinutes : 15);

        var claims = new Dictionary<string, object>
        {
            [JwtRegisteredClaimNames.Sub] = user.Id.ToString(),
            [JwtRegisteredClaimNames.Email] = user.Email,
            [JwtRegisteredClaimNames.Name] = user.DisplayName,
            [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("N"),
            [SecurityStampClaimType] = user.SecurityStamp
        };

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Claims = claims,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = new SigningCredentials(_keyProvider.GetSigningKey(), SecurityAlgorithms.HmacSha256)
        };

        var token = _tokenHandler.CreateToken(descriptor);
        return (token, expires);
    }

    public TokenValidationParameters GetValidationParameters() => new()
    {
        ValidateIssuer = true,
        ValidIssuer = _options.Issuer,
        ValidateAudience = true,
        ValidAudience = _options.Audience,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = _keyProvider.GetSigningKey(),
        ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = JwtRegisteredClaimNames.Name,
        RoleClaimType = ClaimTypes.Role
    };
}
