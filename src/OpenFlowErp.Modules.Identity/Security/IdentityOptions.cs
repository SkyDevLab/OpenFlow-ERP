namespace OpenFlowErp.Modules.Identity.Security;

public sealed class IdentityJwtOptions
{
    public const string SectionName = "Identity:Jwt";

    public string Issuer { get; set; } = "OpenFlowErp";

    public string Audience { get; set; } = "OpenFlowErp.Api";

    public string? SigningKey { get; set; }

    public int AccessTokenMinutes { get; set; } = 15;

    public int RefreshTokenDays { get; set; } = 7;
}

public sealed class IdentitySecurityOptions
{
    public const string SectionName = "Identity:Security";

    public int MaxFailedAccessAttempts { get; set; } = 5;

    public int LockoutMinutes { get; set; } = 15;

    public int MinPasswordLength { get; set; } = 12;

    public bool RequireUppercase { get; set; } = true;

    public bool RequireLowercase { get; set; } = true;

    public bool RequireDigit { get; set; } = true;

    public bool RequireNonAlphanumeric { get; set; } = true;

    public string RefreshCookieName { get; set; } = "openerp_refresh_token";

    public int SecurityStampCacheSeconds { get; set; } = 30;

    public int AuthRateLimitPermitLimit { get; set; } = 20;
}

public sealed class IdentityBootstrapOptions
{
    public const string SectionName = "Identity:BootstrapAdmin";

    public bool Enabled { get; set; }

    public string? Email { get; set; }

    public string DisplayName { get; set; } = "System Administrator";

    public string? Password { get; set; }
}
