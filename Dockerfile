# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/CafeHub.Domain/CafeHub.Domain.csproj src/CafeHub.Domain/
COPY src/CafeHub.Application/CafeHub.Application.csproj src/CafeHub.Application/
COPY src/CafeHub.Infrastructure/CafeHub.Infrastructure.csproj src/CafeHub.Infrastructure/
COPY src/CafeHub.WebApi/CafeHub.WebApi.csproj src/CafeHub.WebApi/
RUN dotnet restore src/CafeHub.WebApi/CafeHub.WebApi.csproj

COPY src/ src/
COPY database/scripts/NormalizeTenantUserEmail.Backfill.sql database/scripts/
RUN dotnet publish src/CafeHub.WebApi/CafeHub.WebApi.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

ARG VCS_REF=unknown
ARG VCS_URL=https://github.com/Cafe-Sass/CafeHub-Backend
LABEL org.opencontainers.image.revision="${VCS_REF}" \
      org.opencontainers.image.source="${VCS_URL}"

WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080

# Program.cs derives the media root as <content root>/../private/media, so the
# runtime user must own that directory for a mounted volume to be writable.
RUN mkdir -p /private/media && chown -R $APP_UID:$APP_UID /private/media

COPY --from=build /app/publish .

USER $APP_UID

ENTRYPOINT ["dotnet", "CafeHub.WebApi.dll"]

# No curl/wget in the runtime image: bash /dev/tcp keeps the image size unchanged.
HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
    CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080; printf 'GET /health/live HTTP/1.0\\r\\n\\r\\n' >&3; grep -q '200 OK' <&3"]
