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
COPY BooruAutoposter.slnx ./
COPY global.json* ./
COPY src/BooruAutoposter.Domain/BooruAutoposter.Domain.csproj src/BooruAutoposter.Domain/
COPY src/BooruAutoposter.Common/BooruAutoposter.Common.csproj src/BooruAutoposter.Common/
COPY src/BooruAutoposter.Application/BooruAutoposter.Application.csproj src/BooruAutoposter.Application/
COPY src/BooruAutoposter.Infrastructure/BooruAutoposter.Infrastructure.csproj src/BooruAutoposter.Infrastructure/
COPY src/BooruAutoposter.Api/BooruAutoposter.Api.csproj src/BooruAutoposter.Api/
COPY tests/BooruAutoposter.UnitTests/BooruAutoposter.UnitTests.csproj tests/BooruAutoposter.UnitTests/
COPY tests/BooruAutoposter.IntegrationTests/BooruAutoposter.IntegrationTests.csproj tests/BooruAutoposter.IntegrationTests/
RUN dotnet restore BooruAutoposter.slnx
COPY . .
RUN dotnet publish src/BooruAutoposter.Api/BooruAutoposter.Api.csproj -c Release -o /app/publish /p:UseAppHost=false
COPY --from=web-build /src/web/dist /app/publish/wwwroot

# --- Migration bundle ---
# Build-time bundle (recommended for production): uncomment when migrations are stable.
# FROM build AS migrate
# WORKDIR /src
# RUN dotnet tool install --global dotnet-ef --version 10.* || true
# ENV PATH="$PATH:/root/.dotnet/tools"
# RUN dotnet ef migrations bundle --project src/BooruAutoposter.Infrastructure --startup-project src/BooruAutoposter.Api -o /app/efbundle
# ENTRYPOINT ["/app/efbundle"]

# For now, migrations are applied by the API on startup when APP__AutoMigrate=true (or in Development).
FROM final AS migrate
ENV APP__AutoMigrate=true
ENTRYPOINT ["dotnet", "BooruAutoposter.Api.dll"]

# --- Runtime ---
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "BooruAutoposter.Api.dll"]
