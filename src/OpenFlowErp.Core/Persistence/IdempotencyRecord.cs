using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Core.Persistence;

public enum IdempotencyStatus
{
    Processing = 0,
    Completed = 1
}

public sealed class IdempotencyRecord : EntityBase
{
    private IdempotencyRecord()
    {
    }

    public IdempotencyRecord(
        string idempotencyKey,
        string operationScope,
        string requestFingerprint,
        DateTimeOffset lockedUntilUtc,
        DateTimeOffset expiresAtUtc)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw new ArgumentException("IdempotencyKey is required.", nameof(idempotencyKey));
        }

        if (string.IsNullOrWhiteSpace(operationScope))
        {
            throw new ArgumentException("OperationScope is required.", nameof(operationScope));
        }

        if (string.IsNullOrWhiteSpace(requestFingerprint))
        {
            throw new ArgumentException("RequestFingerprint is required.", nameof(requestFingerprint));
        }

        IdempotencyKey = idempotencyKey.Trim();
        OperationScope = operationScope.Trim();
        RequestFingerprint = requestFingerprint.Trim();
        Status = IdempotencyStatus.Processing;
        LockedUntilUtc = lockedUntilUtc.ToUniversalTime();
        ExpiresAtUtc = expiresAtUtc.ToUniversalTime();
        Version = 1L;
    }

    public string IdempotencyKey { get; private set; } = string.Empty;

    public string OperationScope { get; private set; } = string.Empty;

    public string RequestFingerprint { get; private set; } = string.Empty;

    public IdempotencyStatus Status { get; private set; }

    public int? ResponseStatusCode { get; private set; }

    public string? ResponsePayloadJson { get; private set; }

    public DateTimeOffset? LockedUntilUtc { get; private set; }

    public DateTimeOffset? CompletedAtUtc { get; private set; }

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public long Version { get; private set; }

    public void MarkCompleted(int statusCode, string responsePayloadJson, DateTimeOffset completedAtUtc)
    {
        Status = IdempotencyStatus.Completed;
        ResponseStatusCode = statusCode;
        ResponsePayloadJson = responsePayloadJson;
        LockedUntilUtc = null;
        CompletedAtUtc = completedAtUtc.ToUniversalTime();
        Version++;
    }

    public void ReclaimLock(DateTimeOffset newLockedUntilUtc)
    {
        Status = IdempotencyStatus.Processing;
        LockedUntilUtc = newLockedUntilUtc.ToUniversalTime();
        Version++;
    }
}

public sealed class IdempotencyConflictException : Exception
{
    public IdempotencyConflictException(string message, bool isInFlight = false)
        : base(message)
    {
        IsInFlight = isInFlight;
    }

    public bool IsInFlight { get; }
}

public static class RequestFingerprintHasher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static string Compute<TRequest>(string operationScope, TRequest request)
    {
        var json = JsonSerializer.Serialize(new { operationScope, request }, JsonOptions);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(hash);
    }
}
