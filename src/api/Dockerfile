# Used by infra/vps/compose.yml. Local development and tests run without Docker (no Docker on the dev server).
# Build context: src/api   ->   docker build -t platform-api -f Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.* Directory.Packages.props Platform.slnx ./
COPY src ./src
RUN dotnet publish src/Platform.Api/Platform.Api.csproj -c Release -o /app/publish --no-self-contained

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish ./
# Empty, app-owned folders: a named volume mounted here (uploads, prelaunch dev outbox) starts with this owner, so the
# non-root user can write while the rest of the filesystem stays read-only (infra/vps/compose.yml).
RUN mkdir -p /var/lib/masar/uploads /var/lib/masar/dev-outbox /var/lib/masar/dp-keys && chown -R $APP_UID:$APP_UID /var/lib/masar \
 && chmod 700 /var/lib/masar/dp-keys   # Data Protection key ring (p10 m4 T5-6): plain XML, only the app user may read it
USER $APP_UID
# Connection strings arrive as ConnectionStrings__Default etc. from the platform's secret store, never from the image.
ENTRYPOINT ["dotnet", "Platform.Api.dll"]
