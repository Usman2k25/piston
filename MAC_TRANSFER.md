# Moving Piston to the MacBook (M2 Air)

Written 4 Dec 2026 on the Windows PC, at commit `660fe7a` (Phases 0–6 done and pushed).
From here on all work happens on the Mac: first make everything run there, then close the gaps from
Phases 1–6 (section 5), then Phase 7, then Phase 8 (Docker). `PISTON_PLAN.md` stays the single source of
truth; this file only adds what changes because of the move.

**For Claude on the Mac:** read this file, then `PISTON_PLAN.md`, then `docs/explain/phase-1..6.md`.
Nothing from the Windows Claude's memory carries over; everything you need is in these files.

---

## 1. Will it run on an M2 Air? Yes

| Part | On the Mac | Notes |
|---|---|---|
| API (`Piston.Api`) | `dotnet run` | .NET 10 is native on Apple Silicon |
| Web PWA (`Piston.Web`) | `dotnet run`, open in Chrome/Safari | |
| Database / file storage | Supabase (cloud) | Nothing local; same project as on Windows |
| AI (Groq + MiniLM embeddings) | Works | ONNX Runtime ships native `osx-arm64` and `linux-arm64` libraries |
| PDFs (QuestPDF) | Works | Native `osx-arm64` / `linux-arm64`; check fonts in Docker (section 6) |
| Tests | `dotnet test` | Integration tests use Supabase, no Docker needed |
| Docker image | Docker Desktop (Apple Silicon) | Builds a native arm64 image; Render builds its own amd64 image |
| Mobile app (MAUI) | **Android emulator** (works now) and **Mac Catalyst** (a native Mac window; needs task G1) | The Windows target cannot build on a Mac; it is skipped automatically |

Space and memory: Xcode ~15 GB, Android Studio + SDK + emulator image ~15 GB, Docker ~10 GB,
.NET + workloads ~5 GB. Plan for **~50 GB free**. With 8 GB RAM, don't run the Android emulator and
Docker at the same time; with 16 GB+ it's fine. Give Docker Desktop 4 GB RAM (Settings → Resources).

---

## 2. Copying the project across

### 2.1 What to copy
Copy the whole `D:\Piston` folder **except** the build output (it's Windows-only and large):

- Delete or skip every `bin/` and `obj/` folder, and `.vs/` if present.
- Keep `.git/` (full history, remote already set to `https://github.com/Usman2k25/piston.git`).
- Keep `models/all-MiniLM-L6-v2/` (the 90 MB embedding model, git-ignored, saves a download).
- Keep `instruction.md` (your private notes, git-ignored).

Easiest way on Windows (PowerShell), before zipping:
```powershell
Get-ChildItem D:\Piston -Recurse -Directory -Include bin,obj,.vs | Remove-Item -Recurse -Force
```
Then zip `D:\Piston` and move it with a USB stick / AirDrop / your own drive.

(Alternative: everything except `models/`, `instruction.md` and the secrets is on GitHub, so
`git clone https://github.com/Usman2k25/piston.git` also works; then copy those three over.)

### 2.2 The secrets do NOT live in the project folder — copy them separately
`dotnet user-secrets` stores them in your Windows profile, not in `D:\Piston`:

| | Path |
|---|---|
| Windows (copy from) | `%APPDATA%\Microsoft\UserSecrets\piston-api\secrets.json` |
| Mac (copy to) | `~/.microsoft/usersecrets/piston-api/secrets.json` |

On the Mac:
```bash
mkdir -p ~/.microsoft/usersecrets/piston-api
cp /path/to/secrets.json ~/.microsoft/usersecrets/piston-api/secrets.json
dotnet user-secrets list --project src/Piston.Api     # should show the 8 keys below
```
Expected keys: `ConnectionStrings:Default`, `Supabase:Url`, `Supabase:ServiceKey`, `Supabase:PublishableKey`,
`Groq:ApiKey`, `Jwt:Key`, `Seed:AdminEmail`, `Seed:AdminPassword`. Move the file by USB/AirDrop, **not** chat, email or
a public cloud folder, and never into the repo. (There is no `piston-tests` secrets folder on Windows;
the tests reuse `piston-api`.)

If the file gets lost, every value can be re-created: Supabase dashboard (Connect → **Session pooler**
string, Project Settings → API keys), Groq console for a new key, any 32+ character random string for
`Jwt:Key` (changing it just signs everyone out).

---

## 3. One-time Mac setup

Do these in order. Commands go in Terminal, from the project folder unless stated.

1. **Homebrew** (if not installed): see https://brew.sh.
2. **.NET 10 SDK, Arm64** installer from https://dotnet.microsoft.com/download/dotnet/10.0
   (`global.json` asks for 10.0.100 or any newer 10.0.x feature band). Check: `dotnet --list-sdks`.
3. **Xcode** from the App Store (needed for Mac Catalyst/iOS). Open it once, accept the licence, then
   `sudo xcode-select -s /Applications/Xcode.app` and `xcodebuild -runFirstLaunch`.
   Use the Xcode version that the installed MAUI workload asks for; the build error names it if wrong.
4. **MAUI workload**: `sudo dotnet workload install maui` (Android + iOS + Mac Catalyst).
5. **Android**: install **Android Studio**, open it once (it installs the SDK). Then in the project:
   `dotnet build src/Piston.Mobile -f net10.0-android -t:InstallAndroidDependencies -p:AndroidSdkDirectory="$HOME/Library/Android/sdk" -p:AcceptAndroidSDKLicenses=True`.
   If it complains about Java: `brew install --cask microsoft-openjdk@17`.
   In Android Studio → Device Manager, create a **Pixel** device with an **arm64-v8a** system image (API 34/35).
6. **Docker Desktop for Mac (Apple Silicon)** from docker.com.
7. **Restore local tools**: `dotnet tool restore` (gives `dotnet ef`).
8. **Clean + build + test**:
   ```bash
   find . -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} +
   dotnet build Piston.sln
   dotnet test Piston.sln
   ```
   All green = the move worked. Embedding-model tests run because `models/` came across; if not,
   run `sh scripts/download-model.sh`.

Mac `git` note: line endings are already LF in the repo. If `git status` ever shows every file
modified right after copying, run `git config core.autocrlf input` and check again.

---

## 4. Running everything on the Mac

Each in its own Terminal tab:

```bash
dotnet run --project src/Piston.Api --launch-profile http      # http://localhost:5080/swagger
dotnet run --project src/Piston.Web --launch-profile http      # http://localhost:5090  (PWA)
```

Mobile app:
```bash
# Android: start the emulator from Android Studio first. It reaches the Mac's API at http://10.0.2.2:5080
dotnet build src/Piston.Mobile -t:Run -f net10.0-android

# Mac Catalyst (native Mac window, after task G1): talks to http://localhost:5080
dotnet build src/Piston.Mobile -t:Run -f net10.0-maccatalyst
```

Docker smoke test (fine to do now, the final version is Phase 8):
```bash
cp .env.example .env          # fill in the same values as secrets.json (":" becomes "__", no quotes)
docker build -t piston-api -f src/Piston.Api/Dockerfile .
docker run --rm --env-file .env -p 8080:8080 piston-api
# http://localhost:8080/swagger  and  http://localhost:8080 (PWA served by the API)
```

`.claude/launch.json` (the `api` and `web` entries) works unchanged on the Mac.

---

## 5. Gaps from Phases 1–6 — do these first on the Mac

Found by going through every phase's "done when" list and the "Not done / carried forward" notes in
`docs/explain/`. Each needs code + test where it makes sense, a short note in the matching
`docs/explain/phase-N.md`, and its own commit.

### G1. Mobile app on the Mac: add a Mac Catalyst target (Phase 1/2)
The MAUI project only targets Android (+ Windows when building on Windows). On the Mac add Mac Catalyst
so the "mobile" app can be shown as a native window on the M2 without an emulator.
- `src/Piston.Mobile/Piston.Mobile.csproj`: add
  `<TargetFrameworks Condition="$([MSBuild]::IsOSPlatform('osx'))">$(TargetFrameworks);net10.0-maccatalyst</TargetFrameworks>`
  plus `SupportedOSPlatformVersion` 15.0 for maccatalyst. Keep the Windows builds unaffected.
- Add `Platforms/MacCatalyst/` (`AppDelegate.cs`, `Program.cs`, `Info.plist`, `Entitlements.plist`).
  Simplest: `dotnet new maui-blazor -n Tmp` in a scratch folder and copy its `Platforms/MacCatalyst`
  folder, fixing namespaces to `Piston.Mobile`.
- `Info.plist`: allow plain HTTP to localhost (App Transport Security blocks it otherwise):
  `NSAppTransportSecurity` → `NSAllowsLocalNetworking` = `true`.
- `Entitlements.plist`: `com.apple.security.network.client` = true and a `keychain-access-groups`
  entry (`$(AppIdentifierPrefix)com.piston.app`), because `SecureStorage` uses the Keychain. If sign-in
  fails with a Keychain/entitlement error, that's the cause.
- `MauiProgram.ApiBaseUrl()` already uses `localhost` for everything that isn't Android: no change.
- Update the comments in `SecureTokenStore.cs` and the table in `PISTON_PLAN.md` §2 (Mobile row) to say
  "Android + Windows + Mac Catalyst".
- Optional: `net10.0-ios` for the iPhone simulator works the same way (same `Info.plist` change).

### G2. Click through the MAUI app for real (Phases 2–5)
Phases 2, 3 and 4 say the mobile app was **built but never clicked through**; Phase 5's offline mode was
only tested by integration tests. On the Android emulator (and Mac Catalyst after G1), with the API
running, check and fix whatever breaks:
1. Register + log in; close and reopen the app → still signed in (SecureStorage).
2. Add a car with a photo; add odometer, fuel (full + partial), a service with items, an expense, a document.
   Phase 3's "done when": enter a full Civic history **on mobile** and see it on web with the same km/L
   and cost/km.
3. Rentals: customer, booking, confirm, check-out, return, payment; open the agreement PDF.
   Passport: create, open the PDF, see the QR. (PDF/file opening inside BlazorWebView is the likeliest
   thing to need a fix: on MAUI, save the bytes to `FileSystem.CacheDirectory` and open them with
   `Launcher.OpenAsync(new OpenFileRequest(...))`.)
4. Phase 5's "done when": with the web dashboard open, add fuel on the phone → web cards update live.
5. Emulator in **airplane mode**: add a fuel entry → it shows as pending → airplane mode off → it syncs
   once (check the records list for no duplicate).
6. AI page, invoice reader (pick a photo/PDF from the device) and the live job chip.
Write the result as a short "Checked on Android emulator / Mac Catalyst" note in `docs/explain/phase-5.md`.

### G3. `GET /api/admin/users` is missing (plan §1 roles, §5 API)
Admin role must be able to *view users*. Add, end to end:
- Application: `ListUsersHandler` (via a small port, e.g. `IUserDirectory`, implemented with Identity in
  Infrastructure) returning id, email, display name, city, is-reseller, created date, vehicle count.
  No owner history data.
- API: `[Authorize(Roles = Roles.Admin)] GET /api/admin/users`.
- Client + SharedUI: `Admin/Users.razor` (MudTable), nav entry visible only to admins.
- Tests: admin gets the list; an owner gets 403.

### G4. Verify the Phase 6 viva demos with the real model (Phase 6 "done when")
With the Groq key and the MiniLM model, as a demo owner:
- "When was the last oil change?" → cites the service record.
- Admin uploads the 3 guides in `docs/knowledge/`; "What does a radiator do?" → cites the guide.
- A combined question; the buyer assistant on a public passport; invoice → draft → confirm.
- `/ai` page shows "Search: vector" (not "keyword") once the model is loaded.

### G5. QR on a real phone (Phase 4)
Needs the deployed URL, so it's part of Phase 7 deployment: after Render is up, create a passport,
scan the QR with your phone, the public page must open.

### Known limits (documented, NOT tasks — just be ready to explain them)
Editing a fuel/service record doesn't rewrite its stored odometer reading; documents can't be moved to
another record; booking dates can't be edited (cancel + recreate); offline mode only queues *adds*;
the dashboard records table filters in memory.

---

## 6. Then Phase 7 and Phase 8 (from `PISTON_PLAN.md` §6), with Mac changes

**Phase 7 — tests, deployment, real users, viva prep.** As written in the plan, plus:
- Mobile API address must stop being hard-coded (`MauiProgram.ApiBaseUrl()`): Release builds use the
  production HTTPS URL (Render), Debug keeps `10.0.2.2` / `localhost`.
- "Windows build for the demo laptop" → the demo laptop is now the Mac: Mac Catalyst build + Android APK
  (`dotnet publish src/Piston.Mobile -f net10.0-android -c Release`, builds fine on the Mac).
- Missing docs to write: `docs/API.md` (from Swagger), `docs/USER_TESTING.md`, `docs/VIVA.md`; screenshot of
  the green `dotnet test` run in `docs/`.
- Demo-data seed (3 cars: sold with profit, rented with bookings, in preparation; 6 months of records).
- Update `PISTON_PLAN.md` §9 "How to run" with the Mac commands from section 4 above (keep the Windows ones).
- Render: env vars are the ones in `.env.example`, plus `Database__ApplyMigrationsOnStartup=true`.

**Phase 8 — Docker on the Mac.** Now easy, since the Mac is the main machine. Plan steps 1–5 still apply
(`.env.example` exists now; copy it to `.env`). Things to check in the running container:
- A passport PDF and an agreement PDF download correctly (QuestPDF in Linux). If they fail with a font or
  native-library error, add to the Dockerfile's runtime stage, before `USER $APP_UID`:
  `RUN apt-get update && apt-get install -y --no-install-recommends libfontconfig1 fonts-dejavu-core && rm -rf /var/lib/apt/lists/*`
  (the runtime stage needs `USER root` before that line).
- The embedding model is in the image (`/ai` page shows "Search: vector").
- The PWA loads at `/` and installs from Chrome.
- Screenshots of `docker build`, `docker ps` and the running app into `docs/`, tag `v1.0`.

---

## 7. Checklist for the first day on the Mac

- [ ] Project folder copied without `bin/obj`; `models/` and `instruction.md` present
- [ ] `secrets.json` copied to `~/.microsoft/usersecrets/piston-api/`, `dotnet user-secrets list` shows 8 keys
- [ ] .NET 10, Xcode, MAUI workload, Android Studio + arm64 emulator, Docker Desktop installed
- [ ] `dotnet build Piston.sln` and `dotnet test Piston.sln` green
- [ ] API + Web run; log in as admin and as a normal owner
- [ ] Android emulator app runs and logs in
- [ ] Docker smoke test serves Swagger + PWA on :8080
- [ ] Gaps G1–G4 done and committed (G5 with deployment)
- [ ] Phase 7, then Phase 8
