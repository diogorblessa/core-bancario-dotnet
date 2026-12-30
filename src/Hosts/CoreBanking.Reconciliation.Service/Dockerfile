# Build context: raiz do repositório (ver docker-compose.yml)
FROM mcr.microsoft.com/dotnet/sdk:10.0.405@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 AS build
WORKDIR /repo

# Restaura primeiro, copiando só os arquivos de projeto, para aproveitar o cache de camadas.
# Do ledger, só o Contracts: o serviço recebe os dados dele pelo RabbitMQ.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Modules/Ledger/CoreBanking.Ledger.Contracts/*.csproj src/Modules/Ledger/CoreBanking.Ledger.Contracts/
COPY src/Modules/Reconciliation/CoreBanking.Reconciliation.Domain/*.csproj src/Modules/Reconciliation/CoreBanking.Reconciliation.Domain/
COPY src/Modules/Reconciliation/CoreBanking.Reconciliation.Application/*.csproj src/Modules/Reconciliation/CoreBanking.Reconciliation.Application/
COPY src/Modules/Reconciliation/CoreBanking.Reconciliation.Infrastructure/*.csproj src/Modules/Reconciliation/CoreBanking.Reconciliation.Infrastructure/
COPY src/Modules/Reconciliation/CoreBanking.Reconciliation.Contracts/*.csproj src/Modules/Reconciliation/CoreBanking.Reconciliation.Contracts/
COPY src/Shared/CoreBanking.Hosting/*.csproj src/Shared/CoreBanking.Hosting/
COPY src/Hosts/CoreBanking.Reconciliation.Service/*.csproj src/Hosts/CoreBanking.Reconciliation.Service/
RUN dotnet restore src/Hosts/CoreBanking.Reconciliation.Service/CoreBanking.Reconciliation.Service.csproj

COPY src/Modules/Ledger/CoreBanking.Ledger.Contracts/ src/Modules/Ledger/CoreBanking.Ledger.Contracts/
COPY src/Modules/Reconciliation/ src/Modules/Reconciliation/
COPY src/Shared/CoreBanking.Hosting/ src/Shared/CoreBanking.Hosting/
COPY src/Hosts/CoreBanking.Reconciliation.Service/ src/Hosts/CoreBanking.Reconciliation.Service/
RUN dotnet publish src/Hosts/CoreBanking.Reconciliation.Service/CoreBanking.Reconciliation.Service.csproj -c Release -o /app --no-restore

# Migrations bundle: an executable that applies the reconciliation's migrations and exits.
# The startup project is Infrastructure, which has the design-time DbContext factory.
FROM build AS migrator-build
COPY .config/dotnet-tools.json .config/
RUN dotnet tool restore
RUN dotnet ef migrations bundle     --project src/Modules/Reconciliation/CoreBanking.Reconciliation.Infrastructure     --startup-project src/Modules/Reconciliation/CoreBanking.Reconciliation.Infrastructure     --configuration Release     --output /bundle/reconciliation-migrator

FROM mcr.microsoft.com/dotnet/runtime:10.0.16@sha256:5248d1fe87c7a74753b99db96a1509850cd22329285e614a2b58a21956ab785d AS migrator
# The CAs of Amazon RDS, so the connection to it can check the certificate. No effect on other servers.
COPY certs/rds-us-east-1.crt /usr/local/share/ca-certificates/
RUN update-ca-certificates
WORKDIR /app
COPY --from=migrator-build /bundle/reconciliation-migrator .
USER $APP_UID
# Shell form so the connection string comes from the same variable the service reads.
ENTRYPOINT ["/bin/sh", "-c", "exec ./reconciliation-migrator --connection \"$ConnectionStrings__Reconciliation\""]

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16@sha256:482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb AS runtime
COPY certs/rds-us-east-1.crt /usr/local/share/ca-certificates/
RUN update-ca-certificates
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "CoreBanking.Reconciliation.Service.dll"]
