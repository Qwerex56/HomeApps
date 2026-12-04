# Build from the repository root: docker build -f src/Accounts/Accounts.Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ src/
RUN --mount=type=cache,id=homeapps-nuget,target=/root/.nuget/packages dotnet publish src/Accounts/Accounts.Api/Accounts.Api.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish .
# The avatars volume is mounted here; created now so it belongs to the app user.
RUN mkdir -p /var/data/avatars && chown -R $APP_UID /var/data
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Accounts.Api.dll"]
