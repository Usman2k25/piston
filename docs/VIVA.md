# Viva guide

## 1. Two-minute pitch

> In Pakistan a used car's history lives in WhatsApp chats, paper receipts and the seller's memory. Owners don't know
> what their car really costs them. Buyers can't check what they are told. Resellers and people who rent out cars
> track everything in notebooks.
>
> **Piston gives each car one digital history.** It covers purchase, fuel, services with parts and labour, expenses,
> rentals and the sale. From those records it calculates fuel economy, cost per kilometre, total cost of ownership,
> rental income and profit, all in C# and all unit-tested.
>
> When the owner sells, they share a **Vehicle Passport**: a read-only link and QR code showing only the sections
> they chose. It expires or can be revoked, and it clearly says the records are owner-supplied. An **AI assistant**
> answers questions from the car's own records and approved guides, always with sources. It never invents numbers,
> and the whole app still works with the AI switched off.
>
> One C# solution covers everything: an ASP.NET Core API, a Blazor PWA and a .NET MAUI app sharing the same screens.
> They are built on Clean Architecture with Supabase Postgres + pgvector, SignalR, a background job queue, offline
> SQLite sync and Semantic Kernel on Groq.

## 2. Demo script (about 8 minutes)

Before the viva:
1. Run `dotnet test Piston.sln` once (all green, about 5 minutes).
2. Start the API and the Web app (see README).
3. Sign in as the demo account `demo@piston.local`. Its password is in your user-secrets as `Seed:DemoPassword`.

| Step | Show | Point out |
|---|---|---|
| 1 | Dashboard | 3 cars: sold, rental, in preparation. Profit, rental income, spend chart, fuel economy, upcoming maintenance. The "Live" chip is SignalR |
| 2 | Corolla → Fuel / Service / Timeline | Evidence labels; km/L only uses full-to-full fills; cost summary is cached for 2 min and cleared by every write |
| 3 | Add a fuel fill on the phone (or a second browser) | The dashboard updates on its own (`DashboardChanged` over SignalR) |
| 4 | Odometer: type a lower reading, then edit it | Rollback flag, then re-flagging the history in time order |
| 5 | Rentals → calendar → booking | State machine Requested → Confirmed → CheckedOut → Returned → Closed; overlap rejected; agreement PDF |
| 6 | Civic → Profit card | Sale + rental income − purchase − costs, matches a hand calculation |
| 7 | Passports → create (service history only) → open link → revoke → open again | Only the token's SHA-256 hash is stored; revoked = 404 |
| 8 | AI Assistant → "When was my last oil change?" | The answer cites the record (chip `S1`); then "What does a radiator do?" cites a guide |
| 9 | AI → Invoice reader → upload a PDF invoice | Queued job, live progress, draft checked in C#, owner confirms, real record created |
| 10 | Swagger `/swagger` | 97 endpoints; try one with the Authorize button |
| 11 | `docs/test-results.md` (or run the tests) | 261 tests: domain, application with fakes, architecture rule, integration against real Postgres |

## 3. Architecture walk-through (what to say)

1. **Projects and the dependency rule** (`docs/ARCHITECTURE.md`). Domain depends on nothing. Application defines
   ports. Infrastructure implements them. The API is the composition root. Clients only know Contracts. This is
   enforced by `tests/Piston.ArchitectureTests`, so it can be shown failing if someone breaks it.
2. **One request end to end**, "add fuel":
   1. Request path: `FuelTab.razor` → `RecordsApiClient.AddFuelAsync` → `POST /api/vehicles/{id}/fuel` →
      `RecordsController.AddFuel` → `AddFuelEntryHandler`.
   2. The handler validates, loads the car by Id **and** owner, creates the entity, and adds the odometer reading
      with its rollback flag.
   3. `VehicleRecordWriter.SaveAsync` saves the record, its audit row and its job in one transaction. It then clears
      the cost cache, starts the `IndexRecord` job and sends `DashboardChanged` over SignalR.
   4. The API returns `201`.
3. **Expected failures are values, not exceptions:** `Result<T>` becomes HTTP status codes in one place
   (`Api/Http/ResultExtensions.cs`). Broken domain rules throw `DomainException`, which becomes a 409.

## 4. The 10 mandatory features: where they live

| # | Feature | Where (paths under `src/`) |
|---|---|---|
| 1 | REST API + typed HttpClient | `Piston.Api/Controllers/*` (97 endpoints, `docs/API.md`), `Piston.Client/*ApiClient.cs` |
| 2 | EF Core + migrations behind repositories | `Piston.Infrastructure/Persistence/PistonDbContext.cs`, `Configurations/`, `Migrations/`, `Repositories/` |
| 3 | Local SQLite | `Piston.Mobile/Data/LocalStore.cs` (cache + pending queue), `Piston.Client/Offline/SyncService.cs` |
| 4 | Cache with expiry + invalidation | `Piston.Infrastructure/Caching/CachedCostSummaryService.cs` (decorator, key `cost:{owner}:{vehicle}`, 2 min) |
| 5 | Queue | `Piston.Infrastructure/Jobs/ChannelJobQueue.cs`, `Piston.Api/Workers/JobWorker.cs`, `ProcessingJobs` table |
| 6 | Auth: sign-up, login, roles, JWT | `Piston.Infrastructure/Identity/*`, `Piston.Api/Auth/AuthenticationSetup.cs`, `Piston.Client/Auth/*` |
| 7 | SignalR | `Piston.Api/Hubs/NotificationsHub.cs`, `SignalRNotificationPublisher.cs`, `Piston.Client/Realtime/NotificationService.cs` |
| 8 | Semantic Kernel + RAG | `Piston.Infrastructure/Ai/GroqChatService.cs`, `OnnxEmbeddingService.cs`, `PgVectorSearch.cs`; `Piston.Application/Ai/*` |
| 9 | Docker | `Piston.Api/Dockerfile` (multi-stage: API + PWA + embedding model); see `docs/explain/phase-8.md` |
| 10 | xUnit + API tests | `tests/*` (261 tests, `docs/test-results.md`) |

## 5. SOLID with real examples

| Principle | Point at |
|---|---|
| Single responsibility | `FuelEconomyCalculator` only calculates. Repositories only persist. Controllers only translate HTTP. `VehicleRecordWriter` holds the shared save steps so handlers don't repeat them |
| Open/closed | `IInsightRule` (`Domain/Insights/InsightRules.cs`): add a rule by adding a class. Handlers are discovered by reflection in `Application/DependencyInjection.cs` |
| Liskov | `CachedCostSummaryService` and `CostSummaryService` are interchangeable `ICostSummaryService`s; fake repositories replace the EF ones in 117 application tests |
| Interface segregation | Small ports: `IFileStorage`, `IJobQueue`, `INotificationPublisher`, and now `IReferenceDataEditor` separate from the read-only `IReferenceDataRepository` |
| Dependency inversion | Handlers depend on `IVehicleRepository`, never on `PistonDbContext`; `AddInfrastructure()` wires the implementations in `Program.cs` |

## 6. Questions you will likely get

1. **Why not let the AI calculate the costs?** Language models get arithmetic wrong and can't be tested. Every number
   comes from C# calculators with unit tests. The AI only words the explanation, and its answers show their sources.
2. **How do you stop owner A seeing owner B's car?** Every owner query loads by `Id AND OwnerId`. The method
   signatures force it (`GetForOwnerAsync(id, ownerId)`). Not-yours and not-found both return 404, so nothing leaks.
   An integration test proves it.
3. **What if the AI or Groq is down?** `Ai:Enabled=false` or no key gives every AI screen a fallback that shows the
   matching records and facts. Rate limits protect the free tier (20 calls per minute per user, 10 per IP on public
   passports).
4. **How does offline sync avoid duplicates?** Each offline write gets a client GUID. The server stores it in
   `ProcessedOperations` (unique) and returns the first result on any retry. A test sends the same batch twice.
5. **Why is the passport token hashed?** If the database leaked, the links would still be useless. We store only
   SHA-256, compare hashes, and the link holds the only copy of the token.
6. **How is the cache invalidated?** `ICostCacheInvalidator.Invalidate(owner, vehicle)` runs after every record write
   (in `VehicleRecordWriter`), so a summary is never stale for more than one request. A 2-minute expiry is the
   safety net.
7. **What happens to jobs if the API restarts?** Jobs are rows in `ProcessingJobs`. On start-up `JobWorker`
   re-enqueues queued and retryable ones, with a maximum of 3 attempts and backoff.
8. **What does RAG mean here?** Records and guides are split into chunks and embedded locally (MiniLM, 384
   dimensions). They are stored in pgvector and searched by cosine similarity, filtered to global guides plus the
   caller's own data. The top chunks go into the prompt with numbers like `[S1]`, and the UI shows them as chips.
9. **How does the odometer rollback flag work, and what if the owner made a typo?** A reading lower than the one
   before it in time is kept but flagged. Manual readings can be corrected or deleted; then the whole history is
   re-flagged in time order and the car's odometer becomes the highest remaining reading. Readings created by a
   fuel, service or rental record change only through that record.
10. **What can the admin do?** List users (read-only), and manage makes/models, suggested service intervals and AI
    guides. There is no admin endpoint that reads or changes an owner's records. The admin role can't edit history.
11. **What did user testing change?** See the fix log in `docs/USER_TESTING.md`.
12. **What is out of scope?** Online payments, a public rental marketplace, automatic valuation, government
    registration lookups, OBD diagnostics, AI certifying a car's condition, and multi-staff dealer accounts.

## 7. Backup plan

| If this fails | Do this |
|---|---|
| Wi-Fi at the venue | Everything runs locally on the laptop. Only Supabase (database) and Groq (AI) need internet; use a phone hotspot |
| Groq | Turn the AI off (`Ai:Enabled=false`) and show the fallback: facts and matching records still appear |
| Supabase | Show `docs/test-results.md`, Swagger, and screenshots in `docs/` |
| Phone app | Show the same screens in the Windows app (`publish/windows/Piston.Mobile.exe`) or the PWA |
| Docker | Start Docker Desktop, `docker run -d --name piston --env-file .env -p 8088:8080 piston-api`; evidence in `docs/docker/` |
