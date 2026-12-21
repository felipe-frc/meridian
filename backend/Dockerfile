# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY AuroraFx.sln ./
COPY src/Aurora.Domain/Aurora.Domain.csproj src/Aurora.Domain/
COPY src/Aurora.Application/Aurora.Application.csproj src/Aurora.Application/
COPY src/Aurora.Infrastructure/Aurora.Infrastructure.csproj src/Aurora.Infrastructure/
COPY src/Aurora.Api/Aurora.Api.csproj src/Aurora.Api/

RUN dotnet restore src/Aurora.Api/Aurora.Api.csproj

COPY src/ src/

RUN dotnet publish src/Aurora.Api/Aurora.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_EnableDiagnostics=0

COPY --from=build /app/publish .

USER $APP_UID
EXPOSE 8080

ENTRYPOINT ["dotnet", "Aurora.Api.dll"]
