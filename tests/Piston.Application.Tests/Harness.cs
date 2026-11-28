using Piston.Application.Jobs;
using Piston.Application.Records;
using Piston.Application.Vehicles;
using Piston.Domain.Common;
using Piston.Domain.Vehicles;

namespace Piston.Application.Tests;

/// <summary>One owner, an in-memory "database" of fakes, and helpers to build handlers against it.</summary>
internal sealed class Harness
{
    public Guid Owner { get; } = Guid.NewGuid();

    public Guid Stranger { get; } = Guid.NewGuid();

    public FakeClock Clock { get; } = new();

    public FakeVehicleRepository Vehicles { get; } = new();

    public FakeRecordRepository Records { get; } = new();

    public FakeDocumentRepository Documents { get; } = new();

    public FakeFileStorage Storage { get; } = new();

    public FakeCostCacheInvalidator CostCache { get; } = new();

    public FakeRentalRepository Rentals => _rentals ??= new FakeRentalRepository(Vehicles);

    public FakePassportRepository Passports => _passports ??= new FakePassportRepository(Vehicles);

    public FakePdfGenerator Pdf { get; } = new();

    private FakeRentalRepository? _rentals;
    private FakePassportRepository? _passports;

    public FakeAuditLog Audit { get; } = new();

    public FakeUnitOfWork UnitOfWork { get; } = new();

    public FakeJobRepository Jobs { get; } = new();

    public FakeJobQueue Queue { get; } = new();

    public FakeNotificationPublisher Notifications { get; } = new();

    public JobScheduler Scheduler => new(Jobs, Queue, Notifications);

    // ---- AI (Phase 6) ----
    public FakeKnowledgeRepository Knowledge { get; } = new();

    public FakeEmbeddingService Embeddings { get; } = new();

    public FakeVectorSearch Search => _search ??= new FakeVectorSearch(Knowledge);

    public FakeAiChatService Ai { get; } = new();

    public FakeAiConversationRepository Conversations { get; } = new();

    public FakeMaintenanceRepository Maintenance { get; } = new();

    private FakeVectorSearch? _search;

    public Piston.Application.Ai.KnowledgeIndexer Indexer => new(Knowledge, Embeddings);

    public Piston.Application.Ai.KnowledgeRetriever Retriever => new(Embeddings, Search);

    public Piston.Application.Ai.AiExplainer Explainer => new(Ai, Microsoft.Extensions.Logging.Abstractions.NullLogger<Piston.Application.Ai.AiExplainer>.Instance);

    public Piston.Application.Costs.CostSummaryService Costs => new(Records, Clock);

    public Piston.Application.Ai.VehicleDataToolsFactory Tools => new(Costs, Records);

    public FakeCurrentUser User(Guid? id = null) => new(id ?? Owner);

    public VehicleRecordWriter Writer(Guid? user = null) =>
        new(User(user), Vehicles, Records, Audit, UnitOfWork, CostCache, Scheduler, Notifications, Clock);

    public VehicleDtoMapper Mapper => new(Storage);

    /// <summary>A 2018 Honda Civic at 60,000 km owned by <see cref="Owner"/> (or <paramref name="owner"/>).</summary>
    public Vehicle AddCivic(Guid? owner = null, int odometer = 60_000)
    {
        var civic = new Vehicle(owner ?? Owner, "Honda", "Civic", 2018, FuelType.Petrol, Transmission.Automatic, Kilometres.Of(odometer), "Oriel");
        Vehicles.Add(civic);
        return civic;
    }
}
