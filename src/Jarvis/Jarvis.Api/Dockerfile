# Build from the repository root: docker build -f src/Jarvis/Jarvis.Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ src/
RUN --mount=type=cache,id=homeapps-nuget,target=/root/.nuget/packages dotnet publish src/Jarvis/Jarvis.Api/Jarvis.Api.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish .
# Data Protection keys (the saved model API key); mount a volume here so they survive a new container.
RUN mkdir -p /app/.keys && chown "$APP_UID" /app/.keys
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Jarvis.Api.dll"]
