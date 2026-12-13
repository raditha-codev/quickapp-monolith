# Build context: repository root (see docker-compose.yml).
# Requires the shared-contracts submodule: git submodule update --init

FROM node:22-alpine AS client
WORKDIR /client
COPY ["quickapp.client/package.json", "quickapp.client/package-lock.json", "./"]
RUN npm ci --no-audit --no-fund
COPY ["quickapp.client/", "./"]
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["QuickApp.Server/QuickApp.Server.csproj", "QuickApp.Server/"]
COPY ["QuickApp.Core/QuickApp.Core.csproj", "QuickApp.Core/"]
COPY ["external/quickapp-microservices/src/Shared/Shared.Contracts/Shared.Contracts.csproj", "external/quickapp-microservices/src/Shared/Shared.Contracts/"]
# The Angular client is built in the "client" stage, so drop the Visual Studio JavaScript project reference.
RUN dotnet remove QuickApp.Server/QuickApp.Server.csproj reference ../quickapp.client/quickapp.client.esproj \
    && dotnet restore QuickApp.Server/QuickApp.Server.csproj
COPY ["QuickApp.Server/", "QuickApp.Server/"]
COPY ["QuickApp.Core/", "QuickApp.Core/"]
COPY ["external/quickapp-microservices/src/Shared/Shared.Contracts/", "external/quickapp-microservices/src/Shared/Shared.Contracts/"]
# Copy the client bundle before publishing so MapStaticAssets includes it in the static assets manifest.
COPY --from=client /client/dist/quickapp.client/browser QuickApp.Server/wwwroot/
RUN dotnet remove QuickApp.Server/QuickApp.Server.csproj reference ../quickapp.client/quickapp.client.esproj \
    && dotnet publish QuickApp.Server/QuickApp.Server.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
RUN mkdir -p /app/data /app/Logs && chown -R $APP_UID /app/data /app/Logs
COPY --from=build /app/publish .
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DatabaseProvider=Sqlite \
    ConnectionStrings__DefaultConnection="Data Source=/app/data/quickapp.db"
EXPOSE 8080
VOLUME ["/app/data"]
ENTRYPOINT ["dotnet", "QuickApp.Server.dll"]
