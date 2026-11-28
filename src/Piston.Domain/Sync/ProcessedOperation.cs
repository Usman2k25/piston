using Piston.Domain.Common;

namespace Piston.Domain.Sync;

/// <summary>
/// Remembers an offline operation the mobile app already pushed. If the phone retries after a lost
/// response, the server finds the client id here and returns the earlier result instead of
/// creating a duplicate record (idempotency).
/// </summary>
public sealed class ProcessedOperation : Entity, IOwned
{
    private ProcessedOperation()
    {
    }

    public ProcessedOperation(Guid clientOperationId, Guid ownerId, Guid? resultId)
    {
        ClientOperationId = Guard.NotEmpty(clientOperationId, "Client operation id");
        OwnerId = Guard.NotEmpty(ownerId, "Owner");
        ResultId = resultId;
    }

    public Guid ClientOperationId { get; private set; }

    public Guid OwnerId { get; private set; }

    public Guid? ResultId { get; private set; }

    /// <summary>Set once the operation has created its record (the marker is saved with that record).</summary>
    public void SetResult(Guid resultId, DateTimeOffset now)
    {
        ResultId = Guard.NotEmpty(resultId, "Result id");
        Touch(now);
    }
}
