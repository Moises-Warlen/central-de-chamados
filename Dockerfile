FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /codigo
COPY src/CentralChamados.Web/CentralChamados.Web.csproj src/CentralChamados.Web/
RUN dotnet restore src/CentralChamados.Web
COPY src/ src/
RUN dotnet publish src/CentralChamados.Web -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "CentralChamados.Web.dll"]
