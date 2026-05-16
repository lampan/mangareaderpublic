param (
    [int]$Port = 5000
)

# Create necessary directories
$generatedDir = ".\Generated"
$tsDir = ".\wwwroot\ts"

if (-not (Test-Path $generatedDir)) {
    New-Item -ItemType Directory -Force -Path $generatedDir
}

if (-not (Test-Path $tsDir)) {
    New-Item -ItemType Directory -Force -Path $tsDir
}

Write-Host "Generating C# client using port $Port..."
dotnet tool install --global NSwag.ConsoleCore
nswag openapi2csclient /input:http://localhost:$Port/api-docs/v1/swagger.json /output:Generated/MangaApiClient.cs /namespace:MangaReaderV3Web.Generated /clientBaseClass:ClientBase /useHttpClientCreationMethod:true /generateClientInterfaces:true /clientBaseInterface:IClientBase /generateDtoTypes:true /injectHttpClient:true

Write-Host "Generating TypeScript client..."
nswag openapi2tsclient /input:http://localhost:$Port/api-docs/v1/swagger.json /output:wwwroot/ts/mangaApiClient.ts /generateClientInterfaces:true /typeScriptVersion:5.0

# Copy generated C# client to Blazor Web App Client project
$blazorClientDir = "..\MangaReaderV3Web.BlazorApp.Client\Generated"
if (-not (Test-Path $blazorClientDir)) {
    New-Item -ItemType Directory -Force -Path $blazorClientDir
}
Copy-Item -Path "Generated\MangaApiClient.cs" -Destination $blazorClientDir -Force
Write-Host "Copied generated client to BlazorApp.Client project."

Write-Host "Client generation complete!" 