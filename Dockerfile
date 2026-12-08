# syntax=docker/dockerfile:1

# --- Frontend build ---
FROM node:22-alpine AS web-build
WORKDIR /src/web
COPY web/package*.json ./
RUN npm ci || npm install
COPY web/ ./
RUN npm run build

# --- .NET build ---
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY VENUS.slnx ./
COPY global.json* ./
# Directory.Packages.props (CPM) несёт все версии пакетов, Directory.Build.* — общие
# свойства проектов. Это не .csproj, поэтому их нужно скопировать явно, до restore.
# Без них restore в образе падает (NU1015: у PackageReference нет версии), причём
# только здесь: локально файлы лежат рядом с .csproj.
COPY Directory.Packages.props ./
COPY Directory.Build.props ./
COPY Directory.Build.targets ./
COPY src/VENUS.Domain/VENUS.Domain.csproj src/VENUS.Domain/
COPY src/VENUS.Common/VENUS.Common.csproj src/VENUS.Common/
COPY src/VENUS.Application/VENUS.Application.csproj src/VENUS.Application/
COPY src/VENUS.Infrastructure/VENUS.Infrastructure.csproj src/VENUS.Infrastructure/
COPY src/VENUS.Api/VENUS.Api.csproj src/VENUS.Api/
COPY tests/VENUS.UnitTests/VENUS.UnitTests.csproj tests/VENUS.UnitTests/
COPY tests/VENUS.IntegrationTests/VENUS.IntegrationTests.csproj tests/VENUS.IntegrationTests/
RUN dotnet restore VENUS.slnx
COPY . .
RUN dotnet publish src/VENUS.Api/VENUS.Api.csproj -c Release -o /app/publish /p:UseAppHost=false
COPY --from=web-build /src/web/dist /app/publish/wwwroot

# --- Migration bundle ---
# Build-time bundle (recommended for production): uncomment when migrations are stable.
# FROM build AS migrate
# WORKDIR /src
# RUN dotnet tool install --global dotnet-ef --version 10.* || true
# ENV PATH="$PATH:/root/.dotnet/tools"
# RUN dotnet ef migrations bundle --project src/VENUS.Infrastructure --startup-project src/VENUS.Api -o /app/efbundle
# ENTRYPOINT ["/app/efbundle"]

# --- Runtime (shared by the api and migrate targets) ---
# curl + ca-certificates are required by the compose healthcheck (curl to /health/live).
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl ca-certificates \
    && rm -rf /var/lib/apt/lists/*
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish .
# One-shot gate for the compose `migrate` service (starts the app, waits for startup
# initialization, exits 0). Not the default entrypoint - see deploy/docker-compose.yml.
COPY deploy/docker/migrate-entrypoint.sh /usr/local/bin/venus-migrate
# Normalize CRLF: a Windows checkout (core.autocrlf=true) would otherwise produce
# "#!/bin/sh\r" and the kernel refuses to exec the entrypoint.
RUN sed -i 's/\r$//' /usr/local/bin/venus-migrate && chmod +x /usr/local/bin/venus-migrate
ENTRYPOINT ["dotnet", "VENUS.Api.dll"]
# Run as the unprivileged user shipped with the aspnet image (APP_UID=1654). Nothing in the
# image needs root: Kestrel binds 8080 (>1024), /tmp/autoposter lives under /tmp, and the
# published files are read-only. `migrate` and `final` inherit this USER.
USER $APP_UID

# --- Migration target ---
# Applied by the compose `migrate` service (and any one-shot job): the app applies EF Core
# migrations on startup when APP__AutoMigrate=true, then the container exits.
FROM runtime AS migrate
ENV APP__AutoMigrate=true
ENTRYPOINT ["dotnet", "VENUS.Api.dll"]

# --- Final image (default build target) ---
# Same runtime, plus OCI metadata used by the registry and `docker inspect`/`docker image inspect`.
FROM runtime AS final
ARG VERSION=0.0.0-local
ARG VCS_REF=unknown
ARG BUILD_DATE=unknown
LABEL org.opencontainers.image.title="VENUS" \
      org.opencontainers.image.description="Automated Booru-to-Telegram posting service: ASP.NET Core API + React SPA, posting through Matoi." \
      org.opencontainers.image.version="${VERSION}" \
      org.opencontainers.image.revision="${VCS_REF}" \
      org.opencontainers.image.created="${BUILD_DATE}" \
      org.opencontainers.image.source="https://github.com/RXDCODX/VENUS"
ENTRYPOINT ["dotnet", "VENUS.Api.dll"]
