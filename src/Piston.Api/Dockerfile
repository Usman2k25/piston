# Piston API + Web PWA in one image.
# Build from the repository root:
#   docker build -t piston-api -f src/Piston.Api/Dockerfile .
#   docker run --env-file .env -p 8088:8080 piston-api   (host port 8088: on the dev PC Steam already uses 8080)
# Secrets are never baked in: pass them as environment variables (ConnectionStrings__Default, Supabase__ServiceKey, ...).

# ---------- build ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first (only project files) so this layer is cached until a csproj changes.
COPY global.json Directory.Build.props ./
COPY src/Piston.Domain/Piston.Domain.csproj src/Piston.Domain/
COPY src/Piston.Application/Piston.Application.csproj src/Piston.Application/
COPY src/Piston.Infrastructure/Piston.Infrastructure.csproj src/Piston.Infrastructure/
COPY src/Piston.Contracts/Piston.Contracts.csproj src/Piston.Contracts/
COPY src/Piston.Api/Piston.Api.csproj src/Piston.Api/
COPY src/Piston.Client/Piston.Client.csproj src/Piston.Client/
COPY src/Piston.SharedUI/Piston.SharedUI.csproj src/Piston.SharedUI/
COPY src/Piston.Web/Piston.Web.csproj src/Piston.Web/
RUN dotnet restore src/Piston.Api/Piston.Api.csproj \
 && dotnet restore src/Piston.Web/Piston.Web.csproj

COPY src/ src/

# Publish the Blazor WebAssembly PWA (static files) and the API.
RUN dotnet publish src/Piston.Web/Piston.Web.csproj -c Release -o /out/web --no-restore
RUN dotnet publish src/Piston.Api/Piston.Api.csproj -c Release -o /out/api --no-restore /p:UseAppHost=false

# The API serves the PWA from its wwwroot folder.
RUN mkdir -p /out/api/wwwroot && cp -r /out/web/wwwroot/. /out/api/wwwroot/

# Embedding model for the AI's vector search (all-MiniLM-L6-v2, ONNX, ~90 MB). If the download fails the
# image still works: search falls back to PostgreSQL full-text search.
COPY scripts/download-model.sh /tmp/download-model.sh
RUN sh /tmp/download-model.sh /out/api/models/all-MiniLM-L6-v2 || echo "Embedding model not downloaded; keyword search will be used."

# ---------- runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080

COPY --from=build /out/api .

# Run as the non-root user that ships with the .NET images.
USER $APP_UID
ENTRYPOINT ["dotnet", "Piston.Api.dll"]
