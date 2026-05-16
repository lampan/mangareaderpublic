FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# Copy the csproj and restore dependencies
COPY ["MangaReaderV3Web/MangaReaderV3Web.csproj", "MangaReaderV3Web/"]
RUN dotnet restore "MangaReaderV3Web/MangaReaderV3Web.csproj"

# Copy the entire project and build it
COPY MangaReaderV3Web/ MangaReaderV3Web/
WORKDIR "/src/MangaReaderV3Web"
RUN dotnet build "MangaReaderV3Web.csproj" -c Release -o /app/build

# Publish the application
FROM build AS publish
RUN dotnet publish "MangaReaderV3Web.csproj" -c Release -o /app/publish

# Build the runtime image using nginx with Brotli support
FROM fholzer/nginx-brotli:latest AS final
WORKDIR /usr/share/nginx/html

# Remove the default Nginx static assets
RUN rm -rf ./*

# Copy the build output to Nginx html folder
COPY --from=publish /app/publish/wwwroot .

# Copy custom Nginx configuration
COPY MangaReaderV3Web/nginx.conf /etc/nginx/nginx.conf

# Expose port 80
EXPOSE 80

# Start Nginx (base image has nginx as entrypoint, so just pass args)
CMD ["-g", "daemon off;"] 