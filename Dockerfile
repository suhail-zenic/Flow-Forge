# syntax=docker/dockerfile:1

# ---------- 1. Build the React app ----------
FROM node:22-alpine AS web
WORKDIR /web
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY frontend/ ./
RUN npm run build

# ---------- 2. Build and publish the API ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
# Restore first so the dependency layer is cached between code changes.
COPY backend/global.json backend/Directory.Build.props ./
COPY backend/src/FlowForge.Core/FlowForge.Core.csproj src/FlowForge.Core/
COPY backend/src/FlowForge.Infrastructure/FlowForge.Infrastructure.csproj src/FlowForge.Infrastructure/
COPY backend/src/FlowForge.Api/FlowForge.Api.csproj src/FlowForge.Api/
RUN dotnet restore src/FlowForge.Api/FlowForge.Api.csproj
COPY backend/src/ src/
RUN dotnet publish src/FlowForge.Api/FlowForge.Api.csproj -c Release -o /app --no-restore

# ---------- 3. Runtime: one container serves the API, the SignalR hub and the UI ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /app ./
COPY --from=web /web/dist ./wwwroot

ENV ASPNETCORE_HTTP_PORTS=8080 \
    ConnectionStrings__FlowForge="Data Source=/data/flowforge.db"

RUN mkdir -p /data && chown "$APP_UID" /data
VOLUME /data
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "FlowForge.Api.dll"]
