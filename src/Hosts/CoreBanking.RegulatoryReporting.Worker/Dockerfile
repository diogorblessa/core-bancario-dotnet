# Build context: raiz do repositório (ver docker-compose.yml)
FROM mcr.microsoft.com/dotnet/sdk:11.0.101@sha256:d50f6bd1a60bcc7a16eb0ea542e5663a7ddba5308a35f106c53e5c4465873831 AS build
WORKDIR /repo

# Restaura primeiro, copiando só o arquivo de projeto, para aproveitar o cache de camadas.
# Nenhum módulo: o worker fala com o core só por HTTP.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Hosts/CoreBanking.RegulatoryReporting.Worker/*.csproj src/Hosts/CoreBanking.RegulatoryReporting.Worker/
RUN dotnet restore src/Hosts/CoreBanking.RegulatoryReporting.Worker/CoreBanking.RegulatoryReporting.Worker.csproj

COPY src/Hosts/CoreBanking.RegulatoryReporting.Worker/ src/Hosts/CoreBanking.RegulatoryReporting.Worker/
RUN dotnet publish src/Hosts/CoreBanking.RegulatoryReporting.Worker/CoreBanking.RegulatoryReporting.Worker.csproj -c Release -o /app --no-restore

# Sem ASP.NET: a imagem runtime basta para um Generic Host.
FROM mcr.microsoft.com/dotnet/runtime:10.0.15@sha256:116e9caba2b281671b9157a5ca8d1171ec0868b5cd00272500ab13a6dc384a48 AS runtime
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
# Argumentos do "docker compose run" vão depois do dll: --reference-date <yyyy-MM-dd>.
ENTRYPOINT ["dotnet", "CoreBanking.RegulatoryReporting.Worker.dll"]
