# Build context: raiz do repositório (ver docker-compose.yml)
FROM mcr.microsoft.com/dotnet/sdk:10.0.405@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 AS build
WORKDIR /repo

# Restaura primeiro, copiando só os arquivos de projeto, para aproveitar o cache de camadas.
# Nenhum módulo: o worker fala com o core só por HTTP.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Shared/CoreBanking.Auth.Client/*.csproj src/Shared/CoreBanking.Auth.Client/
COPY src/Hosts/CoreBanking.RegulatoryReporting.Worker/*.csproj src/Hosts/CoreBanking.RegulatoryReporting.Worker/
RUN dotnet restore src/Hosts/CoreBanking.RegulatoryReporting.Worker/CoreBanking.RegulatoryReporting.Worker.csproj

COPY src/Shared/CoreBanking.Auth.Client/ src/Shared/CoreBanking.Auth.Client/
COPY src/Hosts/CoreBanking.RegulatoryReporting.Worker/ src/Hosts/CoreBanking.RegulatoryReporting.Worker/
RUN dotnet publish src/Hosts/CoreBanking.RegulatoryReporting.Worker/CoreBanking.RegulatoryReporting.Worker.csproj -c Release -o /app --no-restore

# Sem ASP.NET: a imagem runtime basta para um Generic Host.
FROM mcr.microsoft.com/dotnet/runtime:10.0.16@sha256:5248d1fe87c7a74753b99db96a1509850cd22329285e614a2b58a21956ab785d AS runtime
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
# Argumentos do "docker compose run" vão depois do dll: --reference-date <yyyy-MM-dd>.
ENTRYPOINT ["dotnet", "CoreBanking.RegulatoryReporting.Worker.dll"]
