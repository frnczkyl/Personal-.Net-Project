# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Restore on the project files alone so the layer caches across source-only changes.
COPY Directory.Build.props BidPit.sln ./
COPY src/BidPit.Domain/BidPit.Domain.csproj src/BidPit.Domain/
COPY src/BidPit.Infrastructure/BidPit.Infrastructure.csproj src/BidPit.Infrastructure/
COPY src/BidPit.Web/BidPit.Web.csproj src/BidPit.Web/
COPY tests/BidPit.Tests/BidPit.Tests.csproj tests/BidPit.Tests/
RUN dotnet restore

COPY . .
RUN dotnet publish src/BidPit.Web/BidPit.Web.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

# The ASP.NET runtime image is deliberately minimal and ships no curl, so the HEALTHCHECK
# below needs it installed explicitly. Without this the check fails on every container
# regardless of whether the app is fine.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

# Never run the site as root. State lives in /data rather than /app because WORKDIR
# created /app as root and the --chown on the COPY below only covers the files placed
# inside it, not the directory itself - so a non-root app can read /app but cannot
# create a file there, and SQLite has to create its database file on first boot.
RUN useradd --uid 1001 --create-home bidpit \
    && mkdir -p /data \
    && chown bidpit:bidpit /data
USER bidpit

COPY --from=build --chown=bidpit:bidpit /app .

# The SQLite path is absolute for the same reason: a relative "Data Source=bidpit.db"
# resolves against the working directory, which is the one place the app cannot write.
# Both compose and a platform-supplied DATABASE_URL override this.
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    ConnectionStrings__BidPit="Data Source=/data/bidpit.db"
EXPOSE 8080

# The orchestrator restarts the container if the database check stops passing.
HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
    CMD ["/bin/sh", "-c", "curl -fsS http://localhost:${PORT:-8080}/health || exit 1"]

ENTRYPOINT ["dotnet", "BidPit.Web.dll"]
