FROM mcr.microsoft.com/devcontainers/dotnet:9.0

# Install SkiaSharp native dependencies and postgresql-client
RUN apt-get update && export DEBIAN_FRONTEND=noninteractive \
    && apt-get -y install --no-install-recommends \
    libfontconfig1 \
    libfreetype6 \
    libpng16-16 \
    libjpeg62-turbo \
    postgresql-client

# Install Playwright system dependencies
RUN npx playwright install-deps

# Install Playwright .NET tool
RUN dotnet tool install --global Microsoft.Playwright.CLI || true
ENV PATH="$PATH:/root/.dotnet/tools"
