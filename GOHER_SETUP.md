# Piston: setup guide for Goher (and Goher's coding agent)

Hi Goher. This folder is the complete **Piston** project from a USB drive. Follow this top to bottom.
If you use a coding agent (Claude Code, Copilot, Cursor…), point it at this file first: every step is written
so an agent can run it as-is in **PowerShell on Windows**.

---

## 0. For the coding agent: read this first

- **What this is:** one C# solution (`Piston.sln`), .NET 10. ASP.NET Core API + Blazor WebAssembly PWA + .NET MAUI
  app, Clean Architecture, EF Core on Supabase PostgreSQL (pgvector), SignalR, Semantic Kernel on Groq.
- **Read these before changing anything:** `README.md`, `docs/PROJECT_GUIDE.md` (plain-English tour),
  `docs/ARCHITECTURE.md` (layer rule), `docs/API.md`, `docs/explain/phase-*.md`.
- **Hard rules:**
  1. Never commit `.env`, `secrets-backup/` or any key. They are in `.gitignore`; keep it that way.
  2. Keep the dependency rule: Domain depends on nothing; Application → Domain; Infrastructure → Application,
     Domain; Api is the composition root; Client/SharedUI/Web/Mobile never reference Domain, Application or
     Infrastructure. `tests/Piston.ArchitectureTests` fails if this is broken.
  3. The apps never talk to the database. Only `Piston.Api` does.
  4. After any change run `dotnet build Piston.sln` and `dotnet test Piston.sln` (expected: 261 passed).
- **Ports:** API `5080`, Web `5090`, Docker `8088`. Use plain `http` (no dev certificate needed).
- **Do not** run `dotnet ef database update` against the shared Supabase database unless the person asks:
  the tables already exist there.

---

## 1. Put the files in place

1. Copy the whole `Piston` folder from the USB to a fast local drive, for example `D:\Piston` (a path without
   spaces is safest). Everything below assumes you are **inside that folder**.
2. Delete nothing. The folder already contains:
   - `src/`, `tests/`, `docs/`, `scripts/` – the code and documentation
   - `models/all-MiniLM-L6-v2/` – the AI embedding model (so you don't need to download it)
   - `publish/windows/` and `publish/android/` – ready-built apps (optional)
   - `.env` – **the real secrets** (database, Supabase, Groq, JWT). Treat it like a password.
   - `secrets-backup/` – everything private, see its `README.txt`:
     - `secrets.json` – the same secrets in .NET user-secrets format
     - `docker-daemon.json` – Docker engine settings with the DNS fix
     - `shots-account-password.txt` – login for the sample account `shots@piston.local`
     - `piston-api-image.tar` – the ready Docker image (skip the build: `docker load -i secrets-backup\piston-api-image.tar`)

---

## 2. Install the tools (once)

| Tool | Where | Notes |
|---|---|---|
| .NET SDK 10 (10.0.100 or newer 10.0.x) | https://dotnet.microsoft.com/download/dotnet/10.0 | `global.json` pins 10.0.100 with roll-forward |
| Visual Studio 2022 17.14+ (or 2026) | https://visualstudio.microsoft.com/ | Workloads: **ASP.NET and web development**, **.NET Multi-platform App UI (MAUI)** |
| Git | https://git-scm.com/ | optional, for history |
| Docker Desktop | https://www.docker.com/products/docker-desktop/ | optional, only for the container |
| Android Studio | https://developer.android.com/studio | optional, only for the Android emulator |

Check:

```powershell
dotnet --version
```

```powershell
dotnet workload list
```

If `maui` is missing:

```powershell
dotnet workload install maui
```

---

## 3. Load the secrets into .NET user-secrets (once)

The API reads its secrets from .NET user-secrets (ID `piston-api`). Copy the backup into place:

```powershell
New-Item -ItemType Directory -Force "$env:APPDATA\Microsoft\UserSecrets\piston-api" | Out-Null
Copy-Item .\secrets-backup\secrets.json "$env:APPDATA\Microsoft\UserSecrets\piston-api\secrets.json" -Force
```

Check the keys are there (values stay hidden):

```powershell
dotnet user-secrets list --project src/Piston.Api | ForEach-Object { ($_ -split ' = ')[0] }
```

You should see `ConnectionStrings:Default`, `Supabase:Url`, `Supabase:ServiceKey`, `Groq:ApiKey`, `Jwt:Key`,
`Seed:AdminEmail`, `Seed:AdminPassword`, `Seed:DemoData`, `Seed:DemoPassword` and more.

**If `secrets-backup` is missing**, build user-secrets from `.env` instead:

```powershell
Get-Content .env | Where-Object { $_ -match '=' } | ForEach-Object { $k, $v = $_ -split '=', 2; dotnet user-secrets set ($k -replace '__', ':') $v --project src/Piston.Api | Out-Null }
```

---

## 4. Build and test

```powershell
dotnet tool restore
```

```powershell
dotnet build Piston.sln
```

```powershell
dotnet test Piston.sln
```

Takes about 5 minutes. Expected: **261 passed, 0 failed**. The integration tests use the real Supabase database and
only create and delete `@test.piston` accounts.

---

## 5. Run it

Open **three** PowerShell windows in the project folder, one command each:

```powershell
dotnet run --project src/Piston.Api --launch-profile http
```

```powershell
dotnet run --project src/Piston.Web --launch-profile http
```

```powershell
dotnet run --project src/Piston.Mobile -f net10.0-windows10.0.19041.0
```

(The third is the Windows desktop app, optional. Or just double-click `publish\windows\Piston.Mobile.exe`.)

**Sign in:** `demo@piston.local` (3 cars with ~6 months of history) or `admin@piston.local` (admin screens).
The passwords are `Seed:DemoPassword` and `Seed:AdminPassword` in the secrets (ask the owner if you can't see them).
You can also click **Create an account** to make your own.

**Android emulator:** start an emulator in Android Studio, then:

```powershell
dotnet build src/Piston.Mobile -t:Run -f net10.0-android
```

By default it talks to the live API at `https://piston-025u.onrender.com`. To use the API on this PC instead,
set the address in the app's **Settings** to `http://10.0.2.2:5080` (emulator), or for a real phone on the same
Wi-Fi run the API with `--launch-profile lan`, allow it through Windows Firewall, and enter the laptop's address.

---

## 6. Where to see everything

| What | Where |
|---|---|
| Web dashboard (PWA) | http://localhost:5090 |
| API + try every endpoint | http://localhost:5080/swagger (log in with `POST /api/auth/login`, copy `accessToken`, click **Authorize**) |
| API alive? | http://localhost:5080/health · with database check: http://localhost:5080/health/ready |
| API info | http://localhost:5080/api/system/info |
| Live updates hub | `/hubs/notifications` (SignalR; the **Live** chip on the dashboard) |
| Database tables | https://supabase.com/dashboard → project → **Table Editor** / **SQL Editor** (needs the owner's Supabase login) |
| Uploaded files | Supabase dashboard → **Storage** → bucket `documents` |
| AI vectors | Table `KnowledgeChunks` (column `Embedding`, 384 numbers) |
| Background jobs | Dashboard → Background jobs card, or table `ProcessingJobs` |
| Server logs | The window running the API |
| Phone offline DB | `piston.db3` in the app's data folder |
| Documentation | `docs/Piston-Project-Documentation.docx` (Word) and `docs/PROJECT_GUIDE.md` |

---

## 7. Docker (optional)

Start Docker Desktop, then from the project folder:

```powershell
docker build -t piston-api -f src/Piston.Api/Dockerfile .
```

```powershell
docker run -d --name piston --env-file .env -p 8088:8080 piston-api
```

Open http://localhost:8088 (web app) and http://localhost:8088/swagger. Logs: `docker logs piston`.
Stop: `docker rm -f piston`. If the build can't reach the internet, set DNS in Docker Desktop → Settings → Docker
Engine: `"dns": ["1.1.1.1", "8.8.8.8"]` (details in `docs/explain/phase-8.md`). If port 8088 is busy, use another,
e.g. `-p 8090:8080`.

---

## 8. If something goes wrong

| Problem | Fix |
|---|---|
| `The SDK 10.0.100 was not found` | Install .NET SDK 10 |
| MAUI project fails to build | `dotnet workload install maui`, or build only API + Web: `dotnet build src/Piston.Api` and `dotnet build src/Piston.Web` |
| API stops at start-up with a database error | Secrets not loaded (step 3), or no internet (Supabase is online) |
| Port already in use | Close the other program, or change the port in `src/*/Properties/launchSettings.json` |
| AI says it is off | `Groq:ApiKey` missing, or the free Groq limit was hit; the app still works without AI |
| Search says "full-text" instead of "vector" | `models/all-MiniLM-L6-v2/` missing; run `powershell -ExecutionPolicy Bypass -File scripts/download-model.ps1` |
| Web shows "Could not reach the server" | Start the API first (window 1) |
