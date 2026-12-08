using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace OpenFlowErp.Modules.Identity.Application;

/// <summary>
/// Pluggable abstraction for delivering password reset tokens (e.g., via SMTP in a future notifications module).
/// </summary>
public interface IPasswordResetNotifier
{
    Task NotifyAsync(string email, string rawResetToken, DateTimeOffset expiresAtUtc, CancellationToken cancellationToken = default);
}

internal sealed class DefaultPasswordResetNotifier : IPasswordResetNotifier
{
    private readonly IHostEnvironment _environment;
    private readonly ILogger<DefaultPasswordResetNotifier> _logger;

    public DefaultPasswordResetNotifier(
        IHostEnvironment environment,
        ILogger<DefaultPasswordResetNotifier> logger)
    {
        _environment = environment;
        _logger = logger;
    }

    public Task NotifyAsync(
        string email,
        string rawResetToken,
        DateTimeOffset expiresAtUtc,
        CancellationToken cancellationToken = default)
    {
        if (_environment.IsDevelopment())
        {
            _logger.LogInformation(
                "[DEV ONLY] Password reset requested for {Email}. Token (expires {ExpiresAtUtc}): {ResetToken}",
                email,
                expiresAtUtc,
                rawResetToken);
        }
        else
        {
            _logger.LogWarning(
                "Password reset requested for {Email}, but no external IPasswordResetNotifier is configured. Reset token was not logged.",
                email);
        }

        return Task.CompletedTask;
    }
}
