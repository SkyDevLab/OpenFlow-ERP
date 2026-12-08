using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using OpenFlowErp.Modules.Identity.Domain;

namespace OpenFlowErp.Modules.Identity.Security;

internal interface IPasswordService
{
    void ValidatePasswordPolicy(string password, string? email = null);

    string HashPassword(UserAccount user, string password);

    PasswordVerificationResult VerifyPassword(UserAccount user, string password);
}

internal sealed class Pbkdf2PasswordService : IPasswordService
{
    private readonly PasswordHasher<UserAccount> _hasher = new();
    private readonly IdentitySecurityOptions _options;

    public Pbkdf2PasswordService(IOptions<IdentitySecurityOptions> options)
    {
        _options = options.Value;
    }

    public void ValidatePasswordPolicy(string password, string? email = null)
    {
        if (string.IsNullOrEmpty(password))
        {
            throw new IdentityDomainException("Password is required.");
        }

        if (password.Length < _options.MinPasswordLength)
        {
            throw new IdentityDomainException(
                $"Password must be at least {_options.MinPasswordLength} characters long.");
        }

        if (password.Length > 128)
        {
            throw new IdentityDomainException("Password must not exceed 128 characters.");
        }

        if (_options.RequireUppercase && !password.Any(char.IsUpper))
        {
            throw new IdentityDomainException("Password must contain at least one uppercase letter.");
        }

        if (_options.RequireLowercase && !password.Any(char.IsLower))
        {
            throw new IdentityDomainException("Password must contain at least one lowercase letter.");
        }

        if (_options.RequireDigit && !password.Any(char.IsDigit))
        {
            throw new IdentityDomainException("Password must contain at least one digit.");
        }

        if (_options.RequireNonAlphanumeric && password.All(char.IsLetterOrDigit))
        {
            throw new IdentityDomainException("Password must contain at least one special character.");
        }

        if (!string.IsNullOrWhiteSpace(email))
        {
            var atIndex = email.IndexOf('@', StringComparison.Ordinal);
            var localPart = atIndex > 0 ? email[..atIndex].Trim() : email.Trim();
            if (localPart.Length >= 4
                && password.Contains(localPart, StringComparison.OrdinalIgnoreCase))
            {
                throw new IdentityDomainException("Password must not contain your email address.");
            }
        }
    }

    public string HashPassword(UserAccount user, string password) =>
        _hasher.HashPassword(user, password);

    public PasswordVerificationResult VerifyPassword(UserAccount user, string password)
    {
        if (string.IsNullOrEmpty(user.PasswordHash))
        {
            // Perform a dummy verification to keep timing uniform.
            var dummy = new UserAccount("dummy@example.invalid", "Dummy");
            var dummyHash = _hasher.HashPassword(dummy, "Dummy!Password#123");
            _ = _hasher.VerifyHashedPassword(dummy, dummyHash, password ?? string.Empty);
            return PasswordVerificationResult.Failed;
        }

        return _hasher.VerifyHashedPassword(user, user.PasswordHash, password ?? string.Empty);
    }
}
