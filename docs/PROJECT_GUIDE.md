# Piston: the complete project guide

A plain-English guide to what Piston is, how it is built, and how every part of it meets the semester project
guideline (BSIT-VII-B, .NET MAUI Blazor Hybrid). Read it top to bottom once; after that, use the tables to find
things.

---

## 1. What Piston is

In Pakistan, a used car's history is scattered: WhatsApp chats, paper receipts and the seller's memory.

- **Owners** don't know what their car really costs them.
- **Buyers** can't check what the seller tells them.
- **Resellers and people who rent out cars** keep everything in notebooks.

**Piston gives every car one digital history.** Purchase, fuel, services, expenses, rentals and the sale all live in
one place. From those records Piston works out fuel economy, cost per kilometre, total cost of ownership, rental
income and profit.

When the owner sells, they can share a **Vehicle Passport**: a read-only link and QR code that shows only what they
choose. An **AI assistant** answers questions using the car's own records and always shows where the answer came
from.

### Who uses it

| User | What they do |
|---|---|
| **Owner / reseller / rental owner** (role `Owner`) | Adds cars and records, rents cars out, sells them, shares passports, asks the AI |
| **Admin** (role `Admin`) | Manages users list, car makes/models, suggested service intervals and AI guides. Cannot see or change anyone's records |
| **Buyer** (no account) | Opens a passport link, reads the shared history, asks the buyer AI questions |

![Sign-in screen](screenshots/01-login.jpg)

---

## 2. What it does (features)

1. **My cars**: add a car with photo and purchase details; change its status (owned, in preparation, for sale,
   available for rent, rented, sold).
2. **Records**: fuel fills, services (with parts and labour), expenses and odometer readings. If a reading goes
   backwards, it is saved but flagged.
3. **Timeline and costs**: everything about a car on one timeline, plus a cost summary (km/L, Rs per km, total cost).
4. **Documents**: upload invoices, registration papers and photos (stored privately in Supabase Storage).
5. **Insights and maintenance**: C# rules spot problems (repeated repairs, long gaps between services, falling fuel
   economy) and tell you which service is due by km or months.
6. **Rentals**: customers, bookings on a calendar, a booking flow (Requested → Confirmed → Checked out → Returned →
   Closed), payments, deposits and a PDF agreement.
7. **Reselling**: record the sale and see the profit for each car and for all your cars together.
8. **Vehicle Passport**: a share link + QR code showing only the sections you pick. It expires, and you can revoke it.
9. **AI assistant**: chat about your car, read an invoice into a service record, explain insights, help a buyer.
10. **Dashboard**: summary cards, charts, a filterable records table, live updates.
11. **Offline mode** (mobile app): open and read your cars without internet; changes sync when you're back online.

---

## 3. How Piston meets the assignment

### 3.1 The required stack

| Guideline asks for | Piston uses | Where |
|---|---|---|
| .NET MAUI Blazor Hybrid, C# | Mobile app for Android and Windows | `src/Piston.Mobile` |
| Razor components in a shared library | Every page and component lives once | `src/Piston.SharedUI` |
| PostgreSQL on Supabase | Supabase Postgres + pgvector extension | connection string in user-secrets only |
| EF Core (Npgsql) | EF Core with migrations | `src/Piston.Infrastructure/Persistence` |
| SQLite on the device | Offline cache + pending changes | `src/Piston.Mobile/Data/LocalStore.cs` |
| ASP.NET Core Web API in the same solution | 97 REST endpoints | `src/Piston.Api` |
| SignalR | Live dashboard, job progress, bookings | `src/Piston.Api/Hubs` |
| Semantic Kernel with RAG | Groq chat + local embeddings + pgvector | `src/Piston.Infrastructure/Ai` |
| Docker | Multi-stage Dockerfile for the API (+ PWA) | `src/Piston.Api/Dockerfile` |
| xUnit | 261 tests | `tests/` |
| Web dashboard as a PWA | Blazor WebAssembly, installable | `src/Piston.Web` |
| No other stacks, secrets out of the app | Only C#; the apps only know the API address | see section 4 |

### 3.2 The final checklist from the guideline

| Checklist item | Status in Piston |
|---|---|
| One C# solution with Domain, Application, Infrastructure, API and shared UI layers | Done: `Piston.sln`, 9 projects (section 4) |
| SOLID and Clean Architecture visible in the code | Done, and an automated test enforces the layer rule (sections 4 and 8) |
| REST API consumed by the mobile app and the web dashboard | Done: both use the same typed clients in `Piston.Client` |
| EF Core on Supabase PostgreSQL, plus local SQLite | Done |
| Cache and queue implemented and explainable | Done (section 6) |
| Authentication with roles | Done: ASP.NET Core Identity + JWT, roles `Owner` and `Admin` |
| SignalR live update | Done: the dashboard refreshes itself when a record is added anywhere |
| AI feature using Semantic Kernel and RAG | Done (section 7) |
| Dockerfile that builds and runs the API | Done, tested on this PC (`docs/explain/phase-8.md`, `docs/docker/`) |
| Automated tests passing | Done: 261 passed, 0 failed (`docs/test-results.md`) |
| App deployed, with a public link for the dashboard | **Runs on this PC only, by choice.** The Docker container serves the API and the PWA together at `http://localhost:8088`. Putting that container on any host would give the public link |
| Real-user feedback collected and acted on | Kit is ready in `docs/USER_TESTING.md` (tasks, form, fix log). The testing itself is done by the student |

### 3.3 The dashboard requirements

| Guideline asks for | Piston's dashboard |
|---|---|
| Summary cards | Cars in stock / rented / sold, spend this month vs last, rental income, profit, stock value, maintenance due |
| A filterable list or table | Records table: filter by date, car, type, category, evidence and text; sort; server-side paging |
| A chart or live indicator via SignalR | Monthly spend chart + fuel economy chart, and a "Live" chip; the page reloads its numbers when SignalR says something changed |

---

## 4. The architecture (Clean Architecture, layer by layer)

### 4.1 The big idea

Think of it as an onion. **Business rules are in the middle** and know nothing about databases, web pages or the
internet. Each outer layer may use the layers inside it, never the other way round. This is the **dependency rule**.

Why bother? Because then you can change the database, the AI provider or the UI without touching the rules, and you
can test the rules without a database.

```mermaid
flowchart TB
    subgraph Front ends
        Web[Piston.Web - PWA]
        Mobile[Piston.Mobile - MAUI app]
        SharedUI[Piston.SharedUI - all screens]
        Client[Piston.Client - typed HttpClients]
    end
    subgraph Server
        Api[Piston.Api - controllers, SignalR, Program.cs]
        Infra[Piston.Infrastructure - EF Core, Supabase, AI]
        App[Piston.Application - use cases + interfaces]
        Domain[Piston.Domain - entities + rules]
    end
    Contracts[Piston.Contracts - request/response shapes]

    Web --> SharedUI --> Client --> Contracts
    Mobile --> SharedUI
    Api --> App --> Domain
    Api --> Infra --> App
    Infra --> Domain
    Api --> Contracts
    Client -. HTTP + JSON .-> Api
    Infra -. SQL .-> DB[(Supabase Postgres + pgvector)]
```

The guideline asks for "6 layers, 1 database". Piston's layers are: **Domain, Application, Infrastructure, API,
Shared UI, and the two front ends (Web + Mobile)**. `Contracts` and `Client` are small helper projects that let the
front ends talk to the API without seeing any server code.

### 4.2 Each project, one by one

| Project | What lives here | Why here | May use |
|---|---|---|---|
| **Piston.Domain** | Entities (`Vehicle`, `FuelEntry`, `ServiceRecord`, `RentalBooking`…), value objects (`Money`, `Kilometres`), calculators (`FuelEconomyCalculator`, `CostCalculator`), insight rules | These are the business rules. They must work no matter what database or UI is used | Nothing |
| **Piston.Application** | Use cases ("handlers" like `AddFuelEntryHandler`), validators, `Result<T>`, and **interfaces (ports)** like `IVehicleRepository`, `IJobQueue`, `IAiChatService` | It decides *what* the app does, and says what it needs from the outside world without knowing *how* | Domain |
| **Piston.Infrastructure** | EF Core `PistonDbContext`, migrations, repositories, Supabase Storage, Identity + JWT, Groq via Semantic Kernel, ONNX embeddings, pgvector search, cache, job queue, PDF/QR | All the "how": talking to real databases and services. It implements the Application interfaces | Application, Domain |
| **Piston.Api** | Controllers, SignalR hub, JWT setup, error middleware, rate limits, `JobWorker`, `Program.cs`, Dockerfile | The front door. `Program.cs` is the **composition root**: the one place that connects interfaces to implementations | Application, Infrastructure, Contracts |
| **Piston.Contracts** | Plain request/response classes (DTOs) | Shared by server and clients so both agree on JSON shapes | Nothing |
| **Piston.Client** | Typed `HttpClient` services (`VehiclesApiClient`, `RecordsApiClient`…), token handler, SignalR client, offline sync | The front ends call the API only through these | Contracts |
| **Piston.SharedUI** | Every page, layout and component (MudBlazor), theme | Written once, shown by both the web and the mobile app | Client, Contracts |
| **Piston.Web** | Blazor WebAssembly host, PWA manifest, service worker | The admin/manager web dashboard, installable from the browser | SharedUI, Client, Contracts |
| **Piston.Mobile** | .NET MAUI host, SQLite `LocalStore`, secure token storage | The end-user app for Android and Windows | SharedUI, Client, Contracts |

**Secrets stay on the server.** The front ends never reference Domain, Application or Infrastructure, so they can't
even see the connection string. Only `Piston.Api` (through Infrastructure) talks to Supabase.

**The rule is enforced by tests.** `tests/Piston.ArchitectureTests` reads every `.csproj` and checks types with
NetArchTest. If someone adds a forbidden reference, `dotnet test` fails.

### 4.3 How the pieces get connected (dependency injection)

1. `Piston.Application/DependencyInjection.cs` → `AddApplication()` registers every handler and validator.
2. `Piston.Infrastructure/DependencyInjection.cs` → `AddInfrastructure()` says "when someone asks for
   `IVehicleRepository`, give them `VehicleRepository`", and so on for every interface.
3. `Piston.Api/Program.cs` calls both, then adds Swagger, JWT, SignalR, CORS, rate limits and the background worker.
4. The front ends call `AddPistonUi()` (SharedUI) and the client registration in `Piston.Client`.

### 4.4 Errors

- **Expected problems** (bad input, not found, not yours, conflict) are not exceptions. Handlers return a
  `Result<T>`; `Api/Http/ResultExtensions.cs` turns it into 400 / 403 / 404 / 409.
- **Broken business rules** throw `DomainException` → 409.
- **Anything unexpected** → `GlobalExceptionHandler` → a clean 500 "ProblemDetails" JSON.

---

## 5. One request, start to finish

**The owner adds a fuel fill on the phone.**

```mermaid
sequenceDiagram
    participant UI as FuelTab.razor (SharedUI)
    participant C as RecordsApiClient (Client)
    participant A as RecordsController (Api)
    participant H as AddFuelEntryHandler (Application)
    participant W as VehicleRecordWriter (Application)
    participant DB as Supabase Postgres

    UI->>C: AddFuelAsync(form)
    C->>A: POST /api/vehicles/{id}/fuel + JWT
    A->>H: Handle(command)
    H->>H: validate, load car by Id AND OwnerId, create FuelEntry + odometer reading
    H->>W: SaveAsync
    W->>DB: save record + audit row + IndexRecord job (one transaction)
    W->>W: clear cost cache, queue the AI indexing job, send DashboardChanged (SignalR)
    A-->>C: 201 Created
    C-->>UI: refresh the list
```

Meanwhile the dashboard open in a browser gets `DashboardChanged` over SignalR and reloads its numbers by itself.

If the phone is offline, the same call is saved in SQLite with a client GUID and sent later by `SyncService`. The
server remembers that GUID (`ProcessedOperations` table), so a retry never creates a duplicate.

---

## 6. The ten mandatory features, explained

| # | Feature | What Piston does | The real problem it solves | Main files |
|---|---|---|---|---|
| 1 | **REST API** | 97 endpoints; both apps use typed `HttpClient` services | One back end for web and phone | `Api/Controllers/*`, `Client/*ApiClient.cs`, `docs/API.md` |
| 2 | **Data access** | EF Core + Npgsql, migrations, repositories + unit of work | Handlers never touch SQL; tests swap in fakes. EF Core chosen for migrations and type-safe queries | `Infrastructure/Persistence/*` |
| 3 | **Local SQLite** | GET responses cached on the device; writes queued while offline | A mechanic's garage often has no signal; the owner can still open the car and add a record | `Mobile/Data/LocalStore.cs`, `Client/Offline/*` |
| 4 | **Cache** | Cost summary cached in memory, key `cost:{owner}:{vehicle}`, **2-minute expiry**; **cleared on every record write** | The cost summary adds up every record for a car and is shown on many screens | `Infrastructure/Caching/CachedCostSummaryService.cs` |
| 5 | **Queue** | `Channel<Guid>` + `JobWorker` (BackgroundService). Jobs are rows in `ProcessingJobs`, so a restart loses nothing; 3 attempts with backoff | Indexing for AI and reading invoices are slow; the user shouldn't wait | `Infrastructure/Jobs/ChannelJobQueue.cs`, `Api/Workers/JobWorker.cs`, `Application/Jobs/*` |
| 6 | **Authentication** | Sign-up, login, JWT, roles `Owner`/`Admin`, protected endpoints, every query filtered by owner | Owner A must never see owner B's car | `Infrastructure/Identity/*`, `Api/Auth/*`, `Client/Auth/*` |
| 7 | **Real-time** | SignalR hub sends `DashboardChanged`, job progress, booking changes, sync results to that user only | Dashboard and invoice progress update without refreshing | `Api/Hubs/*`, `Client/Realtime/NotificationService.cs` |
| 8 | **AI** | Semantic Kernel + RAG (section 7) | Answers questions from your own records, with sources | `Infrastructure/Ai/*`, `Application/Ai/*` |
| 9 | **Docker** | Multi-stage build: builds API, publishes PWA into it, downloads the embedding model | One container runs the whole system | `Api/Dockerfile`, `docs/explain/phase-8.md` |
| 10 | **Tests** | 261 xUnit tests: domain, application (with fakes), architecture, API integration on real Postgres | Proves the rules and the layer boundaries | `tests/*`, `docs/test-results.md` |

![Swagger: the REST API](screenshots/10-swagger.jpg)

---

## 7. The AI part, in plain words

**The one rule: C# decides, the AI explains.** Every number comes from tested C# code. The AI only puts it into
words, and every answer shows its sources. With the AI switched off, every screen still works.

### 7.1 What RAG means here

RAG = **R**etrieval-**A**ugmented **G**eneration: before asking the AI, find the few pieces of *your own data* that
match the question and give only those to the AI.

**Step A: filling the library (indexing)**

1. Every fuel, service and expense record is turned into one line of text by an `IndexRecord` background job.
   Uploaded invoices and admin guides (PDF, Markdown, text) are split into chunks of about 500 tokens with 50 overlap
   (`TextChunker`).
2. Each chunk is turned into **384 numbers** (an "embedding") by a small model, **MiniLM, running locally** through
   ONNX Runtime (`OnnxEmbeddingService`). Text with similar meaning gets similar numbers.
3. The numbers are stored in Postgres with **pgvector** (`KnowledgeChunks.Embedding`, HNSW index), together with the
   owner id and car id.

Editing a record replaces its chunk; deleting it removes it.

**Step B: answering a question**

1. You ask "When was my last oil change?" about your Civic.
2. The handler loads the car by **Id AND OwnerId** (not yours → 404, no AI call).
3. The question is turned into 384 numbers the same way.
4. `PgVectorSearch` finds the 6 closest chunks, **only** from your own data and the global guides. Without the model
   file, it falls back to Postgres full-text search.
5. Piston builds the prompt: the car summary, the exact cost numbers from C#, and the chunks labelled `[S1]`, `[S2]`…
6. **Semantic Kernel** sends it to **Groq** (fast, free tier, OpenAI-compatible). The model may also call C#
   functions for exact facts (`GetCostSummary`, `GetLastService`, `GetFuelStats`); this is Semantic Kernel
   "function calling".
7. The answer comes back: "Your last oil change was on 12 Sep 2026 at 78,200 km [S1]." The screen shows `S1` as a chip
   you can hover to read the original record.

### 7.2 The five AI features

| Feature | Where | What the AI does | What C# does |
|---|---|---|---|
| Vehicle chat | AI → Chat | Words the answer, cites sources | Finds sources, gives exact numbers |
| Insights | Car → Insights | Explains the findings in friendly words | Five `IInsightRule` classes find the facts |
| Maintenance planner | Car → Maintenance | Explains what's due | Due / overdue by km and months |
| Invoice reader | AI → Invoice reader | Reads the PDF/photo into a draft (background job, live progress) | Checks every number; nothing is saved until the owner confirms |
| Buyer assistant | Public passport page | Answers a buyer's questions | Only loads what the passport shares |

### 7.3 Safety

- **Privacy:** the search filter and the handlers decide what the AI can see, not the prompt.
- **Free tier:** rate limits of 20 AI calls per minute per user, 10 per IP on public passports.
- **No key / AI down:** a friendly notice plus the plain facts and matching records.

---

## 8. SOLID, with real classes

| Principle | In one line | In Piston |
|---|---|---|
| **S**ingle responsibility | One reason to change per class | `FuelEconomyCalculator` only calculates; repositories only save; controllers only translate HTTP |
| **O**pen/closed | Add behaviour by adding classes | A new insight = a new `IInsightRule` class; nothing else changes |
| **L**iskov substitution | Any implementation can replace another | `CachedCostSummaryService` and `CostSummaryService` are both `ICostSummaryService`; fakes replace EF repositories in tests |
| **I**nterface segregation | Small interfaces | `IFileStorage`, `IJobQueue`, `INotificationPublisher`, six small AI interfaces instead of one big one |
| **D**ependency inversion | Application defines, Infrastructure implements | Handlers depend on `IVehicleRepository`, never on `PistonDbContext`; wired in `Program.cs` |

---

## 9. The data

24 Piston tables plus the ASP.NET Identity tables, all on Supabase Postgres. The main ones:

| Group | Tables |
|---|---|
| Cars | `Vehicles`, `VehicleRentalSettings`, `VehicleMakes`, `VehicleModels` |
| Records | `FuelEntries`, `ServiceRecords`, `ServiceItems` (parts and labour), `Expenses`, `OdometerReadings`, `Documents` |
| Maintenance | `MaintenanceSchedules`, `ServiceIntervalTemplates` (admin suggestions) |
| Rentals | `Customers`, `RentalBookings`, `RentalPayments` |
| Sharing | `PassportShares` (only a SHA-256 hash of the link token is stored) |
| AI | `KnowledgeDocuments`, `KnowledgeChunks` (pgvector), `AiConversations`, `AiMessages` |
| System | `ProcessingJobs` (queue), `ProcessedOperations` (offline sync), `AuditEvents`, `RefreshTokens` |

The full diagram is in `docs/ERD.md`.

---

## 10. The eight phases

| Phase | What was built |
|---|---|
| **1. Skeleton** | The solution with 9 projects wired by the dependency rule; API with Swagger and health check; shared UI shown by web and mobile; architecture tests |
| **2. Domain, database, auth** | All entities and rules; `PistonDbContext` and the first migration on Supabase; repositories; Identity + JWT + roles; seeding of roles, admin and car makes |
| **3. Cars and records** | Car management with photos; fuel, service, expense and odometer records; rollback flag; documents; timeline; cost summary with cache |
| **4. Reselling, rentals, passport** | Sale and profit; customers; booking calendar and status flow; payments; PDF agreement; the shareable Vehicle Passport with QR |
| **5. Dashboard, queue, SignalR, offline** | Dashboard with cards, charts and records table; background job queue; live updates; SQLite offline mode with sync |
| **6. AI** | Semantic Kernel on Groq, local embeddings, pgvector RAG; chat, insights, maintenance, invoice reader, buyer assistant; admin AI guides |
| **7. Gaps, demo data, tests, docs** | Odometer corrections, admin area, settings page; demo account; integration tests; viva and user-testing kit |
| **8. Docker** | Image built and run on this Windows PC on port 8088, serving the API and the PWA together |
| **After v1.0** | Black-and-white Apple-style look, grouped navigation, light/dark switch shared by every screen; this guide |

Each phase has its own detailed note in `docs/explain/phase-N.md`.

---

## 11. Where does what go? (folder map)

| If you want to change… | Go to |
|---|---|
| A business rule (e.g. how km/L is calculated) | `src/Piston.Domain` |
| What happens when the user does something (a use case) | `src/Piston.Application/<Feature>/*Handlers.cs` |
| A database table or column | Entity in `Domain`, config in `Infrastructure/Persistence/Configurations`, then add a migration |
| How data is saved or loaded | `src/Piston.Infrastructure/Persistence/Repositories` |
| An API endpoint | `src/Piston.Api/Controllers` (+ a request/response class in `Piston.Contracts`) |
| How the apps call the API | `src/Piston.Client/*ApiClient.cs` |
| A screen or component | `src/Piston.SharedUI/Pages` or `Components` |
| Colours, fonts, light/dark | `src/Piston.SharedUI/Theme/PistonTheme.cs` and `wwwroot/piston.css` |
| AI prompts | `src/Piston.Application/Ai/AiPrompts.cs` |
| AI provider, embeddings, vector search | `src/Piston.Infrastructure/Ai` |
| Phone-only things (SQLite, secure storage) | `src/Piston.Mobile` |
| Web-only things (PWA, service worker) | `src/Piston.Web` |
| Tests | `tests/` (one project per layer) |

---

## 12. Running it on this PC

Everything needed (Supabase connection, Groq key, JWT key, admin and demo passwords) is in `dotnet user-secrets`
on this PC, never in git. A new PC needs its own secrets (see `README.md`).

Run each in its own terminal, from `D:\Piston`:

```powershell
dotnet run --project src/Piston.Api --launch-profile http
```

```powershell
dotnet run --project src/Piston.Web --launch-profile http
```

```powershell
dotnet run --project src/Piston.Mobile -f net10.0-windows10.0.19041.0
```

- Web dashboard: http://localhost:5090 · API docs: http://localhost:5080/swagger
- Demo login: `demo@piston.local` (password in user-secrets as `Seed:DemoPassword`)
- Tests: `dotnet test Piston.sln`
- Docker: `docker run -d --name piston --env-file .env -p 8088:8080 piston-api`, then http://localhost:8088

---

## 13. Questions you will likely be asked

1. **Why is this class in this layer?** Ask "does it know about a database, HTTP or UI?" If no → Domain or
   Application. If yes → Infrastructure, Api or SharedUI.
2. **Why doesn't the AI calculate costs?** AI gets arithmetic wrong and can't be unit-tested. C# calculates; the AI
   explains.
3. **How do you stop one owner seeing another's car?** Every query loads by `Id AND OwnerId`; not-yours returns 404.
   An integration test proves it, and the AI search uses the same filter.
4. **How is the cache kept fresh?** Every record write clears that car's cached summary; a 2-minute expiry is the
   safety net.
5. **What if the API restarts in the middle of a job?** Jobs are database rows; the worker picks them up again on
   start-up (max 3 attempts).
6. **How does offline sync avoid duplicates?** Each offline change has a GUID; the server stores it and returns the
   first result on any retry.
7. **Why EF Core and not ADO.NET?** Migrations, type-safe LINQ queries, and the repository pattern on top keeps EF
   out of the use cases.
8. **Why local embeddings?** Groq has no embeddings API; MiniLM is free, private and works offline.
9. **Why is the passport token hashed?** If the database leaked, the links would still be useless.
10. **Where is the composition root?** `src/Piston.Api/Program.cs`.

More questions and a demo script: `docs/VIVA.md`.

---

## 14. Screens

| | |
|---|---|
| ![Dashboard](screenshots/02-dashboard.jpg) Dashboard | ![Live jobs](screenshots/03-dashboard-live-jobs.jpg) Live chip and background jobs (SignalR) |
| ![My cars](screenshots/04-my-cars.jpg) My cars | ![Car detail](screenshots/05-car-detail.jpg) One car |
| ![Rentals](screenshots/06-rentals.jpg) Rentals calendar | ![AI chat](screenshots/07-ai-chat.jpg) AI chat with a cited source |
| ![Dark mode](screenshots/08-dark-mode.jpg) Dark mode | ![Swagger](screenshots/10-swagger.jpg) Swagger |
| ![Database](screenshots/09-database.png) Supabase tables and row counts | ![Docker](screenshots/11-docker.png) Docker container on this PC |
