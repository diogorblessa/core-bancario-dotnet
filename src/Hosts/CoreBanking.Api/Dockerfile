# Build context: raiz do repositório (ver docker-compose.yml)
FROM mcr.microsoft.com/dotnet/sdk:11.0.101@sha256:d50f6bd1a60bcc7a16eb0ea542e5663a7ddba5308a35f106c53e5c4465873831 AS build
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

FROM mcr.microsoft.com/dotnet/runtime:10.0.15@sha256:116e9caba2b281671b9157a5ca8d1171ec0868b5cd00272500ab13a6dc384a48 AS migrator
WORKDIR /app
COPY --from=migrator-build /bundle/ledger-migrator .
USER $APP_UID
# Shell form so the connection string comes from the same variable the API reads.
ENTRYPOINT ["/bin/sh", "-c", "exec ./ledger-migrator --connection \"$ConnectionStrings__Ledger\""]

FROM mcr.microsoft.com/dotnet/runtime:10.0.15@sha256:116e9caba2b281671b9157a5ca8d1171ec0868b5cd00272500ab13a6dc384a48 AS credit-migrator
WORKDIR /app
COPY --from=migrator-build /bundle/credit-migrator .
USER $APP_UID
ENTRYPOINT ["/bin/sh", "-c", "exec ./credit-migrator --connection \"$ConnectionStrings__Credit\""]

FROM mcr.microsoft.com/dotnet/aspnet:10.0.15@sha256:446dbac5f41166b69462c29c109999b5bfc893993c4fe112cfe4a25e953272c5 AS runtime
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "CoreBanking.Api.dll"]
