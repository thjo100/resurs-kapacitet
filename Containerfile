# Resurs & Kapacitet – en container med .NET-backend som även serverar Vue-frontenden.
#
# Färdiga images byggs i CI och publiceras på ghcr.io (se README). Bygg själv bara för utveckling:
#   podman build --format docker -t resurs-kapacitet .
#   podman build --format docker --build-arg VARIANT=rootless --build-arg RUN_AS=root -t resurs-kapacitet:rootless .
#
# Två varianter:
#   standard  – appen kör som användaren "app" (uid 1654) i containern. För Podman som root och Docker.
#   rootless  – appen kör som root i containern, vilket i rootless Podman är din egen användare på värden.
#               Filer i bind-monterade kataloger (t.ex. backuper) ägs då av dig. Vägrar starta under riktig root.

# ---------- Frontend (Vue 3 + Vite) ----------
FROM docker.io/library/node:22-alpine AS frontend
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json frontend/.npmrc ./
RUN npm ci --no-audit --no-fund
COPY frontend/ ./
RUN npm run build

# ---------- Backend (.NET 10) ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /src
COPY backend/src/ResursKapacitet.Api/ResursKapacitet.Api.csproj backend/src/ResursKapacitet.Api/
RUN dotnet restore backend/src/ResursKapacitet.Api/ResursKapacitet.Api.csproj
COPY backend/src/ backend/src/
RUN dotnet publish backend/src/ResursKapacitet.Api/ResursKapacitet.Api.csproj \
      -c Release -o /app --no-restore /p:UseAppHost=false

# ---------- Runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
ARG APP_VERSION=""
ARG GIT_SHA=""
ARG BUILD_DATE=""
ARG VARIANT=standard
ARG RUN_AS=app
LABEL org.opencontainers.image.title="Resurs & Kapacitet" \
      org.opencontainers.image.description="Resurs- och kapacitetsplanering för systemutvecklingsteam" \
      org.opencontainers.image.version="${APP_VERSION}" \
      org.opencontainers.image.revision="${GIT_SHA}" \
      org.opencontainers.image.created="${BUILD_DATE}" \
      org.opencontainers.image.source="https://github.com/thjo100/resurs-kapacitet" \
      se.resurs-kapacitet.variant="${VARIANT}" \
      se.resurs-kapacitet.cli="1"

ENV ASPNETCORE_HTTP_PORTS=8080 \
    DATA_DIR=/data \
    TZ=Europe/Stockholm \
    APP_VERSION=${APP_VERSION} \
    GIT_SHA=${GIT_SHA} \
    BUILD_DATE=${BUILD_DATE} \
    RK_VARIANT=${VARIANT}

WORKDIR /app
COPY --from=backend /app ./
COPY --from=frontend /src/frontend/dist ./wwwroot

USER root
# /backups är monteringspunkt för nattliga backuper från en katalog på värden (BACKUP_DIR=/backups).
RUN mkdir -p /data /backups && chown "$APP_UID":"$APP_UID" /data /backups
USER ${RUN_AS}

VOLUME /data
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 \
  CMD ["dotnet", "ResursKapacitet.Api.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "ResursKapacitet.Api.dll"]
