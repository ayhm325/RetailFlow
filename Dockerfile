# Stage 1: Build React SPA assets
FROM node:26-alpine@sha256:5f34ae846dc28d3666d2929d94301a3cf79ca946c36f467525ee869dfb171e33 AS web-build
WORKDIR /src/web
COPY web/package.json web/package-lock.json ./
RUN npm ci --ignore-scripts
COPY web/ ./
RUN npm run build

# Stage 2: Restore and publish .NET 10 Product Host
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e AS dotnet-build
WORKDIR /src
COPY global.json RetailFlow.slnx ./
COPY src/RetailFlow.Domain/RetailFlow.Domain.csproj src/RetailFlow.Domain/
COPY src/RetailFlow.Domain/packages.lock.json src/RetailFlow.Domain/
COPY src/RetailFlow.Application/RetailFlow.Application.csproj src/RetailFlow.Application/
COPY src/RetailFlow.Application/packages.lock.json src/RetailFlow.Application/
COPY src/RetailFlow.Infrastructure/RetailFlow.Infrastructure.csproj src/RetailFlow.Infrastructure/
COPY src/RetailFlow.Infrastructure/packages.lock.json src/RetailFlow.Infrastructure/
COPY src/RetailFlow.Api/RetailFlow.Api.csproj src/RetailFlow.Api/
COPY src/RetailFlow.Api/packages.lock.json src/RetailFlow.Api/
RUN dotnet restore src/RetailFlow.Api/RetailFlow.Api.csproj --locked-mode

COPY src/ src/
RUN dotnet publish src/RetailFlow.Api/RetailFlow.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

# Stage 3: Minimal non-root runtime image
FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4 AS final
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=dotnet-build /app/publish ./
COPY --from=web-build /src/web/dist ./wwwroot

ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_URLS=https://+:8443

EXPOSE 8443
USER app

ENTRYPOINT ["dotnet", "RetailFlow.Api.dll"]
