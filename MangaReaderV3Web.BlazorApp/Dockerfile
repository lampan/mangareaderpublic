FROM mcr.microsoft.com/dotnet/aspnet:9.0-alpine AS base
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:9.0-alpine AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

# Copy csproj files and restore
COPY ["MangaReaderV3Web.BlazorApp/MangaReaderV3Web.BlazorApp.csproj", "MangaReaderV3Web.BlazorApp/"]
COPY ["MangaReaderV3Web.BlazorApp.Client/MangaReaderV3Web.BlazorApp.Client.csproj", "MangaReaderV3Web.BlazorApp.Client/"]
RUN dotnet restore "./MangaReaderV3Web.BlazorApp/MangaReaderV3Web.BlazorApp.csproj"

# Copy source and build
COPY MangaReaderV3Web.BlazorApp/ MangaReaderV3Web.BlazorApp/
COPY MangaReaderV3Web.BlazorApp.Client/ MangaReaderV3Web.BlazorApp.Client/
WORKDIR "/src/MangaReaderV3Web.BlazorApp"
RUN dotnet build "./MangaReaderV3Web.BlazorApp.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./MangaReaderV3Web.BlazorApp.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .

ENTRYPOINT ["dotnet", "MangaReaderV3Web.BlazorApp.dll"]
