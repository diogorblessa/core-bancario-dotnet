# Build context: raiz do repositório (ver docker-compose.yml)
FROM mcr.microsoft.com/dotnet/sdk:11.0.101@sha256:d50f6bd1a60bcc7a16eb0ea542e5663a7ddba5308a35f106c53e5c4465873831 AS build
WORKDIR /repo

# Restaura primeiro, copiando só os arquivos de projeto, para aproveitar o cache de camadas.
# Do ledger, só o Contracts: o serviço recebe os dados dele pelo RabbitMQ.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Modules/Ledger/CoreBanking.Ledger.Contracts/*.csproj src/Modules/Ledger/CoreBanking.Ledger.Contracts/
COPY src/Modules/Reconciliation/CoreBanking.Reconciliation.Domain/*.csproj src/Modules/Reconciliation/CoreBanking.Reconciliation.Domain/
COPY src/Modules/Reconciliation/CoreBanking.Reconciliation.Application/*.csproj src/Modules/Reconciliation/CoreBanking.Reconciliation.Application/
COPY src/Modules/Reconciliation/CoreBanking.Reconciliation.Infrastructure/*.csproj src/Modules/Reconciliation/CoreBanking.Reconciliation.Infrastructure/
COPY src/Modules/Reconciliation/CoreBanking.Reconciliation.Contracts/*.csproj src/Modules/Reconciliation/CoreBanking.Reconciliation.Contracts/
COPY src/Hosts/CoreBanking.Reconciliation.Service/*.csproj src/Hosts/CoreBanking.Reconciliation.Service/
RUN dotnet restore src/Hosts/CoreBanking.Reconciliation.Service/CoreBanking.Reconciliation.Service.csproj

COPY src/Modules/Ledger/CoreBanking.Ledger.Contracts/ src/Modules/Ledger/CoreBanking.Ledger.Contracts/
COPY src/Modules/Reconciliation/ src/Modules/Reconciliation/
COPY src/Hosts/CoreBanking.Reconciliation.Service/ src/Hosts/CoreBanking.Reconciliation.Service/
RUN dotnet publish src/Hosts/CoreBanking.Reconciliation.Service/CoreBanking.Reconciliation.Service.csproj -c Release -o /app --no-restore

# Migrations bundle: an executable that applies the reconciliation's migrations and exits.
# The startup project is Infrastructure, which has the design-time DbContext factory.
FROM build AS migrator-build
COPY .config/dotnet-tools.json .config/
RUN dotnet tool restore
RUN dotnet ef migrations bundle     --project src/Modules/Reconciliation/CoreBanking.Reconciliation.Infrastructure     --startup-project src/Modules/Reconciliation/CoreBanking.Reconciliation.Infrastructure     --configuration Release     --output /bundle/reconciliation-migrator

FROM mcr.microsoft.com/dotnet/runtime:10.0.15@sha256:116e9caba2b281671b9157a5ca8d1171ec0868b5cd00272500ab13a6dc384a48 AS migrator
WORKDIR /app
COPY --from=migrator-build /bundle/reconciliation-migrator .
USER $APP_UID
# Shell form so the connection string comes from the same variable the service reads.
ENTRYPOINT ["/bin/sh", "-c", "exec ./reconciliation-migrator --connection \"$ConnectionStrings__Reconciliation\""]

FROM mcr.microsoft.com/dotnet/aspnet:10.0.15@sha256:446dbac5f41166b69462c29c109999b5bfc893993c4fe112cfe4a25e953272c5 AS runtime
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "CoreBanking.Reconciliation.Service.dll"]
