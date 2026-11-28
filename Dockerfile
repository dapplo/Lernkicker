# syntax=docker/dockerfile:1

# Build on the host's architecture and cross-publish for the target (amd64 or arm64)
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
ARG TARGETARCH
WORKDIR /src

# Restore first so the package layer stays cached as long as no project file changes
COPY global.json Directory.Build.props ./
COPY src/Lernkicker.Domain/Lernkicker.Domain.csproj src/Lernkicker.Domain/
COPY src/Lernkicker.Application/Lernkicker.Application.csproj src/Lernkicker.Application/
COPY src/Lernkicker.QuizFormat/Lernkicker.QuizFormat.csproj src/Lernkicker.QuizFormat/
COPY src/Lernkicker.Calendar/Lernkicker.Calendar.csproj src/Lernkicker.Calendar/
COPY src/Lernkicker.Commons/Lernkicker.Commons.csproj src/Lernkicker.Commons/
COPY src/Lernkicker.Persistence/Lernkicker.Persistence.csproj src/Lernkicker.Persistence/
COPY src/Lernkicker.Telegram/Lernkicker.Telegram.csproj src/Lernkicker.Telegram/
COPY src/Lernkicker.Contracts/Lernkicker.Contracts.csproj src/Lernkicker.Contracts/
COPY src/Lernkicker.Client/Lernkicker.Client.csproj src/Lernkicker.Client/
COPY src/Lernkicker.Web/Lernkicker.Web.csproj src/Lernkicker.Web/
RUN dotnet restore src/Lernkicker.Web/Lernkicker.Web.csproj -a $TARGETARCH

COPY schema/ schema/
COPY docs/ai-prompt/ docs/ai-prompt/
COPY src/ src/
# Shown on the admin page and in the log; declared after the restore so they don't invalidate its cache.
# Not named VERSION: build args are environment variables, and MSBuild would take that as $(Version).
ARG APP_VERSION=dev
ARG APP_REVISION=
ARG APP_BUILD_DATE=
RUN dotnet publish src/Lernkicker.Web/Lernkicker.Web.csproj -a $TARGETARCH --no-restore -c Release -o /app \
    -p:InformationalVersion=$APP_VERSION -p:SourceRevisionId=$APP_REVISION -p:BuildDate=$APP_BUILD_DATE
# The final image has no shell; create the data folder here so it can be copied with the right owner
RUN mkdir /data

# Chiseled: no shell, no package manager, runs as the non-root user "app" (uid 1654).
# "extra" adds ICU, so the Telegram texts can be formatted in German; the plain image only knows the invariant culture.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra
WORKDIR /app
COPY --from=build /app ./
# Owned by the app user, so a new named volume starts writable (a bind mount still needs chown 1654)
COPY --from=build --chown=1654:1654 /data /data

ENV ASPNETCORE_HTTP_PORTS=8080 \
    Lernkicker__DataPath=/data
VOLUME /data
EXPOSE 8080
ENTRYPOINT ["dotnet", "Lernkicker.Web.dll"]
