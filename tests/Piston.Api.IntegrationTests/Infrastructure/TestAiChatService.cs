using System.Collections.Concurrent;
using Piston.Application.Ai;

namespace Piston.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Stands in for Groq in API tests: no network, no key, predictable answers. JSON requests (the invoice reader)
/// get <see cref="InvoiceJson"/>; chat requests cite every source. Prompts are kept for assertions.
/// </summary>
public sealed class TestAiChatService : IAiChatService
{
    public const string InvoiceJson = """
        {"date":null,"workshop":"Test Motors","odometerKm":60500,"title":"Oil change","serviceType":"Maintenance","category":"Oil",
         "labourCost":1000,"items":[{"partName":"Engine oil 4L","quantity":1,"unitCost":6000}],"total":7000}
        """;

    public bool IsEnabled => true;

    public ConcurrentQueue<AiChatRequest> Requests { get; } = new();

    public Task<string> CompleteAsync(AiChatRequest request, CancellationToken cancellationToken = default)
    {
        Requests.Enqueue(request);
        return Task.FromResult(request.JsonOutput ? InvoiceJson : "Here is what your records say [S1, S2, S3, S4, S5, S6].");
    }
}
