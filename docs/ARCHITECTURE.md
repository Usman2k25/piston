# Piston — Architecture

Piston follows **Clean Architecture**: business rules sit in the middle and know nothing about
databases, HTTP or UI. Outer layers depend on inner layers, never the other way round.

## Projects

| Project | Responsibility | Depends on |
|---|---|---|
| `Piston.Domain` | Entities, value objects, enums, calculators, domain rules | nothing |
| `Piston.Application` | Use-case handlers, ports (interfaces), validators, `Result<T>` | Domain |
| `Piston.Infrastructure` | EF Core + Postgres, repositories, Supabase Storage, Groq/Semantic Kernel, embeddings, PDF/QR, cache, job queue | Application, Domain |
| `Piston.Api` | Controllers, SignalR hub, JWT, middleware, background workers, **composition root** (`Program.cs`), Dockerfile | Application, Infrastructure, Contracts |
| `Piston.Contracts` | Request/response DTOs shared by API and clients | nothing |
| `Piston.Client` | Typed `HttpClient` API clients, token handler, offline abstractions | Contracts |
| `Piston.SharedUI` | Razor Class Library: every page, layout and component (MudBlazor) | Client, Contracts |
| `Piston.Web` | Blazor WebAssembly PWA host | SharedUI, Client, Contracts |
| `Piston.Mobile` | .NET MAUI Blazor Hybrid host (Android + Windows) | SharedUI, Client, Contracts |

## Layer diagram

```mermaid
flowchart TB
    subgraph Clients
        Web[Piston.Web<br/>Blazor WASM PWA]
        Mobile[Piston.Mobile<br/>MAUI Blazor Hybrid]
        SharedUI[Piston.SharedUI<br/>pages + components]
        Client[Piston.Client<br/>typed HttpClients]
    end

    subgraph Server
        Api[Piston.Api<br/>controllers, hubs, Program.cs]
        Infrastructure[Piston.Infrastructure<br/>EF Core, Supabase, Groq]
        Application[Piston.Application<br/>use cases + ports]
        Domain[Piston.Domain<br/>entities + rules]
    end

    Contracts[Piston.Contracts<br/>DTOs]

    Web --> SharedUI
    Mobile --> SharedUI
    Web --> Client
    Mobile --> Client
    SharedUI --> Client
    Client --> Contracts
    SharedUI --> Contracts

    Api --> Application
    Api --> Infrastructure
    Api --> Contracts
    Infrastructure --> Application
    Infrastructure --> Domain
    Application --> Domain

    Client -. HTTPS / JSON .-> Api
    Infrastructure -. Npgsql .-> DB[(Supabase PostgreSQL<br/>+ pgvector)]
    Infrastructure -. REST .-> Storage[(Supabase Storage)]
    Infrastructure -. OpenAI-compatible API .-> Groq[(Groq LLM)]
```

## The dependency rule

```
Domain        <- nothing
Application   -> Domain
Infrastructure-> Application, Domain
Api           -> Application, Infrastructure, Contracts   (composition root)
Contracts     <- nothing
Client        -> Contracts
SharedUI      -> Client, Contracts
Mobile, Web   -> SharedUI, Client, Contracts
```

Clients never reference Domain, Application or Infrastructure, so they can never see database
credentials or server-only types. Both clients talk to the server **only** through the REST API.

The rule is enforced by tests in `tests/Piston.ArchitectureTests`:

- `ProjectReferenceTests` reads every `src/*/*.csproj` and fails if a project references
  anything outside its allowed list (covers all nine projects, including Mobile and Web).
- `LayerDependencyTests` uses **NetArchTest** to check types: for example no type in Domain may
  use EF Core or ASP.NET Core, and no type in Client/SharedUI may use a Domain type.

Adding a forbidden reference makes `dotnet test` fail, which is how the rule is kept.

## How the API is assembled

`Piston.Api/Program.cs` is the **composition root**, the only place that knows every layer:

1. `AddApplication()` (Application) registers handlers and FluentValidation validators.
2. `AddInfrastructure(configuration)` (Infrastructure) binds each port to its implementation
   and reads options (`Supabase`, `Groq`, connection string) from configuration.
3. Cross-cutting HTTP concerns: Swagger (`/swagger`), health check (`/health`),
   `GlobalExceptionHandler` (unhandled exceptions become RFC 7807 ProblemDetails), CORS for the
   local Web dev server, and static files so the same container also serves the PWA.

Expected failures (validation, not found, forbidden, conflict) are **not exceptions**: handlers
return `Result<T>` with an `Error`, and `Http/ResultExtensions.ToActionResult` is the single place
that maps an `ErrorType` to an HTTP status code (400/403/404/409).

## Where SOLID is visible

| Principle | Concrete code |
|---|---|
| **S**ingle responsibility | `FuelEconomyCalculator` only calculates; `FuelEntryRepository` only persists; controllers only translate HTTP to handlers; `ResultExtensions` only maps errors to status codes |
| **O**pen/closed | `IInsightRule` implementations (`RepeatedRepairRule`, `ServiceGapRule`, `OdometerRollbackRule`, `FuelEconomyDropRule`): a new insight is a new class, nothing else changes. Same for `IDocumentTextExtractor` (PDF vs image) |
| **L**iskov substitution | `CachedCostSummaryService` and `CostSummaryService` are interchangeable `ICostSummaryService`s; fake repositories replace EF ones in tests |
| **I**nterface segregation | Small ports: `IFileStorage`, `IJobQueue`, `INotificationPublisher` instead of one large "IServices" |
| **D**ependency inversion | Handlers depend on `IVehicleRepository`, not `PistonDbContext`; Infrastructure is wired in `Program.cs` via `AddInfrastructure()` |

(Classes named here arrive in Phases 2–6; the table is the map to point at in the viva.)

## A request end to end

Example: the owner adds a fuel entry on the phone.

```mermaid
sequenceDiagram
    participant UI as SharedUI form (Mobile)
    participant C as FuelApiClient (Client)
    participant A as FuelController (Api)
    participant H as AddFuelEntryHandler (Application)
    participant R as IRecordRepository -> EF Core (Infrastructure)
    participant DB as Supabase Postgres

    UI->>C: AddAsync(request)
    C->>A: POST /api/vehicles/{id}/fuel (JWT)
    A->>H: Handle(command)
    H->>H: validate, check ownership (ICurrentUser), odometer must increase
    H->>R: Add(fuelEntry) + SaveChanges
    R->>DB: INSERT
    H-->>A: Result<FuelEntryDto>
    A-->>C: 201 Created (or ProblemDetails 400/404)
    C-->>UI: refresh
```

After saving, the handler invalidates the cached cost summary for that vehicle and writes an
audit event.

Phase 1 already has the same path working for a simple call: `Dashboard.razor` (SharedUI)
-> `SystemApiClient.GetInfoAsync` (Client) -> `GET /api/system/info` -> `SystemController` (Api)
-> `ApiInfoResponse` (Contracts).

## Hosting

- **Development:** plain HTTP on this PC only, so no dev certificate has to be trusted. API on
  `http://localhost:5080`, Web on `http://localhost:5090` calling the API through CORS; Mobile on
  Windows calls `http://localhost:5080`, the Android emulator calls `http://10.0.2.2:5080`
  (the emulator's address for the host PC). HTTPS profiles (`7080`) exist for later use.
- **Production:** one Docker image (`src/Piston.Api/Dockerfile`) publishes the Web PWA into the
  API's `wwwroot`, so one URL serves the API, Swagger and the PWA. Unknown `/api/*` paths return a
  JSON 404; any other unknown path returns `index.html` so PWA routes like `/vehicles/123` work.
