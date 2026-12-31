# syntax=docker/dockerfile:1

# ---------------------------------------------------------------------------
# Build stage: restore, compile and publish the API (Release, no apphost)
# ---------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy project files first so Docker can cache the NuGet restore layer.
COPY Directory.Build.props ./
COPY src/CivicPulse.Domain/CivicPulse.Domain.csproj src/CivicPulse.Domain/
COPY src/CivicPulse.Application/CivicPulse.Application.csproj src/CivicPulse.Application/
COPY src/CivicPulse.Infrastructure/CivicPulse.Infrastructure.csproj src/CivicPulse.Infrastructure/
COPY src/CivicPulse.API/CivicPulse.API.csproj src/CivicPulse.API/
RUN dotnet restore src/CivicPulse.API/CivicPulse.API.csproj

COPY src/ src/
RUN dotnet publish src/CivicPulse.API/CivicPulse.API.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

# ---------------------------------------------------------------------------
# Runtime stage: small ASP.NET runtime image, non-root user, health probe tool
# ---------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# The container listens on $PORT when the platform provides one (Render, Railway, etc.) and defaults to 8080
# for Docker Compose and direct `docker run`. The ENTRYPOINT below passes the resolved URL to ASP.NET Core.
ENV ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_EnableDiagnostics=0 \
    Storage__UploadPath=/app/uploads

# curl is used only by the container health check. Upload and log directories must be writable by the non-root user.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /app/uploads /app/logs \
    && chown -R "$APP_UID":"$APP_UID" /app/uploads /app/logs

COPY --from=build --chown=$APP_UID:$APP_UID /app/publish ./

USER $APP_UID
EXPOSE 8080

HEALTHCHECK --interval=15s --timeout=5s --start-period=30s --retries=5 \
    CMD curl -fsS "http://127.0.0.1:${PORT:-8080}/health" || exit 1

# Shell form is intentional: it expands ${PORT:-8080} at container start and exec hands PID 1 to dotnet so
# termination signals are handled correctly.
ENTRYPOINT ["sh", "-c", "exec dotnet CivicPulse.API.dll --urls http://+:${PORT:-8080}"]
