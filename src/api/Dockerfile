# FOR THE FUTURE CLOUD DEPLOYMENT ONLY. Local development and tests run without Docker (no Docker on the dev server).
# Build context: src/api   ->   docker build -t platform-api -f Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props Platform.slnx ./
COPY src ./src
RUN dotnet publish src/Platform.Api/Platform.Api.csproj -c Release -o /app/publish --no-self-contained

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish ./
USER $APP_UID
# Connection strings arrive as ConnectionStrings__Default etc. from the platform's secret store, never from the image.
ENTRYPOINT ["dotnet", "Platform.Api.dll"]
