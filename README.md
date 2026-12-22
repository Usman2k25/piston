# Piston

Vehicle ownership, reselling and rental platform for Pakistan's used-car market. One car = one digital history
(purchase, fuel, services, expenses, rentals, sale and profit), a shareable read-only **Vehicle Passport** for
buyers, and an AI assistant that answers from the car's own records with sources.

- **API:** ASP.NET Core (.NET 10) with EF Core, Supabase Postgres + pgvector, SignalR and a background job queue
- **Web:** Blazor WebAssembly PWA
- **Mobile:** .NET MAUI Blazor Hybrid (Android + Windows), with offline mode on SQLite
- **AI:** Semantic Kernel on Groq, local MiniLM embeddings

`PISTON_PLAN.md` is the plan. `docs/` holds the architecture, ERD, API list, per-phase explanations, test results,
user-testing kit and viva guide.

## Requirements

- Windows 10/11 with the .NET SDK 10 (`global.json`) and Visual Studio with the ASP.NET and .NET MAUI workloads.
- Android emulator or phone, for the Android app.
- A Supabase project (session pooler connection string, private bucket `documents`, `vector` extension) and a Groq
  API key.

## Secrets (never in git)

Stored with `dotnet user-secrets` under the ID `piston-api`:

```powershell
dotnet user-secrets set "ConnectionStrings:Default" "<Supabase session pooler string>" --project src/Piston.Api
dotnet user-secrets set "Supabase:Url" "https://<project>.supabase.co" --project src/Piston.Api
dotnet user-secrets set "Supabase:ServiceKey" "<service_role key>" --project src/Piston.Api
dotnet user-secrets set "Groq:ApiKey" "<groq key>" --project src/Piston.Api
dotnet user-secrets set "Jwt:Key" "<random string, 32+ characters>" --project src/Piston.Api
dotnet user-secrets set "Seed:AdminEmail" "admin@piston.local" --project src/Piston.Api
dotnet user-secrets set "Seed:AdminPassword" "<admin password>" --project src/Piston.Api
```

Optional demo account (3 cars, about 6 months of history, created once on start-up):

```powershell
dotnet user-secrets set "Seed:DemoData" "true" --project src/Piston.Api
dotnet user-secrets set "Seed:DemoPassword" "<demo password>" --project src/Piston.Api
```

Sign in as `demo@piston.local` with that password.

## Build and test

```powershell
dotnet build Piston.sln
```

```powershell
dotnet test Piston.sln
```

The integration tests use the API's database and only create and delete `@test.piston` accounts. Last full run:
261 passed, 0 failed (`docs/test-results.md`).

## Run

Quickest: double-click `Start-Piston.bat` (starts the API and the web app and opens the browser). The API also reads
the git-ignored `.env` file automatically, so user-secrets are optional.

Or run each command in its own terminal, from the repository root.

```powershell
dotnet run --project src/Piston.Api --launch-profile http
```

```powershell
dotnet run --project src/Piston.Web --launch-profile http
```

```powershell
dotnet run --project src/Piston.Mobile -f net10.0-windows10.0.19041.0
```

- API and Swagger: http://localhost:5080/swagger
- Web PWA: http://localhost:5090
- The third command runs the Windows app.

**Mobile app API address:** by default the app uses the live API at https://piston-025u.onrender.com, so it
works on any network. A phone that saved another address keeps it until you reset it in **Settings → API server
address**, then restart the app.

**Android emulator against the local API:** start one from Android Studio, then run
`dotnet build src/Piston.Mobile -t:Run -f net10.0-android`. In the app's Settings, set the API address to
`http://10.0.2.2:5080`, then restart the app.

**A real phone against the local API (same Wi-Fi):**
1. Run the API with `--launch-profile lan` and allow it through Windows Firewall.
2. Find the laptop's IPv4 address with `ipconfig`.
3. In the app, open **Settings → API server address**, enter `http://<that address>:5080`, then restart the app.

**Release builds** (output in the git-ignored `publish/` folder):

```powershell
dotnet publish src/Piston.Mobile -f net10.0-android -c Release -o publish/android
```

```powershell
dotnet publish src/Piston.Mobile -f net10.0-windows10.0.19041.0 -c Release -o publish/windows
```

**Serve the PWA from the API** (the same thing the Docker image does):

```powershell
dotnet publish src/Piston.Web -c Release -o publish/web
```

```powershell
Copy-Item publish/web/wwwroot/* src/Piston.Api/wwwroot -Recurse -Force
```

Afterwards empty `src/Piston.Api/wwwroot` again, keeping `.gitkeep`.

## AI

- With `Groq:ApiKey` set, the assistant uses Groq through Semantic Kernel.
- Without a key, or with `Ai:Enabled=false`, every AI screen still works and shows facts and matching records.
- Meaning-based search needs the local embedding model (about 90 MB, git-ignored). Without it, search falls back to
  Postgres full-text search.

  ```powershell
  powershell -ExecutionPolicy Bypass -File scripts/download-model.ps1
  ```

- Global guides: sign in as the admin, open **AI knowledge**, and upload the three files in `docs/knowledge/`.

## Docker

Works on this PC with Docker Desktop 4.34.3 (the last release for Windows 10 21H2). Put the secrets in a
git-ignored `.env` (`Jwt__Key=...`, `ConnectionStrings__Default=...`, ...), then:

```powershell
docker build -t piston-api -f src/Piston.Api/Dockerfile .
```

```powershell
docker run -d --name piston --env-file .env -p 8088:8080 piston-api
```

Open http://localhost:8088 (PWA) and http://localhost:8088/swagger. Port 8088, because Steam uses 8080 on this PC.
Details, evidence and the DNS fix: `docs/explain/phase-8.md`.

## Deploy (Render, free)

`render.yaml` is a Render Blueprint: one free Docker web service (Singapore, the closest region to the Supabase
database in Tokyo) built from `src/Piston.Api/Dockerfile`. It serves the API, Swagger and the PWA on one URL.
The database and file storage stay on Supabase.

1. Sign in at https://render.com with GitHub.
2. **New → Blueprint**, pick this repository, and fill in each secret it asks for with the same value as in `.env`.
3. **Apply.** The first build takes about 10 minutes. The site is `https://piston-XXXX.onrender.com`
   (`/swagger` for the API, `/health` for a quick check).

Every push to `main` redeploys. QR-code links use Render's `RENDER_EXTERNAL_URL` automatically.
Free plan: 512 MB RAM (Piston uses about 300 MB with the AI model loaded) and the service sleeps after
15 minutes without visits, so the first request after that takes about a minute. Open the site a few minutes
before a demo.

## Docs

| File | What |
|---|---|
| `docs/Piston-Project-Documentation.docx` | **The Word document.** Full project documentation with diagrams, exact run commands and where to find everything |
| `docs/PROJECT_GUIDE.md` | **Start here.** The whole project in plain English, mapped to the assignment, with screenshots |
| `docs/ARCHITECTURE.md` | Layers, dependency rule, SOLID, request flow |
| `docs/ERD.md` | Database diagram |
| `docs/API.md` | Every endpoint (regenerate with `scripts/generate-api-docs.ps1` while the API runs) |
| `docs/explain/phase-*.md` | What each phase built and likely viva questions |
| `docs/test-results.md` | Latest full test run |
| `docs/USER_TESTING.md` | Tasks, feedback form and fix log for the five testers |
| `docs/VIVA.md` | Pitch, demo script, feature map, Q&A, backup plan |

## Test accounts (mock data)

With `Seed__DemoData=true` the API creates a mock workshop on first start (14 Pakistani cars with photos, service history, invoices, manuals, rentals, payments):

| Role | Email | Password |
|---|---|---|
| Mechanic / owner | `usman@gmail.com` | `111111` |
| Customer | `ali.hassan@gmail.com`, `fatima.noor@gmail.com`, `hamza.sheikh@gmail.com`, `ayesha.malik@gmail.com`, `bilal.ahmed@gmail.com` | `111111` |

Customer flow: **Rent a car** → pick dates → request → the mechanic approves on the Dashboard → customer pays (mock gateway: card `4242 4242 4242 4242` approves, `4000 0000 0000 0002` is declined; JazzCash/Easypaisa accept any valid `03xx-xxxxxxx` and a 4-5 digit PIN) → receipt PDF.
To rebuild the mock data set `Seed__ResetMock=true` for one start.
