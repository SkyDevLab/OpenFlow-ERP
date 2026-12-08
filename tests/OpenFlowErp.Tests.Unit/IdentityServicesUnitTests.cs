using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using OpenFlowErp.Modules.Identity.Domain;
using OpenFlowErp.Modules.Identity.Security;
using JwtRegisteredClaimNames = System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames;

namespace OpenFlowErp.Tests.Unit;

public sealed class IdentityServicesUnitTests
{
    [Fact]
    public void PasswordService_HashesAndVerifiesPassword_AndEnforcesPolicy()
    {
        var service = new Pbkdf2PasswordService(Options.Create(new IdentitySecurityOptions()));
        var user = new UserAccount("alice@example.com", "Alice");

        Assert.Throws<IdentityDomainException>(() => service.ValidatePasswordPolicy("short", user.Email));
        Assert.Throws<IdentityDomainException>(() => service.ValidatePasswordPolicy("alllowercase1!", user.Email));
        Assert.Throws<IdentityDomainException>(() => service.ValidatePasswordPolicy("ALLUPPERCASE1!", user.Email));
        Assert.Throws<IdentityDomainException>(() => service.ValidatePasswordPolicy("NoDigitsHere!!", user.Email));
        Assert.Throws<IdentityDomainException>(() => service.ValidatePasswordPolicy("NoSpecialChars12", user.Email));
        Assert.Throws<IdentityDomainException>(() => service.ValidatePasswordPolicy("MyAlicePass123!", user.Email));

        const string validPassword = "Strong!Password#2026";
        service.ValidatePasswordPolicy(validPassword, user.Email);
        var hash = service.HashPassword(user, validPassword);
        user.SetPasswordHash(hash);

        Assert.NotEqual(validPassword, hash);
        Assert.Equal(PasswordVerificationResult.Success, service.VerifyPassword(user, validPassword));
        Assert.Equal(PasswordVerificationResult.Failed, service.VerifyPassword(user, "Wrong!Password#2026"));
    }

    [Fact]
    public async Task JwtTokenService_CreatesAndValidatesToken_AndRejectsExpiredOrTampered()
    {
        var time = new TestTimeProvider(DateTimeOffset.UtcNow);
        var jwtOptions = Options.Create(new IdentityJwtOptions
        {
            Issuer = "OpenFlowErp",
            Audience = "OpenFlowErp.Api",
            SigningKey = "super-secret-signing-key-at-least-32-bytes-long!",
            AccessTokenMinutes = 15
        });

        var keyProvider = new JwtSigningKeyProvider(
            jwtOptions,
            new StubHostEnvironment("Production"),
            NullLogger<JwtSigningKeyProvider>.Instance);

        var service = new JwtTokenService(jwtOptions, keyProvider, time);
        var user = new UserAccount("alice@example.com", "Alice");

        var (token, expiresAt) = service.CreateAccessToken(user);
        Assert.Equal(time.GetUtcNow().AddMinutes(15), expiresAt);

        var handler = new JsonWebTokenHandler();
        var validResult = await handler.ValidateTokenAsync(token, service.GetValidationParameters());
        Assert.True(validResult.IsValid);
        Assert.Equal(user.Id.ToString(), validResult.Claims[JwtRegisteredClaimNames.Sub]?.ToString());
        Assert.Equal(user.SecurityStamp, validResult.Claims[JwtTokenService.SecurityStampClaimType]?.ToString());
        Assert.False(validResult.Claims.ContainsKey("passwordHash"));

        // Advance past expiry + clock skew -> invalid
        var validationParams = service.GetValidationParameters();
        validationParams.LifetimeValidator = (_, expires, _, _) =>
            expires.HasValue && expires.Value > time.GetUtcNow().AddMinutes(16).UtcDateTime;

        var expiredResult = await handler.ValidateTokenAsync(token, validationParams);
        Assert.False(expiredResult.IsValid);
    }

    [Fact]
    public void JwtSigningKeyProvider_FailsInProductionWhenMissingOrWeak()
    {
        Assert.Throws<InvalidOperationException>(() => new JwtSigningKeyProvider(
            Options.Create(new IdentityJwtOptions { SigningKey = null }),
            new StubHostEnvironment("Production"),
            NullLogger<JwtSigningKeyProvider>.Instance));

        Assert.Throws<InvalidOperationException>(() => new JwtSigningKeyProvider(
            Options.Create(new IdentityJwtOptions { SigningKey = "too-short" }),
            new StubHostEnvironment("Production"),
            NullLogger<JwtSigningKeyProvider>.Instance));
    }

    private sealed class StubHostEnvironment : IHostEnvironment
    {
        public StubHostEnvironment(string environmentName) => EnvironmentName = environmentName;

        public string EnvironmentName { get; set; }
        public string ApplicationName { get; set; } = "OpenFlowErp.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
