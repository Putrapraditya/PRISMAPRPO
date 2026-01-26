# Tahap runtime dasar (digunakan saat debug fast mode)
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

# Tahap build — HARUS gunakan SDK
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["PRPO.csproj", "."]
RUN dotnet restore "./PRPO.csproj"
COPY . .
WORKDIR "/src/."
RUN dotnet build "./PRPO.csproj" -c $BUILD_CONFIGURATION -o /app/build

# Tahap publish
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./PRPO.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# Tahap final (production/runtime)
FROM base AS final
WORKDIR /app
EXPOSE 8080
EXPOSE 8081
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "PRPO.dll"]