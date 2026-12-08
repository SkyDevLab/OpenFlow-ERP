# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy solution and shared MSBuild configuration first for layer caching
COPY Directory.Build.props Directory.Packages.props OpenFlowErp.sln ./
COPY src/ src/

RUN dotnet restore src/OpenFlowErp.Api/OpenFlowErp.Api.csproj

RUN dotnet publish src/OpenFlowErp.Api/OpenFlowErp.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# Install curl for container HEALTHCHECK, then clean apt cache
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish ./

# Run as the built-in non-root user provided by .NET container images
USER $APP_UID

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    Database__AutoMigrateOnStartup=false

EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
    CMD curl --fail --silent --show-error http://localhost:8080/health/live > /dev/null || exit 1

ENTRYPOINT ["dotnet", "OpenFlowErp.Api.dll"]
