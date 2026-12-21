# Stage 1: Build React SPA assets
FROM node:22-alpine@sha256:83d923b3c7447fd998cbada9d918d67f64efc7375a104f4ce681f0e8cd496400 AS web-build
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
FROM mcr.microsoft.com/dotnet/aspnet:11.0@sha256:5cc5fe85eb117efd296c76547c44d24ff2aea1e90000a881f0a1c15748efda60 AS final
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
