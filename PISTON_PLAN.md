# Piston — Implementation Plan

Piston is a vehicle ownership, reseller and rental platform for Pakistan's used-car market.
One car = one complete digital history: purchase, fuel, services, repairs, modifications,
expenses, rentals, sale and profit, plus a shareable read-only Vehicle Passport for buyers
and an AI assistant that answers from the car's own records.

This file is the single source of truth. Claude implements it phase by phase. Each phase
ends with a building solution, passing tests, a short explanation note, and a push to
https://github.com/Usman2k25/piston.

## 0. Rules for every phase (Claude must follow)

1. Architecture first. Never break the dependency rule (section 3). If a shortcut would
   break it, don't take it.
2. Build one module end-to-end (Domain → Application → Infrastructure → API → UI) before
   starting the next. No half-built modules spread across the code.
3. `dotnet build` must succeed and `dotnet test` must pass before a phase is "done".
4. Secrets never enter git: connection string, Supabase service key, Groq key, JWT signing
   key live in `dotnet user-secrets` (local) and environment variables (Docker/hosting).
   Commit only `appsettings.json` with empty placeholders.
5. Commit in small logical commits; push at the end of each phase.
6. After each phase write `docs/explain/phase-N.md`: what was built, which files, how a
   request flows through the layers, and 5–8 likely viva questions with answers. You must
   be able to explain every class.
7. Keep it simple: no MediatR, no AutoMapper, no extra stacks (no JS frameworks). Plain
   use-case handler classes, manual mapping, FluentValidation, MudBlazor for UI.
8. AI is an assistant, never the source of truth: numbers come from C# calculations, AI
   drafts need owner confirmation, the app works fully with AI switched off.

## 1. Product scope (first release)

### Users and roles
| Role | Who | Can do |
|---|---|---|
| Owner | Individual owner or reseller (one account type, reseller features always available) | Manage own vehicles, records, rentals, customers, passports, AI |
| Admin | You | Manage reference data (makes/models, knowledge documents, default service intervals), view users; cannot edit owners' history |
| Buyer (public) | Anyone with a passport link/QR | Read-only view of the fields the owner shared; ask the buyer AI assistant about that passport |
| Renter (customer) | A record the owner manages, not a login | Appears on bookings and agreements |

### Must-have features
- Auth: register, login, JWT, roles, owner-only data access enforced in the API.
- Vehicles: profile (make, model, year, variant, registration, fuel type, colour, odometer,
  photo), status (`Owned`, `InPreparation`, `ForSale`, `AvailableForRent`, `Rented`, `Sold`).
- Records: odometer readings (flag readings lower than previous), fuel entries (litres,
  price, full/partial fill), service/repair/modification records with line items (parts +
  labour), general expenses (insurance, registration, tyres, washing, parking, other).
- Documents: attach receipts/invoices/photos to any record (stored in Supabase Storage).
- Timeline: one chronological history per vehicle with evidence labels
  (`OwnerEntered`, `DocumentSupported`).
- Cost intelligence: fuel economy (km/L), fuel cost/km, total cost of ownership, overall
  cost/km, monthly spend by category.
- Reseller: purchase record (price, date, from whom), sale record (price, date, buyer),
  profit = sale price + rental income − (purchase price + all recorded costs).
- Rentals (full): customers (name, CNIC/phone stored privately, licence no., notes),
  rental settings per vehicle (daily rate, deposit, min days, terms), bookings
  (`Requested → Confirmed → CheckedOut → Returned → Closed`, or `Cancelled`), overlap
  prevention for confirmed/active bookings, availability calendar, check-out (odometer,
  fuel level, condition notes, photos) and return (odometer, fuel, damage notes, extra
  charges), auto-created odometer readings on check-out/return, rental agreement PDF,
  payments received recorded manually (cash/bank transfer, deposit/refund), rental income.
- Vehicle Passport: owner picks what to share (sections + which documents), gets a
  token link + QR code, printable PDF, expiry and revoke. Public page shows generation date
  and "owner-supplied records" notice.
- Web dashboard (PWA): summary cards, filterable records table, monthly spend chart,
  live SignalR status indicator, rental calendar.
- Mobile app: same screens via shared UI, works offline (SQLite cache + pending queue).
- AI: vehicle chat with RAG + sources, maintenance planner, cost/fuel insights, invoice
  reader (draft → owner confirms), buyer/resale assistant on a passport.

### Out of scope (say so in the viva)
Online payments, public rental marketplace, automatic valuation, government registration
lookups, OBD diagnostics, AI certifying a car's condition, multi-staff dealer accounts.

## 2. Technology choices

| Need | Choice | Why |
|---|---|---|
| Runtime | .NET 10 (LTS). Fall back to .NET 9 if the lab SDK is older | Current LTS; MAUI + Blazor supported |
| Mobile | .NET MAUI Blazor Hybrid (Android + Windows) | Required |
| Web | Blazor WebAssembly standalone PWA | Required; installable; served by the API container |
| Shared UI | Razor Class Library + MudBlazor | One set of screens for both clients; MudBlazor gives tables, filters, charts, calendar-ish date pickers in pure C# |
| API | ASP.NET Core Web API (controllers) + Swagger | Required; controllers are easy to explain |
| DB | Supabase PostgreSQL + `pgvector` | Required; vectors live in the same DB |
| Data access | EF Core + Npgsql + migrations + `Pgvector.EntityFrameworkCore` | Required; repositories behind interfaces |
| Auth | ASP.NET Core Identity (users/roles in Postgres) + JWT issued by our API | All C#, all in our DB, easy to explain; Supabase Auth not needed |
| File storage | Supabase Storage (private bucket `documents`) via REST from the API using the service key | Files out of DB rows; key stays on server |
| Local storage | SQLite (`sqlite-net-pcl`) in the MAUI app | Required offline store |
| Cache | `IMemoryCache` via a decorator | Required; simplest correct form |
| Queue | `System.Threading.Channels` + `BackgroundService` + `ProcessingJobs` table | Required; jobs survive restart, retryable |
| Real-time | SignalR hub, user-targeted messages | Required |
| AI orchestration | Microsoft Semantic Kernel (OpenAI connector pointed at Groq) | Required |
| LLM | Groq (verified 27 Nov 2026): chat + tool calling `openai/gpt-oss-120b`; invoice photos (vision) `qwen/qwen3.8-27b`; lighter fallback `openai/gpt-oss-20b`. Models are config values (`Groq:ChatModel`, `Groq:VisionModel`) | Free tier, fast |
| Embeddings | Local ONNX model `all-MiniLM-L6-v2` (384-dim) via `Microsoft.ML.OnnxRuntime` + `Microsoft.ML.Tokenizers` | Free, offline, Groq has no embeddings API |
| PDF text | `UglyToad.PdfPig` | Free PDF text extraction |
| PDF output | `QuestPDF` (Community licence) | Passport + rental agreement PDFs |
| QR | `QRCoder` | Passport QR |
| Validation | `FluentValidation` | Clean validators in Application |
| Tests | xUnit (plain asserts) + `WebApplicationFactory`; integration tests run against the main Supabase project, creating and then deleting only `@test.piston` accounts (a separate test project is optional) | Required; real Postgres in tests without needing Docker on Windows |
| Container | Dockerfile (multi-stage) for API (also serves the PWA files). Written early, built and run in Phase 8 | Required. The current Docker Desktop refuses this Windows 10 21H2 build; 4.34.3, the last release that accepts build 19044, is used instead |
| Hosting | **None (decided 4 Dec 2026).** The demo runs locally on the Windows laptop; phones reach it over Wi-Fi (`lan` profile). Supabase free project for DB/storage | Free; nothing to keep awake; the Dockerfile stays ready for any host later |

## 3. Architecture

### 3.1 Projects (one solution `Piston.sln`)

```
src/
  Piston.Domain          entities, value objects, enums, domain rules/services. No dependencies.
  Piston.Application     use cases (handlers), interfaces (ports), validators, calculators, AI orchestration logic.
  Piston.Infrastructure  EF Core DbContext/configs/migrations, repositories, Supabase storage, Groq/SK, embeddings, PDF/QR, cache decorators, job queue.
  Piston.Api             controllers, SignalR hub, JWT setup, middleware, background worker host, DI composition root, Dockerfile.
  Piston.Contracts       request/response DTOs shared by API and clients. No dependencies.
  Piston.Client          typed HttpClient API clients, auth token handler, offline abstractions (IConnectivity, ILocalStore, ISyncService). Depends on Contracts only.
  Piston.SharedUI        Razor Class Library: pages, components, layout (MudBlazor). Depends on Client + Contracts.
  Piston.Mobile          MAUI Blazor Hybrid host: SQLite store, connectivity, secure token storage, sync worker.
  Piston.Web             Blazor WASM PWA host: manifest, service worker, browser token storage.
tests/
  Piston.Domain.Tests
  Piston.Application.Tests
  Piston.Api.IntegrationTests
docs/
  ARCHITECTURE.md, ERD.md, API.md, explain/phase-N.md, USER_TESTING.md, VIVA.md
```

### 3.2 Dependency rule (arrows = "references")

```
Domain        ← nothing
Application   → Domain
Infrastructure→ Application, Domain
Api           → Application, Infrastructure, Contracts   (composition root)
Contracts     ← nothing
Client        → Contracts
SharedUI      → Client, Contracts
Mobile, Web   → SharedUI, Client, Contracts
```
Clients never reference Domain/Application/Infrastructure and never see DB credentials.
An architecture test (`NetArchTest.Rules`) enforces this rule so it can be shown in the viva.

### 3.3 Inside the Application layer

- Feature folders: `Vehicles/`, `Records/` (odometer, fuel, service, expense), `Documents/`,
  `Timeline/`, `Costs/`, `Reselling/`, `Rentals/`, `Passports/`, `Ai/`, `Sync/`, `Admin/`.
- Each use case = one handler class, e.g. `AddFuelEntryHandler : ICommandHandler<AddFuelEntryCommand, Result<FuelEntryDto>>`.
- Ports (interfaces) defined here, implemented in Infrastructure:
  `IVehicleRepository`, `IRecordRepository`, `IRentalRepository`, `IPassportRepository`,
  `IUnitOfWork`, `IFileStorage`, `ICurrentUser`, `IClock`, `ICostSummaryService`,
  `INotificationPublisher`, `IJobQueue`, `IAiChatService`, `IEmbeddingService`,
  `IVectorSearch`, `IDocumentTextExtractor`, `IPdfGenerator`, `IQrCodeGenerator`, `IAuditLog`.
- `Result<T>` pattern for expected failures (validation, not found, forbidden) mapped to
  HTTP codes in one place in the API.

### 3.4 Where SOLID is visible (point to these in the viva)

| Principle | Concrete code |
|---|---|
| S | `FuelEconomyCalculator` only calculates; `FuelEntryRepository` only persists; controllers only translate HTTP ↔ handlers |
| O | `IInsightRule` implementations (`RepeatedRepairRule`, `ServiceGapRule`, `OdometerRollbackRule`, `FuelEconomyDropRule`): add a new insight by adding a class, nothing else changes. Same for `IDocumentTextExtractor` (PDF vs image) |
| L | `CachedCostSummaryService` and `CostSummaryService` are interchangeable `ICostSummaryService`s; fake repositories replace EF ones in tests |
| I | Small ports: `IFileStorage`, `IJobQueue`, `INotificationPublisher` instead of one "IServices" |
| D | Handlers depend on `IVehicleRepository`, not `PistonDbContext`; DI wires Infrastructure in `Program.cs` via `AddInfrastructure()` |

### 3.5 A request end-to-end (example to explain)
Mobile "Add fuel" form → `FuelApiClient.AddAsync` (Client) → `POST /api/vehicles/{id}/fuel`
→ `FuelController` → `AddFuelEntryHandler` (validates, checks ownership via `ICurrentUser`,
domain rule: odometer must increase) → `IRecordRepository` (EF) → Supabase Postgres →
cache invalidated for that vehicle's cost summary → audit event → `201 Created` → UI refreshes.

## 4. Data model (PostgreSQL)

All tables have `Id uuid`, `CreatedAt`, `UpdatedAt`; owner data carries `OwnerId` (directly or via `VehicleId`).

| Table | Key columns |
|---|---|
| AspNetUsers / Roles (Identity) | + `DisplayName`, `City`, `IsReseller` |
| Vehicles | OwnerId, Make, Model, Year, Variant, RegistrationNo, FuelType, Transmission, Colour, CurrentOdometerKm, Status, PhotoKey, PurchasePrice, PurchaseDate, PurchasedFrom, SalePrice, SaleDate, SoldTo |
| VehicleRentalSettings | VehicleId (1:1), DailyRate, Deposit, MinDays, Terms, IsActive |
| OdometerReadings | VehicleId, ReadingKm, RecordedAt, Source (`Manual`, `Fuel`, `Service`, `RentalOut`, `RentalReturn`), IsFlagged |
| FuelEntries | VehicleId, Date, OdometerKm, Litres, TotalPrice, IsFullTank, Station |
| ServiceRecords | VehicleId, Date, OdometerKm, Type (`Maintenance`, `Repair`, `Modification`, `Inspection`), Category (`Engine`, `Brakes`, `Suspension`, …), Title, Description, Workshop, LabourCost |
| ServiceItems | ServiceRecordId, PartName, Brand, Quantity, UnitCost |
| Expenses | VehicleId, Date, Category, Amount, Description |
| Documents | OwnerId, VehicleId, LinkedRecordType, LinkedRecordId, FileName, ContentType, StorageKey, DocumentType, UploadedAt |
| MaintenanceSchedules | VehicleId, Category, Title, IntervalKm, IntervalMonths, IsOwnerConfirmed |
| Customers | OwnerId, FullName, Phone, Cnic, LicenceNo, Notes |
| RentalBookings | VehicleId, CustomerId, StartDate, EndDate, DailyRate, Deposit, Status, OdometerOut, OdometerIn, FuelOut, FuelIn, ConditionOut, ConditionIn, ExtraCharges, TotalAmount |
| RentalPayments | BookingId, Date, Amount, Method (`Cash`, `BankTransfer`, `Other`), Kind (`Deposit`, `Rent`, `Extra`, `Refund`), Reference |
| PassportShares | VehicleId, TokenHash, IncludedSections (jsonb), IncludedDocumentIds (jsonb), CreatedAt, ExpiresAt, RevokedAt |
| ProcessingJobs | OwnerId, Type (`InvoiceExtraction`, `IndexRecord`, `IndexKnowledgeDoc`), Status (`Queued`, `Processing`, `Completed`, `Failed`), PayloadJson, ResultJson, Error, Attempts |
| KnowledgeDocuments | Title, Scope (`Global`, `Owner`), OwnerId?, VehicleId?, Make?, Model?, SourceType (`Manual`, `Guide`, `Invoice`, `Record`) |
| KnowledgeChunks | DocumentId, OwnerId?, VehicleId?, ChunkIndex, Content, PageNumber?, Embedding `vector(384)` (HNSW cosine index) |
| AiConversations / AiMessages | OwnerId, VehicleId?, Role, Content, SourcesJson |
| ProcessedOperations | ClientOperationId (unique), OwnerId, ResultId — offline sync idempotency |
| AuditEvents | UserId, VehicleId, EntityType, EntityId, Action, CreatedAt |

Relationships: User 1→N Vehicles; Vehicle 1→N each record table; ServiceRecord 1→N
ServiceItems; Vehicle 1→N RentalBookings; Customer 1→N RentalBookings; Booking 1→N
Payments; Vehicle 1→N PassportShares; KnowledgeDocument 1→N KnowledgeChunks.
`docs/ERD.md` holds the Mermaid ER diagram (for the proposal/viva).

Calculations (C# in Domain, tested): distance = odo − previous odo; km/L = distance ÷ litres
(full-to-full fills only, skip if distance ≤ 0); fuel cost/km; total cost = fuel + services
(labour + items) + expenses; cost/km over a date range; rental income = Σ rent/extra
payments − refunds; profit = sale price + rental income − purchase price − total cost.
Booking overlap: reject if another `Confirmed/CheckedOut` booking for the vehicle has
`start < newEnd && newStart < end`.

## 5. API (summary; full list in `docs/API.md` generated from Swagger)

- `POST /api/auth/register`, `POST /api/auth/login`, `GET /api/auth/me`
- `GET|POST /api/vehicles`, `GET|PUT|DELETE /api/vehicles/{id}`, `POST /api/vehicles/{id}/sale`, `PUT /api/vehicles/{id}/status`
- `GET|POST /api/vehicles/{id}/odometer|fuel|services|expenses`, `PUT|DELETE /api/records/{type}/{recordId}`
- `GET /api/vehicles/{id}/timeline`, `GET /api/vehicles/{id}/cost-summary`, `GET /api/dashboard/summary`, `GET /api/dashboard/records?filters`
- `POST /api/documents` (multipart), `GET /api/documents/{id}/download` (signed, owner only)
- `GET|POST /api/customers`, `PUT /api/customers/{id}`
- `PUT /api/vehicles/{id}/rental-settings`, `GET /api/vehicles/{id}/availability?from&to`
- `GET|POST /api/bookings`, `POST /api/bookings/{id}/confirm|checkout|return|close|cancel`, `POST /api/bookings/{id}/payments`, `GET /api/bookings/{id}/agreement.pdf`
- `POST /api/vehicles/{id}/passports`, `GET /api/vehicles/{id}/passports`, `DELETE /api/passports/{id}`, `GET /api/vehicles/{id}/passport.pdf`
- Public: `GET /api/public/passports/{token}`, `POST /api/public/passports/{token}/ask`
- AI: `POST /api/ai/chat`, `GET /api/vehicles/{id}/insights`, `GET /api/vehicles/{id}/maintenance-plan`, `POST /api/ai/invoices` (queues job), `GET /api/jobs/{id}`, `POST /api/ai/invoices/{jobId}/confirm`
- Sync: `POST /api/sync/push` (batch of pending ops with client IDs), `GET /api/sync/pull?since=`
- Admin: `GET|POST /api/admin/knowledge`, `GET /api/admin/users`, `POST|PUT|DELETE /api/admin/makes`, `GET|POST|PUT|DELETE /api/admin/service-intervals`
- Profile: `PUT /api/auth/me`; odometer corrections: `PUT|DELETE /api/records/odometer/{id}` (manual readings only)
- SignalR hub: `/hubs/notifications` (events: `JobQueued`, `JobProcessing`, `JobCompleted`, `JobFailed`, `RecordSynced`, `BookingChanged`, `DashboardChanged`)

Every owner endpoint loads the vehicle/booking by `Id AND OwnerId = currentUser`; not
found and not-owned both return 404 (no data leak).

## 6. Phases

Each phase lists: goal, work, done-when, what you do. Order matters; don't skip ahead.

### Phase 0 — Setup (you, ~1 hour, before Claude codes)
You do these (Claude walks through each step when asked):
1. Visual Studio 2022/2026 with workloads: ASP.NET & web, .NET MAUI (includes Android SDK + emulator). Docker is left to Phase 8 (the current Docker Desktop needs a newer Windows 10 build). Git installed and signed in to GitHub (`gh auth login`).
2. Supabase: create project (region close to Pakistan, e.g. Singapore/Mumbai). Save the DB password. Copy the **Session pooler** connection string (Connect → Session pooler, port 5432; the direct connection is IPv6-only). In SQL editor run `create extension if not exists vector;`. Storage → create **private** bucket `documents`. Copy Project URL and `service_role` key.
   (Optional) a second project for tests; not needed: tests run safely against the main project.
3. Groq: create an API key at https://console.groq.com/keys.
4. Give these to Claude only through `dotnet user-secrets` commands Claude prints (never paste into committed files).
Claude checks: `dotnet --list-sdks`, `dotnet workload list`.

### Phase 1 — Solution skeleton and architecture (Day 1)
- Create `Piston.sln` with all projects from 3.1, references exactly as 3.2, `Directory.Build.props` (nullable, implicit usings, warnings as errors for new code), `.editorconfig`, `.gitignore`.
- API: Swagger, health endpoint, global exception → ProblemDetails middleware, `AddApplication()` / `AddInfrastructure()` extension methods, CORS for local dev, serves Web PWA files.
- SharedUI: MudBlazor theme (Piston brand: dark graphite + piston-orange accent), main layout, nav (Dashboard, Vehicles, Rentals, Customers, Passports, AI Assistant, Settings), placeholder pages. Mobile and Web both render it.
- Client: `PistonApiClient` base with typed clients registered via `AddPistonClient(baseUrl)`.
- Tests projects + one architecture test (dependency rule) + one trivial domain test.
- Dockerfile (multi-stage, builds API + publishes Web into `wwwroot`) and `.dockerignore` are written now and built and run in Phase 8.
- Docs: `ARCHITECTURE.md` (Mermaid layer diagram, dependency rule, SOLID table), `ERD.md` (Mermaid ER).
- Done when: solution builds, Web and Mobile (Windows) open showing the shell, Swagger loads, tests pass, pushed.

### Phase 2 — Domain, database and authentication (Day 1–2)
- Domain: all entities from section 4 with behaviour (e.g. `Vehicle.RecordSale()`, `Vehicle.ChangeStatus()`, `RentalBooking.CheckOut()/Return()` with state checks, `OdometerReading` rollback flag), value objects (`Money` in PKR, `Kilometres`), enums, calculators.
- Infrastructure: `PistonDbContext` (Identity + all tables), `IEntityTypeConfiguration` per entity, pgvector mapping, initial migration applied to Supabase, repositories + `UnitOfWork`, `CurrentUser`, `SystemClock`, `AuditLog`, seed: roles, admin user, small make/model list for Pakistan (Suzuki, Toyota, Honda, Kia, Hyundai, Changan, MG…), default maintenance intervals marked "suggested — confirm".
- Auth: Identity + JWT (access token 60 min + refresh token), `[Authorize(Roles=…)]`, ownership checks in handlers. Client: `AuthTokenHandler` (DelegatingHandler adds bearer), `ITokenStore` (SecureStorage on mobile, localStorage on web), login/register pages, auth state provider.
- Done when: register/login works from both clients against Supabase, user A cannot read user B's data (integration test), migration visible in Supabase, pushed.

### Phase 3 — Vehicles, records, documents, timeline, costs (Day 2–3)
- Vehicle CRUD + photo, odometer, fuel, service (with items), expenses: handlers, validators, controllers, SharedUI pages (vehicle list cards, vehicle detail with tabs: Overview, Timeline, Fuel, Service, Expenses, Documents).
- Documents: upload to Supabase Storage via `SupabaseFileStorage : IFileStorage`, short-lived signed download URL, attach to any record.
- Timeline: merged chronological feed with evidence labels and icons.
- Costs: `CostSummaryService` + `CachedCostSummaryService` decorator (key `cost:{ownerId}:{vehicleId}`, 2 min expiry, invalidated by every record write through `ICostCacheInvalidator`). Cost summary card + monthly spend.
- Done when: a full Civic history can be entered on mobile and seen on web with correct km/L and cost/km (unit tests for every formula and edge case: zero distance, partial fill, rollback), pushed.

### Phase 4 — Reselling, rentals, passport (Day 3–4)
- Reselling: purchase/sale forms, status changes, profit card per vehicle and portfolio (total invested, sold, profit, stock value at cost).
- Rentals: customers CRUD, rental settings, booking workflow with state machine + overlap rule, check-out/return (auto odometer readings, photos as documents), extra charges, payments ledger, balance due, agreement PDF (QuestPDF), rental calendar view (month grid in MudBlazor), rental income in analytics. `BookingChanged` SignalR event wired later in Phase 5.
- Passport: create share (choose sections/documents, expiry), random 32-byte token (only SHA-256 hash stored), QR (QRCoder) pointing to `https://<web>/p/{token}`, public read-only page + PDF, revoke/expire checks, audit events.
- Done when: booking overlap rejected (test), revoked token returns 404 (test), profit matches hand calculation (test), QR opens public page on a phone, pushed.

### Phase 5 — Dashboard, queue, SignalR, offline sync (Day 4–5)
- Dashboard (web, also on mobile): cards (vehicles, in stock / rented / sold, total spend this month, rental income, profit, upcoming maintenance), filterable/sortable records table (date range, vehicle, type, category, evidence), monthly spend chart by category, fuel economy chart, live status chip.
- Queue: `ChannelJobQueue : IJobQueue` + `JobWorker : BackgroundService`; jobs persisted in `ProcessingJobs`, re-enqueued on startup, max 3 attempts with backoff. Phase 5 uses it for `IndexRecord` jobs (prepares Phase 6) and a demo-able invoice job stub.
- SignalR: `NotificationsHub` (JWT via `access_token` query for WebSockets), `SignalRNotificationPublisher : INotificationPublisher` sending to `Clients.User(ownerId)`. Client `NotificationService` in Client project; dashboard chip shows Queued → Processing → Completed/Failed; `DashboardChanged` refreshes cards live when the phone adds a record.
- Offline (mobile): SQLite `LocalStore` caches vehicles, recent records, dashboard summary; when offline the app reads cache and writes go to `PendingOperations` with a client GUID; `SyncService` pushes when connectivity returns (`Connectivity.ConnectivityChanged`), API dedupes via `ProcessedOperations`, conflicts (record changed on server since) shown to user. Web: online-only, PWA caches the app shell.
- Done when: adding fuel on the phone updates the web dashboard live; airplane-mode entry syncs exactly once (integration test for idempotency); all 10 mandatory features exist at least in simple form (guideline: by Day 11 → for us by Day 5), pushed.

### Phase 6 — AI with Semantic Kernel + RAG on Groq (Day 5–6)
- Infrastructure/AI: SK `Kernel` with OpenAI chat connector (`endpoint https://api.groq.com/openai/v1`, model from config) → `GroqChatService : IAiChatService`. `OnnxEmbeddingService : IEmbeddingService` (MiniLM, model file downloaded by a script into `models/`, copied into Docker image). `PgVectorSearch : IVectorSearch` (cosine top-k with filters: `Scope=Global` OR `OwnerId=current` [and `VehicleId`]).
- Indexing: `IndexRecord` jobs turn each service/expense/fuel record into a short text chunk ("12 Sep 2026, 78,200 km, Engine oil + oil filter replaced at ABC Motors, Rs 8,500") with owner/vehicle IDs; admin uploads global knowledge PDFs (maintenance basics, used-car inspection checklist, Pakistan transfer-documents checklist — written in `docs/knowledge/` by Claude from general knowledge, clearly labelled) → chunked (~500 tokens, overlap 50) → embedded.
- Features (one AI subsystem, different prompts):
  1. **Vehicle chat** (`/ai` page): retrieve top chunks for the question + always attach the vehicle summary and `ICostSummaryService` numbers; SK prompt says "answer only from context, say when not found, cite sources"; SK plugin `VehicleDataPlugin` (C# functions: `GetCostSummary`, `GetLastService(category)`, `GetFuelStats(range)`) for exact numbers; answer shows source chips (record/doc). Conversation saved.
  2. **Insights**: `IInsightRule` set (repeated repairs, service gap > 6 months, odometer rollback, fuel economy drop > 15%, cost increase month-on-month) computes facts in C#; AI turns facts into a short readable explanation. Works without AI (shows raw facts).
  3. **Maintenance planner**: `MaintenanceSchedules` (owner-confirmed intervals) + last matching service → due/overdue list by km and months (pure C#); AI explains and is never the source of the interval.
  4. **Invoice reader**: upload → `InvoiceExtraction` job → PdfPig text (PDF) or Groq vision model (photo) → JSON schema extraction → C# validation → draft shown for review → owner edits/confirms → real service + expense records created. SignalR shows progress.
  5. **Buyer / resale assistant**: on the public passport page a buyer can ask questions answered only from that passport's shared data + global inspection knowledge (never private data); owner side gets "resale readiness" (missing invoices, gaps, summary for listing).
- Resilience: AI off/no key/rate-limited → friendly message, app still fully works. Rate-limit per user (ASP.NET rate limiter) to protect the free tier.
- Done when: viva demos work — ask last oil change (cites record), ask what a radiator does (cites knowledge doc), combined question, buyer analysis of a passport, invoice → draft → confirm; tests use a fake `IAiChatService`, pushed.

### Phase 7 — Tests, builds, real users, viva prep (Day 6–7) — done 4 Dec 2026 (`docs/explain/phase-7.md`)
Hosting on Render was dropped: the demo runs locally. Gaps left from earlier phases were closed first: odometer
edit/delete with re-flagging, admin users + reference data, the Settings page. 261 tests pass (`docs/test-results.md`).
- Tests: finish domain tests (calculations, booking rules, odometer, passport expiry), application tests with fakes (ownership, validation, cache invalidation, AI draft not saved before confirm), API integration tests against Supabase (auth, 404 on other user's vehicle, fuel POST valid/invalid, revoke, sync idempotency, overlap). `dotnet test` all green; screenshot of the run in `docs/`.
- Builds (no hosting): Android APK (`dotnet publish -f net10.0-android -c Release`) for testers, unpackaged Windows build for the demo laptop, `lan` launch profile + mobile "API server address" setting so a phone on the same Wi-Fi reaches the laptop.
- Demo data: seed script creating a realistic demo account (3 cars: one sold with profit, one rented with bookings, one in preparation; 6 months of records).
- Real users: 5 testers (car owners/resellers), task list from the guideline, feedback form in `docs/USER_TESTING.md` (task, time, confusion, bug), fix log.
- `docs/VIVA.md`: 2-minute pitch, architecture walk-through script, where each of the 10 mandatory features lives (file paths), SOLID evidence, Q&A list, backup plan (local API on Windows + Docker + screenshots).
- Done when: everything except Docker is ticked, pushed.

### Phase 8 — Docker on Windows (the very end) — done 4 Dec 2026 (`docs/explain/phase-8.md`)
The container ran on this PC: Swagger, PWA, database, AI model and both PDFs checked. Two fixes were needed: public DNS
in Docker's `daemon.json`, and host port 8088 because Steam already listens on 8080.

The current Docker Desktop needs Windows 10 22H2 (build 19045); this PC is 21H2 (19044). Docker Desktop **4.34.3**
is the last release whose installer accepts 19044, so it is used with the WSL 2 backend.
1. Turn on WSL 2 (`wsl --install --no-distribution`), install Docker Desktop 4.34.3, restart Windows.
2. Create a `.env` file in the repository root (git-ignored, deleted after use) with the user-secrets as environment
   variables: `ConnectionStrings__Default`, `Supabase__Url`, `Supabase__ServiceKey`, `Groq__ApiKey`, `Jwt__Key`.
3. Build and run:
   `docker build -t piston-api -f src/Piston.Api/Dockerfile .`
   `docker run --env-file .env -p 8088:8080 piston-api`
   Open `http://localhost:8088/swagger` and `http://localhost:8088` (PWA).
4. Fix anything that fails (QuestPDF fonts in the Linux image, the ONNX model download).
5. Output of `docker build`, `docker ps` and screenshots of the running app go into `docs/` for the viva.
- Done when: the container serves Swagger + PWA + a PDF, checklist in section 7 fully ticked, pushed, tagged `v1.0`.

## 7. Mandatory feature checklist (where each lives)

| # | Feature | Where |
|---|---|---|
| 1 | REST APIs + typed HttpClient | `Piston.Api/Controllers`, `Piston.Client/*ApiClient.cs` |
| 2 | EF Core + migrations behind repositories | `Piston.Infrastructure/Persistence`, `Repositories` |
| 3 | Local SQLite | `Piston.Mobile/Data/LocalStore.cs`, `Piston.Client/Offline/SyncService.cs` |
| 4 | Cache (expiry + invalidation) | `Infrastructure/Caching/CachedCostSummaryService.cs` |
| 5 | Queue | `Infrastructure/Jobs/ChannelJobQueue.cs`, `Api/Workers/JobWorker.cs` |
| 6 | Auth (signup, login, roles, JWT) | `Infrastructure/Identity`, `Api/Auth` |
| 7 | SignalR | `Api/Hubs/NotificationsHub.cs`, `Client/Realtime/NotificationService.cs` |
| 8 | Semantic Kernel + RAG | `Infrastructure/Ai`, `Application/Ai` |
| 9 | Docker | `Piston.Api/Dockerfile` (Phase 8, `docs/explain/phase-8.md`) |
| 10 | xUnit + API tests | `tests/` |

## 8. Risks and fallbacks

| Risk | Fallback |
|---|---|
| Supabase connection/IPv6 issues | Use Session pooler string; else try the Transaction pooler (port 6543, `No Reset On Close=true;Max Auto Prepare=0`) |
| Current Docker Desktop refuses Windows 10 21H2 | Install Docker Desktop 4.34.3 (last release for build 19044) on WSL 2; if that fails too, the Dockerfile stays as written and integration tests still run against Supabase (no Docker needed) |
| MAUI Android build problems | Demo on Windows MAUI target; APK later |
| Groq rate limits / model removed | Model names in config; per-user rate limit; fake AI mode shows rule-based facts |
| ONNX embedding setup issues | Fall back to PostgreSQL full-text search for retrieval (documented limitation) |
| Time runs out | Cut order: quotation compare (not planned) → buyer AI → invoice photo (keep PDF) → rental calendar view. Never cut architecture or the 10 mandatory features |

## 9. How to run

Requirements: .NET SDK 10 (`global.json`), workloads `maui-windows` + `android`. Run every command
from the repository root. Local development uses plain HTTP on localhost, so no dev certificate is needed.

**Secrets** (stored under user-secrets ID `piston-api`, never in git):
```
dotnet user-secrets list --project src/Piston.Api
dotnet user-secrets set "ConnectionStrings:Default" "<Supabase session pooler string>" --project src/Piston.Api
dotnet user-secrets set "Supabase:Url" "<https://xxxx.supabase.co>" --project src/Piston.Api
dotnet user-secrets set "Supabase:ServiceKey" "<service_role key>" --project src/Piston.Api
dotnet user-secrets set "Groq:ApiKey" "<groq key>" --project src/Piston.Api
dotnet user-secrets set "Jwt:Key" "<random string, 32+ chars>" --project src/Piston.Api
dotnet user-secrets set "Seed:AdminEmail" "admin@piston.local" --project src/Piston.Api
dotnet user-secrets set "Seed:AdminPassword" "<admin password>" --project src/Piston.Api
```
Integration tests use the API's own connection string (the main database) with no extra setup.
There they never empty anything: they only create accounts ending in `@test.piston` and delete them
before and after the run. To use a separate, disposable database instead (emptied before each run):
```
dotnet user-secrets set "ConnectionStrings:Test" "<other session pooler string>" --project tests/Piston.Api.IntegrationTests
```

**Build and test**
```
dotnet build Piston.sln
dotnet test Piston.sln
```

**Run** (each in its own terminal)
```
dotnet run --project src/Piston.Api --launch-profile http          # http://localhost:5080/swagger
dotnet run --project src/Piston.Web --launch-profile http          # http://localhost:5090
dotnet run --project src/Piston.Mobile -f net10.0-windows10.0.19041.0   # Windows app
```
Android: start an emulator from Android Studio, then
`dotnet build src/Piston.Mobile -t:Run -f net10.0-android` (the emulator reaches the API at `http://10.0.2.2:5080`).

**Serve the PWA from the API** (what the Docker image does):
```
dotnet publish src/Piston.Web -c Release -o publish/web
Copy-Item publish/web/wwwroot/* src/Piston.Api/wwwroot -Recurse -Force
dotnet run --project src/Piston.Api --launch-profile http          # http://localhost:5080 = PWA
```
Afterwards empty `src/Piston.Api/wwwroot` again (keep `.gitkeep`) and rebuild the API; its
contents are git-ignored.

**Passport links and QR codes** point to `App:PublicWebUrl` + `/p/{token}`. In development the
launch profiles set it to the Web app (`http://localhost:5090`). When the API serves the PWA (Docker,
or the `lan` profile) leave it empty: the API then uses its own address. To open a QR code on a phone, the
link must be reachable from the phone: serve the PWA from the API and run it with the `lan` profile.

**AI (Phase 6).** With `Groq:ApiKey` set, the assistant uses Groq through Semantic Kernel; without it (or with
`Ai:Enabled=false`) every AI screen still works and shows the facts and matching records instead. For meaning-based
search, download the local embedding model once (about 90 MB, git-ignored; the Docker build fetches it itself):
```
powershell -ExecutionPolicy Bypass -File scripts/download-model.ps1
```
Without the model, search falls back to PostgreSQL full-text search (the AI page shows "Search: keyword"). Records
entered before the model was installed are re-indexed with the refresh button on the AI page. Global guides: sign in
as the admin, open **AI knowledge** and upload the three files in `docs/knowledge/`. AI calls are limited to 20 per
user per minute (`RateLimits:AiPerUserPerMinute`) and 10 per IP for the public passport assistant.

**Database migrations** (`dotnet-ef` is a local tool: run `dotnet tool restore` once):
```
dotnet ef migrations add <Name> --project src/Piston.Infrastructure --startup-project src/Piston.Api --output-dir Persistence/Migrations
dotnet ef database update --project src/Piston.Infrastructure --startup-project src/Piston.Api
```
On start-up the API seeds roles, the admin login and reference data (and the demo account with
`Seed:DemoData=true` + `Seed:DemoPassword`; see README). Set `Database__ApplyMigrationsOnStartup=true`
(e.g. in the Docker `.env`) to also apply migrations on start-up.

**Docker (Phase 8)**: see README "Docker" and `docs/explain/phase-8.md` (host port 8088).
