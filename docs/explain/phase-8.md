# Phase 8 — Docker on Windows

## What was done

The image was built and run on the development PC (Windows 10 IoT Enterprise LTSC 21H2, build 19044) on 4 December
2026. The container serves the API, Swagger and the PWA, reaches Supabase and Groq, has the AI embedding model, and
renders both PDFs.

Evidence in `docs/docker/`:

| File | What it shows |
|---|---|
| `docker-build.log` | The full `docker build --no-cache` output (about 3 minutes), including "Model ready" for the embedding model |
| `docker-ps.txt` | The running container: `0.0.0.0:8088->8080/tcp` |
| `container-swagger.png` | Swagger served by the container |
| `container-pwa-login.png` | The Blazor PWA served by the same container |
| `passport-from-container.pdf` | A vehicle passport PDF (QuestPDF + QR code) made inside the Linux container. The link in it was revoked straight after |

Checks against the running container (`http://localhost:8088`):

| Request | Result |
|---|---|
| `GET /health` · `GET /health/ready` (database) | 200 · 200 |
| `GET /swagger/v1/swagger.json` | 200 |
| `GET /`, `GET /vehicles/123` (PWA routes) | 200 `index.html` |
| `GET /api/vehicles` without a token | 401 |
| Demo login → `GET /api/vehicles` | 3 cars |
| `GET /api/ai/status` | chat on, embeddings loaded, search `vector` |
| `GET /api/bookings/{id}/agreement.pdf` | 200, 32 KB PDF |
| Create passport → `GET /api/public/passports/{token}/pdf` → revoke → open again | 200, 63 KB PDF → 404 |

## How to run it

1. Start **Docker Desktop**.
2. Build from the repository root:

   ```powershell
   docker build -t piston-api -f src/Piston.Api/Dockerfile .
   ```

3. Create a `.env` file in the repository root. It is git-ignored and Docker-ignored, so it is never copied into the
   image. Put the user-secrets in it as environment variables:
   - `ConnectionStrings__Default`, `Supabase__Url`, `Supabase__ServiceKey`, `Groq__ApiKey`, `Jwt__Key`
   - optionally `Seed__AdminEmail`, `Seed__AdminPassword`, `Seed__DemoData`, `Seed__DemoPassword`

   A `:` in a secret name becomes `__`.
4. Run the container:

   ```powershell
   docker run -d --name piston --env-file .env -p 8088:8080 piston-api
   ```

5. Open http://localhost:8088 (PWA) and http://localhost:8088/swagger.
6. Stop it and delete the `.env`:

   ```powershell
   docker rm -f piston
   ```

## Problems met and how they were solved

1. **The current Docker Desktop refuses this Windows build.** Since 4.35 (October 2024) it needs build 19045 (22H2).
   **4.34.3** is the last release whose installer accepts 19044. It was installed with the WSL 2 backend
   (`wsl --install --no-distribution`, then a restart).
2. **No internet inside containers.** Docker Desktop's own DNS server (192.168.65.7) did not answer on this PC.
   - The first build silently skipped the embedding model (`Could not resolve host: huggingface.co`). The Dockerfile
     allows this on purpose and falls back to keyword search.
   - The first run could not open the database (`Resource temporarily unavailable` from Npgsql).
   - Fix: public DNS servers in Docker's engine settings (`%USERPROFILE%\.docker\daemon.json`:
     `"dns": ["1.1.1.1", "8.8.8.8"]`, the original kept as `daemon.json.bak`), then a rebuild without cache.
3. **`localhost:8080` answered with a "CEF remote debugging" page.** Steam's built-in browser listens on
   `127.0.0.1:8080` on this PC, so requests never reached the container. The container is published on host port
   **8088** instead. Inside, it still listens on 8080 (`ASPNETCORE_HTTP_PORTS`).
4. **PDF fonts on Linux** (an open question since Phase 4): no change was needed. QuestPDF ships its own fonts, and
   the PDF text and QR code render correctly (see the sample PDF).
5. The log line `libgssapi_krb5.so.2: cannot open shared object file` comes from the Postgres driver probing for
   Kerberos sign-in, which Piston doesn't use. It is harmless.

## Decisions to be able to defend

- **One image for API + PWA.** The Web project is published in the build stage and copied into the API's `wwwroot`,
  so one container and one origin serve everything (no CORS in production). The API project still does not
  reference the Web project.
- **Multi-stage build.** The large SDK image only builds. The runtime image is `aspnet:10.0` plus the
  published output and the model (789 MB in total, mostly the model and .NET runtime).
- **Secrets only at run time** (`--env-file`), never in the image or the repository. `.dockerignore` excludes
  `.env`, `instruction.md`, tests and the mobile app.
- **Non-root user** (`USER $APP_UID`) and port 8080, the .NET 8+ container defaults.
- **The model download may fail without breaking the image.** Retrieval then falls back to Postgres full-text search.

## Likely viva questions

1. **What does each stage of the Dockerfile do?** The build stage restores using only the `.csproj` files (a cached
   layer), publishes the PWA and the API, and downloads the model. The runtime stage copies only the published
   output into the small ASP.NET image and runs as non-root.
2. **Why restore before copying the source?** Docker caches layers. Package restore only re-runs when a `.csproj`
   changes, not on every code edit.
3. **Where are the secrets?** In environment variables given at `docker run`. ASP.NET reads `Jwt__Key` as `Jwt:Key`.
   Nothing secret is in the image: `docker history` would show it if it were.
4. **Why port 8088?** Steam already uses 8080 on this laptop. The container still listens on 8080; `-p 8088:8080`
   maps it.
5. **What went wrong and how did you debug it?**
   1. `docker logs` showed Npgsql "Resource temporarily unavailable".
   2. `docker run --rm busybox nslookup` showed the default DNS failing and `--dns 1.1.1.1` working.
   3. Fix: set DNS in `daemon.json`.
   4. The 404s turned out to come from Steam on port 8080. `Get-NetTCPConnection -LocalPort 8080` showed it.
