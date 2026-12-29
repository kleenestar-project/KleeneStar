# syntax=docker/dockerfile:1.7
#
# KleeneStar container image.
#
# The build context is the folder that holds the KleeneStar repositories side by side
# (KleeneStar, KleeneStar.Core, KleeneStar.Model, KleeneStar.Portal, KleeneStar.Templates,
# KleeneStar.Automation, KleeneStar.Integration, KleeneStar.Mail, KleeneStar.Mcp, KleeneStar.Scim, KleeneStar.Ldap, KleeneStar.Calendar, KleeneStar.Poll, KleeneStar.Theme,
# KleeneStar.Help, KleeneStar.Import.Atlas, KleeneStar.Seeder) - the host references its siblings by relative path. The demo data plugin
# KleeneStar.Seeder is referenced outside the Release configuration only, so the default image
# (BUILD_CONFIGURATION=Release) starts with the base data. docker-compose.yml sets this up; by hand:
#
#   cd <workspace>          # the folder containing KleeneStar/, KleeneStar.Core/, ...
#   docker build -f KleeneStar/Dockerfile --build-context nuget=<folder with WebExpress *.nupkg> -t kleenestar .
#
# WebExpress comes from nuget.org. The named build context "nuget" can hand a folder with
# packages nuget.org does not carry yet (a local feed) to the build; without it the empty stage
# below stands in and the restore finds everything on nuget.org.
#
# docker/publish.sh (publish.ps1) builds the image for linux/amd64 and linux/arm64 and pushes it;
# docker/install.sh installs the published image on a Linux server.

# ---------------------------------------------------------------- local package feed
FROM scratch AS nuget

# ---------------------------------------------------------------- base
# the runtime the application runs in; Visual Studio's fast mode starts its debug container from
# this stage with the build output mounted into /app. The aspnet image, not the plain runtime:
# WebExpress serves through Kestrel.
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS base
WORKDIR /app

# Listen on all container interfaces so Docker can forward requests to port 8080. The external
# URI stays separate so a reverse proxy or port mapping never leaks the container address.
ENV WEBEXPRESS_WebExpress__Endpoints__0__Uri=http://0.0.0.0:8080/
ENV WEBEXPRESS_WebExpress__ExternalUri=http://localhost:8080/

# Stopping the container (SIGTERM) lets admitted requests and background work finish instead of
# aborting them: the server answers /health with 503 at once, drains for at most
# ShutdownTimeoutSeconds (30 s by default) and then releases its resources. The runtime has to
# wait longer than that before it kills the process - stop_grace_period in docker-compose.yml,
# terminationGracePeriodSeconds in Kubernetes.
ENV WEBEXPRESS_WebExpress__Shutdown=graceful
EXPOSE 8080
USER app

# ---------------------------------------------------------------- build
# the build runs on the platform of the building machine (no emulation) and produces portable IL
# (UseAppHost=false), which the runtime stage of every target platform runs as it is
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

COPY --from=nuget . /nuget/
COPY KleeneStar/docker/nuget.config ./nuget.config

# project files first, so the restore is cached as long as no project file changes
COPY KleeneStar/src/KleeneStar/KleeneStar.csproj KleeneStar/src/KleeneStar/
COPY KleeneStar.Core/src/KleeneStar.Core/KleeneStar.Core.csproj KleeneStar.Core/src/KleeneStar.Core/
COPY KleeneStar.Model/src/KleeneStar.Model/KleeneStar.Model.csproj KleeneStar.Model/src/KleeneStar.Model/
COPY KleeneStar.Model/src/KleeneStar.Model.Sqlite/KleeneStar.Model.Sqlite.csproj KleeneStar.Model/src/KleeneStar.Model.Sqlite/
COPY KleeneStar.Portal/src/KleeneStar.Portal/KleeneStar.Portal.csproj KleeneStar.Portal/src/KleeneStar.Portal/
COPY KleeneStar.Templates/src/KleeneStar.Templates/KleeneStar.Templates.csproj KleeneStar.Templates/src/KleeneStar.Templates/
COPY KleeneStar.Automation/src/KleeneStar.Automation/KleeneStar.Automation.csproj KleeneStar.Automation/src/KleeneStar.Automation/
COPY KleeneStar.Integration/src/KleeneStar.Integration/KleeneStar.Integration.csproj KleeneStar.Integration/src/KleeneStar.Integration/
COPY KleeneStar.Mail/src/KleeneStar.Mail/KleeneStar.Mail.csproj KleeneStar.Mail/src/KleeneStar.Mail/
COPY KleeneStar.Mcp/src/KleeneStar.Mcp/KleeneStar.Mcp.csproj KleeneStar.Mcp/src/KleeneStar.Mcp/
COPY KleeneStar.Scim/src/KleeneStar.Scim/KleeneStar.Scim.csproj KleeneStar.Scim/src/KleeneStar.Scim/
COPY KleeneStar.Ldap/src/KleeneStar.Ldap/KleeneStar.Ldap.csproj KleeneStar.Ldap/src/KleeneStar.Ldap/
COPY KleeneStar.Calendar/src/KleeneStar.Calendar/KleeneStar.Calendar.csproj KleeneStar.Calendar/src/KleeneStar.Calendar/
COPY KleeneStar.Poll/src/KleeneStar.Poll/KleeneStar.Poll.csproj KleeneStar.Poll/src/KleeneStar.Poll/
COPY KleeneStar.Theme/src/KleeneStar.Theme/KleeneStar.Theme.csproj KleeneStar.Theme/src/KleeneStar.Theme/
COPY KleeneStar.Help/src/KleeneStar.Help/KleeneStar.Help.csproj KleeneStar.Help/src/KleeneStar.Help/
COPY KleeneStar.Import.Atlas/src/KleeneStar.Import.Atlas/KleeneStar.Import.Atlas.csproj KleeneStar.Import.Atlas/src/KleeneStar.Import.Atlas/
COPY KleeneStar.Seeder/src/KleeneStar.Seeder/KleeneStar.Seeder.csproj KleeneStar.Seeder/src/KleeneStar.Seeder/
RUN dotnet restore KleeneStar/src/KleeneStar/KleeneStar.csproj --configfile nuget.config

COPY KleeneStar/src/KleeneStar/ KleeneStar/src/KleeneStar/
COPY KleeneStar.Core/src/KleeneStar.Core/ KleeneStar.Core/src/KleeneStar.Core/
COPY KleeneStar.Model/src/KleeneStar.Model/ KleeneStar.Model/src/KleeneStar.Model/
COPY KleeneStar.Model/src/KleeneStar.Model.Sqlite/ KleeneStar.Model/src/KleeneStar.Model.Sqlite/
COPY KleeneStar.Portal/src/KleeneStar.Portal/ KleeneStar.Portal/src/KleeneStar.Portal/
COPY KleeneStar.Templates/src/KleeneStar.Templates/ KleeneStar.Templates/src/KleeneStar.Templates/
COPY KleeneStar.Automation/src/KleeneStar.Automation/ KleeneStar.Automation/src/KleeneStar.Automation/
COPY KleeneStar.Integration/src/KleeneStar.Integration/ KleeneStar.Integration/src/KleeneStar.Integration/
COPY KleeneStar.Mail/src/KleeneStar.Mail/ KleeneStar.Mail/src/KleeneStar.Mail/
COPY KleeneStar.Mcp/src/KleeneStar.Mcp/ KleeneStar.Mcp/src/KleeneStar.Mcp/
COPY KleeneStar.Scim/src/KleeneStar.Scim/ KleeneStar.Scim/src/KleeneStar.Scim/
COPY KleeneStar.Ldap/src/KleeneStar.Ldap/ KleeneStar.Ldap/src/KleeneStar.Ldap/
COPY KleeneStar.Calendar/src/KleeneStar.Calendar/ KleeneStar.Calendar/src/KleeneStar.Calendar/
COPY KleeneStar.Poll/src/KleeneStar.Poll/ KleeneStar.Poll/src/KleeneStar.Poll/
COPY KleeneStar.Theme/src/KleeneStar.Theme/ KleeneStar.Theme/src/KleeneStar.Theme/
COPY KleeneStar.Help/src/KleeneStar.Help/ KleeneStar.Help/src/KleeneStar.Help/
COPY KleeneStar.Import.Atlas/src/KleeneStar.Import.Atlas/ KleeneStar.Import.Atlas/src/KleeneStar.Import.Atlas/
COPY KleeneStar.Seeder/src/KleeneStar.Seeder/ KleeneStar.Seeder/src/KleeneStar.Seeder/

# the Release post-build packaging runs a Windows executable and skips itself in a container
# (DOTNET_RUNNING_IN_CONTAINER, set by this image); see KleeneStar.csproj
RUN dotnet publish KleeneStar/src/KleeneStar/KleeneStar.csproj \
        -c $BUILD_CONFIGURATION \
        --no-restore \
        -o /app/publish \
        -p:UseAppHost=false

# ---------------------------------------------------------------- runtime
FROM base AS final
WORKDIR /app

COPY --from=build --chown=app:app /app/publish .

# everything the application writes lives under data/ (database, token store and search index),
# assets/ (generated assets) and packages/ (installed plugin packages); all belong to the
# unprivileged user
USER root
RUN mkdir -p /app/data/db /app/data/tokens /app/packages /app/assets \
    && chown -R app:app /app/data /app/packages /app/assets
USER app

VOLUME ["/app/data", "/app/packages", "/app/assets"]

# Health: WebExpress answers GET /health on every listener - no sign-in, independent of the
# context path - with 200 while the host runs, every declared application could be created (a
# failed migration or seed fails this) and every health component of the installed plugins
# passes (KleeneStar: database and schema, sign-in settings), and with 503 otherwise; the reason
# is written to the server log, never into the response.
# The aspnet image carries neither curl nor wget, so the probe speaks HTTP through bash's
# /dev/tcp. The longest component budget is 3 s (the database), so the request gets 4 s and
# Docker 5 s. The start period covers the first start, which migrates and seeds the database.
# A port other than 8080 in the endpoint above has to be repeated here.
HEALTHCHECK --interval=30s --timeout=5s --start-period=120s --start-interval=5s --retries=3 \
    CMD ["timeout", "4", "bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health HTTP/1.1\\r\\nHost: 127.0.0.1\\r\\nConnection: close\\r\\n\\r\\n' >&3 && head -n 1 <&3 | grep -q '^HTTP/1\\.[01] 200 '"]

ENTRYPOINT ["/usr/share/dotnet/dotnet", "KleeneStar.dll"]
