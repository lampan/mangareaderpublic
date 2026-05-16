FROM mcr.microsoft.com/dotnet/aspnet:9.0-alpine AS base
WORKDIR /app
EXPOSE 8080

FROM node:22-alpine AS node-build
WORKDIR /src/MangaReaderV3Web.Htmx
COPY MangaReaderV3Web.Htmx/package.json MangaReaderV3Web.Htmx/package-lock.json* ./
RUN npm ci
# Copy ALL source files so Tailwind v4 can scan .cshtml for utility classes
COPY MangaReaderV3Web.Htmx/ ./
RUN npx @tailwindcss/cli -i ./wwwroot/css/site.css -o ./wwwroot/css/site.min.css --minify

FROM mcr.microsoft.com/dotnet/sdk:9.0-alpine AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["MangaReaderV3Web.Htmx/MangaReaderV3Web.Htmx.csproj", "MangaReaderV3Web.Htmx/"]
# HTMX links generated API client sources from ../MangaReaderV3Web/Generated
COPY ["MangaReaderV3Web/Generated/ClientBase.cs", "MangaReaderV3Web/Generated/"]
COPY ["MangaReaderV3Web/Generated/MangaApiClient.cs", "MangaReaderV3Web/Generated/"]
RUN dotnet restore "./MangaReaderV3Web.Htmx/MangaReaderV3Web.Htmx.csproj"
COPY MangaReaderV3Web.Htmx/ MangaReaderV3Web.Htmx/
COPY MangaReaderV3Web/Generated/ MangaReaderV3Web/Generated/
# Copy built CSS from node stage (overwrite the unbuilt one)
COPY --from=node-build /src/MangaReaderV3Web.Htmx/wwwroot/css/site.min.css MangaReaderV3Web.Htmx/wwwroot/css/site.min.css
WORKDIR "/src/MangaReaderV3Web.Htmx"
RUN dotnet build "./MangaReaderV3Web.Htmx.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./MangaReaderV3Web.Htmx.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .

ENTRYPOINT ["dotnet", "MangaReaderV3Web.Htmx.dll"]
