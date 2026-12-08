using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Inventory.Domain;

/// <summary>
/// Persists idempotency keys and stored responses for stock-changing operations.
/// </summary>
public sealed class StockOperationIdempotency : EntityBase
{
    private StockOperationIdempotency()
    {
    }

    public StockOperationIdempotency(
        string idempotencyKey,
        string operationType,
        string requestHash,
        int responseStatusCode,
        string responsePayloadJson)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw new InventoryDomainException("IdempotencyKey is required.");
        }

        IdempotencyKey = idempotencyKey.Trim();
        OperationType = operationType.Trim();
        RequestHash = requestHash;
        ResponseStatusCode = responseStatusCode;
        ResponsePayloadJson = responsePayloadJson;
    }

    public string IdempotencyKey { get; private set; } = string.Empty;

    public string OperationType { get; private set; } = string.Empty;

    public string RequestHash { get; private set; } = string.Empty;

    public int ResponseStatusCode { get; private set; }

    public string ResponsePayloadJson { get; private set; } = string.Empty;
}
