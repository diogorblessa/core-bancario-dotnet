# Build context: raiz do repositório (ver docker-compose.yml)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo

# Restaura primeiro, copiando só os arquivos de projeto, para aproveitar o cache de camadas
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Modules/Ledger/CoreBanking.Ledger.Domain/*.csproj src/Modules/Ledger/CoreBanking.Ledger.Domain/
COPY src/Modules/Ledger/CoreBanking.Ledger.Application/*.csproj src/Modules/Ledger/CoreBanking.Ledger.Application/
COPY src/Modules/Ledger/CoreBanking.Ledger.Infrastructure/*.csproj src/Modules/Ledger/CoreBanking.Ledger.Infrastructure/
COPY src/Modules/Ledger/CoreBanking.Ledger.Contracts/*.csproj src/Modules/Ledger/CoreBanking.Ledger.Contracts/
COPY src/Modules/Reconciliation/CoreBanking.Reconciliation.Domain/*.csproj src/Modules/Reconciliation/CoreBanking.Reconciliation.Domain/
COPY src/Modules/Reconciliation/CoreBanking.Reconciliation.Application/*.csproj src/Modules/Reconciliation/CoreBanking.Reconciliation.Application/
COPY src/Modules/Reconciliation/CoreBanking.Reconciliation.Infrastructure/*.csproj src/Modules/Reconciliation/CoreBanking.Reconciliation.Infrastructure/
COPY src/Modules/Reconciliation/CoreBanking.Reconciliation.Contracts/*.csproj src/Modules/Reconciliation/CoreBanking.Reconciliation.Contracts/
COPY src/Hosts/CoreBanking.Api/*.csproj src/Hosts/CoreBanking.Api/
RUN dotnet restore src/Hosts/CoreBanking.Api/CoreBanking.Api.csproj

COPY src/ src/
RUN dotnet publish src/Hosts/CoreBanking.Api/CoreBanking.Api.csproj -c Release -o /app --no-restore

# Migrations bundles: one executable per module that applies its migrations and exits.
# The startup project is Infrastructure, which has the design-time DbContext factory.
FROM build AS migrator-build
COPY .config/dotnet-tools.json .config/
RUN dotnet tool restore
RUN dotnet ef migrations bundle     --project src/Modules/Ledger/CoreBanking.Ledger.Infrastructure     --startup-project src/Modules/Ledger/CoreBanking.Ledger.Infrastructure     --configuration Release     --output /bundle/ledger-migrator
RUN dotnet ef migrations bundle     --project src/Modules/Reconciliation/CoreBanking.Reconciliation.Infrastructure     --startup-project src/Modules/Reconciliation/CoreBanking.Reconciliation.Infrastructure     --configuration Release     --output /bundle/reconciliation-migrator

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS migrator
WORKDIR /app
COPY --from=migrator-build /bundle/ledger-migrator .
USER $APP_UID
# Shell form so the connection string comes from the same variable the API reads.
ENTRYPOINT ["/bin/sh", "-c", "exec ./ledger-migrator --connection \"$ConnectionStrings__Ledger\""]

# Same as above for the reconciliation module, which has its own migrations and connection string.
FROM mcr.microsoft.com/dotnet/runtime:10.0 AS reconciliation-migrator
WORKDIR /app
COPY --from=migrator-build /bundle/reconciliation-migrator .
USER $APP_UID
ENTRYPOINT ["/bin/sh", "-c", "exec ./reconciliation-migrator --connection \"$ConnectionStrings__Reconciliation\""]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "CoreBanking.Api.dll"]
