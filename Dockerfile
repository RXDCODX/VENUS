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
COPY Venera.slnx ./
COPY global.json* ./
COPY src/Venera.Domain/Venera.Domain.csproj src/Venera.Domain/
COPY src/Venera.Common/Venera.Common.csproj src/Venera.Common/
COPY src/Venera.Application/Venera.Application.csproj src/Venera.Application/
COPY src/Venera.Infrastructure/Venera.Infrastructure.csproj src/Venera.Infrastructure/
COPY src/Venera.Api/Venera.Api.csproj src/Venera.Api/
COPY tests/Venera.UnitTests/Venera.UnitTests.csproj tests/Venera.UnitTests/
COPY tests/Venera.IntegrationTests/Venera.IntegrationTests.csproj tests/Venera.IntegrationTests/
RUN dotnet restore Venera.slnx
COPY . .
RUN dotnet publish src/Venera.Api/Venera.Api.csproj -c Release -o /app/publish /p:UseAppHost=false
COPY --from=web-build /src/web/dist /app/publish/wwwroot

# --- Migration bundle ---
# Build-time bundle (recommended for production): uncomment when migrations are stable.
# FROM build AS migrate
# WORKDIR /src
# RUN dotnet tool install --global dotnet-ef --version 10.* || true
# ENV PATH="$PATH:/root/.dotnet/tools"
# RUN dotnet ef migrations bundle --project src/Venera.Infrastructure --startup-project src/Venera.Api -o /app/efbundle
# ENTRYPOINT ["/app/efbundle"]

# For now, migrations are applied by the API on startup when APP__AutoMigrate=true (or in Development).
FROM final AS migrate
ENV APP__AutoMigrate=true
ENTRYPOINT ["dotnet", "Venera.Api.dll"]

# --- Runtime ---
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Venera.Api.dll"]
