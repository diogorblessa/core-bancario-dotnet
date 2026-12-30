# Build context: raiz do repositório (ver docker-compose.yml)
FROM mcr.microsoft.com/dotnet/sdk:10.0.405@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 AS build
WORKDIR /repo

# Restaura primeiro, copiando só os arquivos de projeto, para aproveitar o cache de camadas
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Modules/Ledger/CoreBanking.Ledger.Domain/*.csproj src/Modules/Ledger/CoreBanking.Ledger.Domain/
COPY src/Modules/Ledger/CoreBanking.Ledger.Application/*.csproj src/Modules/Ledger/CoreBanking.Ledger.Application/
COPY src/Modules/Ledger/CoreBanking.Ledger.Infrastructure/*.csproj src/Modules/Ledger/CoreBanking.Ledger.Infrastructure/
COPY src/Modules/Ledger/CoreBanking.Ledger.Contracts/*.csproj src/Modules/Ledger/CoreBanking.Ledger.Contracts/
COPY src/Modules/Credit/CoreBanking.Credit.Domain/*.csproj src/Modules/Credit/CoreBanking.Credit.Domain/
COPY src/Modules/Credit/CoreBanking.Credit.Application/*.csproj src/Modules/Credit/CoreBanking.Credit.Application/
COPY src/Modules/Credit/CoreBanking.Credit.Infrastructure/*.csproj src/Modules/Credit/CoreBanking.Credit.Infrastructure/
COPY src/Modules/Credit/CoreBanking.Credit.Contracts/*.csproj src/Modules/Credit/CoreBanking.Credit.Contracts/
COPY src/Shared/CoreBanking.Hosting/*.csproj src/Shared/CoreBanking.Hosting/
COPY src/Hosts/CoreBanking.Api/*.csproj src/Hosts/CoreBanking.Api/
RUN dotnet restore src/Hosts/CoreBanking.Api/CoreBanking.Api.csproj

COPY src/ src/
RUN dotnet publish src/Hosts/CoreBanking.Api/CoreBanking.Api.csproj -c Release -o /app --no-restore

# Migrations bundles: one executable per module, which applies that module's migrations and exits.
# The startup project is Infrastructure, which has the design-time DbContext factory.
FROM build AS migrator-build
COPY .config/dotnet-tools.json .config/
RUN dotnet tool restore
RUN dotnet ef migrations bundle     --project src/Modules/Ledger/CoreBanking.Ledger.Infrastructure     --startup-project src/Modules/Ledger/CoreBanking.Ledger.Infrastructure     --configuration Release     --output /bundle/ledger-migrator
RUN dotnet ef migrations bundle     --project src/Modules/Credit/CoreBanking.Credit.Infrastructure     --startup-project src/Modules/Credit/CoreBanking.Credit.Infrastructure     --configuration Release     --output /bundle/credit-migrator

FROM mcr.microsoft.com/dotnet/runtime:10.0.16@sha256:5248d1fe87c7a74753b99db96a1509850cd22329285e614a2b58a21956ab785d AS migrator
# The CAs of Amazon RDS, so the connection to it can check the certificate. No effect on other servers.
COPY certs/rds-us-east-1.crt /usr/local/share/ca-certificates/
RUN update-ca-certificates
WORKDIR /app
COPY --from=migrator-build /bundle/ledger-migrator .
USER $APP_UID
# Shell form so the connection string comes from the same variable the API reads.
ENTRYPOINT ["/bin/sh", "-c", "exec ./ledger-migrator --connection \"$ConnectionStrings__Ledger\""]

FROM mcr.microsoft.com/dotnet/runtime:10.0.16@sha256:5248d1fe87c7a74753b99db96a1509850cd22329285e614a2b58a21956ab785d AS credit-migrator
COPY certs/rds-us-east-1.crt /usr/local/share/ca-certificates/
RUN update-ca-certificates
WORKDIR /app
COPY --from=migrator-build /bundle/credit-migrator .
USER $APP_UID
ENTRYPOINT ["/bin/sh", "-c", "exec ./credit-migrator --connection \"$ConnectionStrings__Credit\""]

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16@sha256:482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb AS runtime
COPY certs/rds-us-east-1.crt /usr/local/share/ca-certificates/
RUN update-ca-certificates
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "CoreBanking.Api.dll"]
