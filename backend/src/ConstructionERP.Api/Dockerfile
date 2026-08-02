# Local full-stack development image (INF-01). Not a production image: no non-root user
# hardening, no distroless/chiseled base and no build-time optimisation beyond basic layer
# caching. Production containerisation is a separate, later deployment task.
#
# Build context is the `backend/` directory (see the root compose.yaml), because the Api
# project references sibling projects and the solution's centrally-managed package versions
# in Directory.Packages.props.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Project files and the shared build props are copied first, so `dotnet restore` is cached
# independently of application source changes.
COPY Directory.Build.props Directory.Packages.props ./
COPY src/ConstructionERP.Domain/ConstructionERP.Domain.csproj src/ConstructionERP.Domain/
COPY src/ConstructionERP.Application/ConstructionERP.Application.csproj src/ConstructionERP.Application/
COPY src/ConstructionERP.Infrastructure/ConstructionERP.Infrastructure.csproj src/ConstructionERP.Infrastructure/
COPY src/ConstructionERP.Api/ConstructionERP.Api.csproj src/ConstructionERP.Api/

RUN dotnet restore src/ConstructionERP.Api/ConstructionERP.Api.csproj

COPY src/ src/

RUN dotnet publish src/ConstructionERP.Api/ConstructionERP.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# curl is not present in the base runtime image. It is added only so the container's own
# HEALTHCHECK can call the existing /health/ready endpoint without extra tooling.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

# /health/ready (not /health/live) so the container is only reported healthy once it can
# actually reach PostgreSQL, which is what `depends_on: condition: service_healthy` on the
# web service needs to be meaningful.
HEALTHCHECK --interval=10s --timeout=5s --start-period=20s --retries=10 \
    CMD curl --fail http://localhost:8080/health/ready || exit 1

ENTRYPOINT ["dotnet", "ConstructionERP.Api.dll"]
