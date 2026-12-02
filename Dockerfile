FROM node:24-alpine AS frontend-build
WORKDIR /src/frontend

COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci

COPY frontend/index.html frontend/tsconfig.app.json frontend/tsconfig.node.json frontend/vite.config.ts ./
COPY frontend/public ./public
COPY frontend/src ./src
RUN npx tsc -b tsconfig.app.json && npx vite build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend-build
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1
WORKDIR /src/backend

COPY .editorconfig /src/.editorconfig
COPY backend/.editorconfig backend/global.json backend/Directory.Build.props backend/Directory.Packages.props ./
COPY backend/src/Lectern.Contracts/Lectern.Contracts.csproj src/Lectern.Contracts/
COPY backend/src/Lectern.Api/Lectern.Api.csproj src/Lectern.Api/
RUN dotnet restore src/Lectern.Api/Lectern.Api.csproj

COPY backend/src/Lectern.Contracts/ src/Lectern.Contracts/
COPY backend/src/Lectern.Api/ src/Lectern.Api/
RUN dotnet publish src/Lectern.Api/Lectern.Api.csproj --no-restore --configuration Release --output /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    ASPNETCORE_HTTP_PORTS=8080
WORKDIR /app

RUN mkdir -p /data/keys && chown $APP_UID:$APP_UID /data/keys

COPY --from=backend-build /app/publish ./
COPY --from=frontend-build /src/frontend/dist ./wwwroot

USER $APP_UID
EXPOSE 8080

HEALTHCHECK --interval=15s --timeout=5s --start-period=15s --retries=3 \
  CMD ["dotnet", "Lectern.Api.dll", "--healthcheck"]

ENTRYPOINT ["dotnet", "Lectern.Api.dll"]
