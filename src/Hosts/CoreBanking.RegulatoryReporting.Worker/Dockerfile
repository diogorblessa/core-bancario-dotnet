# Build context: raiz do repositório (ver docker-compose.yml)
FROM mcr.microsoft.com/dotnet/sdk:10.0.404@sha256:cf3f65c82e25016f002204a1940137934f5a368b4fa7084b6b744b08a4832eff AS build
WORKDIR /repo

# Restaura primeiro, copiando só o arquivo de projeto, para aproveitar o cache de camadas.
# Nenhum módulo: o worker fala com o core só por HTTP.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Hosts/CoreBanking.RegulatoryReporting.Worker/*.csproj src/Hosts/CoreBanking.RegulatoryReporting.Worker/
RUN dotnet restore src/Hosts/CoreBanking.RegulatoryReporting.Worker/CoreBanking.RegulatoryReporting.Worker.csproj

COPY src/Hosts/CoreBanking.RegulatoryReporting.Worker/ src/Hosts/CoreBanking.RegulatoryReporting.Worker/
RUN dotnet publish src/Hosts/CoreBanking.RegulatoryReporting.Worker/CoreBanking.RegulatoryReporting.Worker.csproj -c Release -o /app --no-restore

# Sem ASP.NET: a imagem runtime basta para um Generic Host.
FROM mcr.microsoft.com/dotnet/runtime:11.0.1@sha256:1799541dc189be2b0f17890bfa9900572769342657518de4d0fc2ceba36e76c1 AS runtime
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
# Argumentos do "docker compose run" vão depois do dll: --reference-date <yyyy-MM-dd>.
ENTRYPOINT ["dotnet", "CoreBanking.RegulatoryReporting.Worker.dll"]
