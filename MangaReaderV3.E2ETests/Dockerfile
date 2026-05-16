FROM mcr.microsoft.com/playwright/dotnet:v1.57.0-jammy

# Install .NET 9 SDK
# Using the install script is reliable across distributions
RUN apt-get update && apt-get install -y wget \
    && wget https://dot.net/v1/dotnet-install.sh -O dotnet-install.sh \
    && chmod +x ./dotnet-install.sh \
    && ./dotnet-install.sh --channel 9.0 --install-dir /usr/share/dotnet \
    && rm dotnet-install.sh
