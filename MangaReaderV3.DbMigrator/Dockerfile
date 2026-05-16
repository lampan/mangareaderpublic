# See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

# This stage is used when running from VS in fast mode (Default for Debug configuration)
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS base
WORKDIR /app

# This stage is used to build the service project
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["MangaReaderV3.DbMigrator/MangaReaderV3.DbMigrator.csproj", "MangaReaderV3.DbMigrator/"]
COPY ["MangaReaderV3API/MangaReaderV3API.csproj", "MangaReaderV3API/"]
RUN dotnet restore "./MangaReaderV3.DbMigrator/MangaReaderV3.DbMigrator.csproj"
COPY MangaReaderV3.DbMigrator/ MangaReaderV3.DbMigrator/
COPY MangaReaderV3API/ MangaReaderV3API/
WORKDIR "/src/MangaReaderV3.DbMigrator"
RUN dotnet build "./MangaReaderV3.DbMigrator.csproj" -c $BUILD_CONFIGURATION -o /app/build

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./MangaReaderV3.DbMigrator.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "MangaReaderV3.DbMigrator.dll"]
