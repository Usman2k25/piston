# Phase 1 — Solution skeleton and architecture

## What was built

An empty but correct skeleton that every later phase plugs into:

- **One solution, nine projects** (`Piston.sln`), wired exactly by the dependency rule.
- **A running API** with Swagger, a health check, ProblemDetails error handling, CORS for the
  local Web app, and the ability to serve the published PWA from the same URL.
- **One shared UI** (MudBlazor; first graphite + orange, restyled to black and white after v1.0) rendered by both the Web PWA and the
  MAUI app: app bar, navigation drawer, Dashboard, and placeholder pages for every section.
- **A typed API client** used by both front ends.
- **Four test projects** (26 tests), including tests that fail if anyone breaks the dependency rule.
- **A Dockerfile** (written now, built and run in Phase 8) and the architecture + ERD docs.

No database, entities or login yet; those are Phase 2.

## Files worth knowing

| File | Why it matters |
|---|---|
| `Directory.Build.props` | Settings for every project: nullable on, implicit usings, **warnings are errors** |
| `global.json` | Pins the .NET 10 SDK so every machine builds the same way |
| `src/Piston.Domain/Common/Entity.cs` | Base class for all entities: `Id` (UUID v7), `CreatedAt`, `UpdatedAt` |
| `src/Piston.Application/Common/Result.cs`, `Error.cs` | The `Result<T>` pattern: expected failures are values, not exceptions |
| `src/Piston.Application/DependencyInjection.cs` | `AddApplication()`: registers validators (handlers from Phase 3) |
| `src/Piston.Infrastructure/DependencyInjection.cs` | `AddInfrastructure()`: binds `Supabase` and `Groq` options (DB etc. from Phase 2) |
| `src/Piston.Api/Program.cs` | Composition root: wires all layers, Swagger, health, errors, CORS, static PWA |
| `src/Piston.Api/Middleware/GlobalExceptionHandler.cs` | Any unhandled exception becomes a 500 ProblemDetails, no stack trace in production |
| `src/Piston.Api/Http/ResultExtensions.cs` | The **one place** that maps `ErrorType` to 400/403/404/409 |
| `src/Piston.Api/Controllers/SystemController.cs` | `GET /api/system/info`, the first real endpoint |
| `src/Piston.Contracts/System/ApiInfoResponse.cs` | DTO shared by API and clients |
| `src/Piston.Client/PistonApiClient.cs` | Base for all typed clients; turns ProblemDetails into `ApiException` |
| `src/Piston.Client/ServiceCollectionExtensions.cs` | `AddPistonClient(baseUrl)` registers every typed client |
| `src/Piston.SharedUI/Routes.razor` | The single router used by both hosts |
| `src/Piston.SharedUI/Layout/MainLayout.razor`, `NavMenu.razor` | App shell: app bar, drawer, theme toggle |
| `src/Piston.SharedUI/Theme/PistonTheme.cs` | Brand colours (dark graphite + `#F26B1D` orange) |
| `src/Piston.SharedUI/Components/ApiStatusChip.razor` | "API online/offline" chip (becomes the SignalR chip in Phase 5) |
| `src/Piston.Web/Program.cs` | PWA host: picks the API URL, calls `AddPistonUi()` + `AddPistonClient()` |
| `src/Piston.Mobile/MauiProgram.cs`, `MainPage.xaml` | MAUI host: same two calls, `BlazorWebView` shows SharedUI `Routes` |
| `tests/Piston.ArchitectureTests/*` | Project-level and type-level dependency-rule tests |
| `src/Piston.Api/Dockerfile` | Multi-stage image: publishes Web into the API's `wwwroot` |

## How a request flows (Phase 1)

```
Dashboard.razor (SharedUI)
  -> SystemApiClient.GetInfoAsync()          (Client, typed HttpClient)
  -> GET http://localhost:5080/api/system/info
  -> SystemController.GetInfo()              (Api)
  -> ApiInfoResponse                         (Contracts, serialised to JSON)
  <- 200 OK, the card shows name/version/environment/server time
```

The same component works in the browser (WebAssembly) and in the MAUI app (native WebView),
because both hosts register the same services; only the base URL differs.

If the API is down, `PistonApiClient` throws `HttpRequestException` / `ApiException`, and the
page shows a red "Could not reach the API" alert instead of crashing.

## Decisions taken in this phase

- **The API does not reference the Web project.** The Dockerfile copies the published PWA into the
  API's `wwwroot` instead, so the dependency rule stays clean.
- **Unknown `/api/*` paths return a JSON 404**; every other unknown path returns `index.html` so
  PWA routes like `/vehicles/123` survive a page refresh.
- **Local development uses plain HTTP on localhost** (ports 5080/5090). The .NET dev certificate is
  not trusted on this PC, and the Android emulator would need extra setup for it. Production runs
  on HTTPS wherever it is hosted (the project is demoed locally; see Phase 7).
- **Package versions live in each `.csproj`** (no central package file). It is simpler, and MAUI's
  `$(MauiVersion)` doesn't fit central versioning cleanly.
- **A fourth test project, `Piston.ArchitectureTests`,** keeps the rule checks separate and easy to
  show.

## Likely viva questions

1. **Why split the solution into so many projects?**
   Each project is a layer with one job, and the compiler enforces who may use whom. Domain rules
   can't accidentally depend on EF Core or HTTP, and the UI can never read the database directly.

2. **What is the dependency rule and how do you prove it holds?**
   Dependencies point inward: Domain depends on nothing, Application on Domain, Infrastructure on
   Application, and the API is the composition root. `ProjectReferenceTests` reads every `.csproj`
   and `LayerDependencyTests` (NetArchTest) checks types. Adding a forbidden reference makes
   `dotnet test` fail.

3. **What is a composition root?**
   The single place where interfaces are matched to implementations: `Program.cs` in the API.
   It calls `AddApplication()` and `AddInfrastructure()`, so other layers never `new` up their
   dependencies.

4. **Why `Result<T>` instead of throwing exceptions?**
   Validation errors, "not found" and "forbidden" are normal outcomes, not crashes. Returning them
   as values makes them visible in method signatures, and `ResultExtensions` maps them to HTTP codes
   in one place. Exceptions are kept for real failures and handled by `GlobalExceptionHandler`.

5. **How do the web app and the mobile app share screens?**
   Every page and component lives in the `Piston.SharedUI` Razor Class Library. The Web host renders
   it in the browser through WebAssembly; the MAUI host renders it in a native `BlazorWebView`. Both
   call `AddPistonUi()` and `AddPistonClient(url)`, with only the API URL differing.

6. **Why does the API serve the PWA?**
   One container, one URL, one HTTPS certificate when hosted, and no CORS in production because the
   PWA and API share an origin. During development the Web app runs separately and CORS allows it.

7. **What happens when the API throws an unexpected exception?**
   `GlobalExceptionHandler` logs it and returns an RFC 7807 ProblemDetails 500 with a trace id. The
   message is shown only in Development, so internals never leak in production.

8. **Why UUID v7 for ids?**
   Ids can be created in C# before saving (handy for offline sync), are unguessable, and are time
   ordered, so inserts go to the end of the index instead of random pages.
