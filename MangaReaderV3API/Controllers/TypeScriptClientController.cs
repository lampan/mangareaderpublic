using System.Net.Http;
using System.Text;
using MangaReaderAPI.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Caching.Memory;
using NJsonSchema.CodeGeneration.TypeScript;
using NSwag;
using NSwag.CodeGeneration.TypeScript;

namespace MangaReaderAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TypeScriptClientController : ControllerBase
    {
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<TypeScriptClientController> _logger;
        private readonly IConfiguration _configuration;
        private readonly IMemoryCache _memoryCache;

        public TypeScriptClientController(
            IWebHostEnvironment environment,
            ILogger<TypeScriptClientController> logger,
            IConfiguration configuration,
            IMemoryCache memoryCache)
        {
            _environment = environment;
            _logger = logger;
            _configuration = configuration;
            _memoryCache = memoryCache;
        }

        /// <summary>
        /// Returns the pre-generated TypeScript client for the API
        /// </summary>
        /// <returns>TypeScript client file</returns>
        [HttpGet]
        [Route("download")]
        [Produces("text/plain")]
        public IActionResult DownloadTypeScriptClient()
        {
            try
            {
                // Path to the pre-generated TypeScript client
                var clientPath = Path.Combine(_environment.WebRootPath, "ts-client", "manga-reader-api-client.ts");

                // Check if the file exists
                if (!System.IO.File.Exists(clientPath))
                {
                    _logger.LogWarning("TypeScript client file not found at {Path}", clientPath);
                    return this.ApiNotFound("TypeScript client file not found. Please generate it first using NSwag Studio or the NSwag CLI. See /api/TypeScriptClient/instructions for details.");
                }

                // Read the file
                var clientCode = System.IO.File.ReadAllText(clientPath);

                // Return the TypeScript client
                return File(Encoding.UTF8.GetBytes(clientCode), "text/plain", "manga-reader-api-client.ts");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error serving TypeScript client");
                return StatusCode(500, $"Error serving TypeScript client: {ex.Message}");
            }
        }

        /// <summary>
        /// Manually regenerate the TypeScript client
        /// </summary>
        /// <returns>Status of the regeneration</returns>
        [HttpPost]
        [Route("regenerate")]
        [Authorize(Roles = "Admin")]
        [ProducesResponseType(typeof(string), 200)]
        [ProducesResponseType(typeof(string), 500)]
        public async Task<IActionResult> RegenerateTypeScriptClient()
        {
            try
            {
                var cooldownSeconds = Math.Clamp(
                    _configuration.GetValue("TypeScriptClient:RegenerateCooldownSeconds", 60),
                    1,
                    3600);

                var callerKey = $"ts-regenerate:{User.Identity?.Name ?? "unknown"}:{HttpContext.Connection.RemoteIpAddress}";
                if (_memoryCache.TryGetValue<DateTimeOffset>(callerKey, out var blockedUntil) &&
                    blockedUntil > DateTimeOffset.UtcNow)
                {
                    var retryAfterSeconds = Math.Max(1, (int)Math.Ceiling((blockedUntil - DateTimeOffset.UtcNow).TotalSeconds));
                    Response.Headers["Retry-After"] = retryAfterSeconds.ToString();
                    return StatusCode(StatusCodes.Status429TooManyRequests,
                        $"TypeScript client regeneration is rate-limited. Retry in {retryAfterSeconds} seconds.");
                }

                _memoryCache.Set(
                    callerKey,
                    DateTimeOffset.UtcNow.AddSeconds(cooldownSeconds),
                    TimeSpan.FromSeconds(cooldownSeconds));

                _logger.LogInformation("Manually regenerating TypeScript client...");

                var swaggerUrl = ResolveTrustedSwaggerUrl(_configuration);
                if (string.IsNullOrWhiteSpace(swaggerUrl))
                {
                    const string errorMessage = "No trusted Swagger URL configured. Set TypeScriptClient:SwaggerUrl or TypeScriptClient:BaseUrl (or JWT:ValidIssuer).";
                    _logger.LogError(errorMessage);
                    return StatusCode(500, errorMessage);
                }

                _logger.LogInformation("Fetching OpenAPI document from {Url}", swaggerUrl);

                // Create an HTTP client to fetch the document
                using var httpClient = new HttpClient();
                var response = await httpClient.GetAsync(swaggerUrl);

                if (!response.IsSuccessStatusCode)
                {
                    var errorMessage = $"Failed to retrieve OpenAPI document. Status: {response.StatusCode}";
                    _logger.LogError(errorMessage);
                    return StatusCode(500, errorMessage);
                }

                var jsonString = await response.Content.ReadAsStringAsync();
                var document = await OpenApiDocument.FromJsonAsync(jsonString);

                if (document == null)
                {
                    _logger.LogError("Failed to parse OpenAPI document");
                    return StatusCode(500, "Failed to parse OpenAPI document");
                }

                // Configure TypeScript client settings
                var settings = new TypeScriptClientGeneratorSettings
                {
                    ClassName = "MangaReaderApiClient",
                    Template = TypeScriptTemplate.Fetch,
                    TypeScriptGeneratorSettings =
                    {
                        TypeStyle = TypeScriptTypeStyle.Interface,
                        TypeScriptVersion = 4.3m,
                        DateTimeType = TypeScriptDateTimeType.Date,
                        NullValue = TypeScriptNullValue.Undefined,
                        GenerateDefaultValues = true,
                        MarkOptionalProperties = true,
                    },
                    GenerateClientInterfaces = true,
                    GenerateOptionalParameters = true,
                    UseAbortSignal = true,
                    UseTransformOptionsMethod = true,
                    UseSingletonProvider = true,
                    GenerateClientClasses = true
                };

                // Generate the TypeScript client
                var generator = new TypeScriptClientGenerator(document, settings);
                var clientCode = generator.GenerateFile();

                // Ensure directory exists
                var clientDir = Path.Combine(_environment.WebRootPath, "ts-client");
                Directory.CreateDirectory(clientDir);

                // Save the client code to a file
                var clientPath = Path.Combine(clientDir, "manga-reader-api-client.ts");
                System.IO.File.WriteAllText(clientPath, clientCode);

                _logger.LogInformation("TypeScript client regenerated successfully at {Path}", clientPath);

                return Ok($"TypeScript client regenerated successfully. Length: {clientCode.Length} characters");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error regenerating TypeScript client");
                return StatusCode(500, $"Error regenerating TypeScript client: {ex.Message}");
            }
        }

        /// <summary>
        /// Provides instructions for manually generating the TypeScript client
        /// </summary>
        [HttpGet]
        [Route("instructions")]
        [Produces("text/html")]
        public ContentResult GetInstructions()
        {
            var baseUrl = ResolveTrustedBaseUrl(_configuration) ?? $"{Request.Scheme}://{Request.Host.Value}";
            var html = $@"
<!DOCTYPE html>
<html>
<head>
    <title>TypeScript Client Generation Instructions</title>
    <style>
        body {{ font-family: Arial, sans-serif; line-height: 1.6; max-width: 800px; margin: 0 auto; padding: 20px; }}
        h1 {{ color: #333; }}
        pre {{ background-color: #f4f4f4; padding: 10px; border-radius: 5px; overflow-x: auto; }}
        code {{ font-family: Consolas, monospace; }}
        .note {{ background-color: #ffffd0; padding: 10px; border-left: 4px solid #ffcc00; margin: 20px 0; }}
        .warning {{ background-color: #ffebeb; padding: 10px; border-left: 4px solid #ff5252; margin: 20px 0; }}
        .demo-link {{ display: inline-block; margin-top: 20px; padding: 10px 20px; background-color: #4CAF50; color: white; text-decoration: none; border-radius: 4px; }}
        .regenerate-btn {{ display: inline-block; margin-top: 20px; padding: 10px 20px; background-color: #007bff; color: white; text-decoration: none; border-radius: 4px; cursor: pointer; }}
    </style>
</head>
<body>
    <h1>TypeScript Client Generation Instructions</h1>
    
    <p>To generate a TypeScript client for the MangaReader API, follow these steps:</p>
    
    <div class=""note"">
        <strong>Quick action:</strong> You can regenerate the TypeScript client automatically 
        by clicking the button below or by making a POST request to <code>/api/TypeScriptClient/regenerate</code>.
        <div>
            <button id=""regenerateBtn"" class=""regenerate-btn"">Regenerate TypeScript Client</button>
            <span id=""regenerateStatus""></span>
        </div>
    </div>
    
    <div class=""warning"">
        <strong>Important:</strong> The API is built with .NET 9.0, which may not be fully compatible with the current version of NSwag. 
        You may need to use the OpenAPI specification directly with other tools if you encounter issues.
    </div>
    
    <h2>Option 1: Using NSwag Studio (Recommended)</h2>
    <ol>
        <li>Download and install <a href=""https://github.com/RicoSuter/NSwag/wiki/NSwag-Studio"" target=""_blank"">NSwag Studio</a></li>
        <li>Open NSwag Studio</li>
        <li>In the ""Specification"" tab, select ""OpenAPI/Swagger Specification""</li>
        <li>Enter the URL to the API specification: <code>{baseUrl}/api-docs/v1/swagger.json</code></li>
        <li>Click ""Create local copy""</li>
        <li>Go to the ""TypeScript Client"" tab</li>
        <li>Configure the settings as needed:
            <ul>
                <li>Class Name: MangaReaderApiClient</li>
                <li>Template: Fetch</li>
                <li>Generate client interfaces: Checked</li>
                <li>Type Style: Interface</li>
            </ul>
        </li>
        <li>Click ""Generate Outputs""</li>
        <li>Copy the generated TypeScript code</li>
        <li>Save it to a file named <code>manga-reader-api-client.ts</code></li>
        <li>Place the file in the <code>wwwroot/ts-client</code> directory of the API project</li>
    </ol>
    
    <h2>Option 2: Using OpenAPI Generator</h2>
    <ol>
        <li>Install OpenAPI Generator: <code>npm install @openapitools/openapi-generator-cli -g</code></li>
        <li>Run the generator:
            <pre><code>openapi-generator-cli generate -i {baseUrl}/api-docs/v1/swagger.json -g typescript-fetch -o ./client --additional-properties=typescriptThreePlus=true,supportsES6=true,npmName=manga-reader-api-client,npmVersion=1.0.0</code></pre>
        </li>
        <li>Copy the generated files to your project</li>
    </ol>
    
    <h2>Option 3: Using the Swagger UI</h2>
    <ol>
        <li>Navigate to <a href=""{baseUrl}/api-docs"" target=""_blank"">{baseUrl}/api-docs</a></li>
        <li>Explore the API documentation</li>
        <li>Use the ""Try it out"" feature to test API endpoints</li>
    </ol>
    
    <div class=""note"">
        <strong>Note:</strong> The generated TypeScript client should be placed in the <code>wwwroot/ts-client</code> directory of the API project to be served by this endpoint.
        You can then download it from <a href=""{baseUrl}/api/TypeScriptClient/download"" target=""_blank"">{baseUrl}/api/TypeScriptClient/download</a>.
    </div>

    <a href=""{baseUrl}/ts-client-demo.html"" class=""demo-link"" target=""_blank"">View TypeScript Client Demo</a>
    
    <script>
        document.getElementById('regenerateBtn').addEventListener('click', async () => {{
            const statusEl = document.getElementById('regenerateStatus');
            statusEl.textContent = 'Regenerating...';
            
            try {{
                const response = await fetch('{baseUrl}/api/TypeScriptClient/regenerate', {{
                    method: 'POST'
                }});
                
                if (response.ok) {{
                    const result = await response.text();
                    statusEl.textContent = 'Success! ' + result;
                    statusEl.style.color = 'green';
                }} else {{
                    const error = await response.text();
                    statusEl.textContent = 'Error: ' + error;
                    statusEl.style.color = 'red';
                }}
            }} catch (error) {{
                statusEl.textContent = 'Error: ' + error.message;
                statusEl.style.color = 'red';
            }}
        }});
    </script>
</body>
</html>";

            return Content(html, "text/html");
        }

        public static string? ResolveTrustedSwaggerUrl(IConfiguration configuration)
        {
            var explicitSwaggerUrl = configuration["TypeScriptClient:SwaggerUrl"];
            if (TryGetTrustedHttpUrl(explicitSwaggerUrl, out var trustedSwaggerUrl))
            {
                return trustedSwaggerUrl;
            }

            var baseUrl = ResolveTrustedBaseUrl(configuration);
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                return null;
            }

            return new Uri(new Uri(baseUrl), "/api-docs/v1/swagger.json").ToString();
        }

        public static string? ResolveTrustedBaseUrl(IConfiguration configuration)
        {
            var configuredBaseUrl = configuration["TypeScriptClient:BaseUrl"];
            if (TryGetTrustedHttpUrl(configuredBaseUrl, out var trustedBaseUrl))
            {
                return trustedBaseUrl;
            }

            var jwtIssuer = configuration["JWT:ValidIssuer"];
            return TryGetTrustedHttpUrl(jwtIssuer, out trustedBaseUrl) ? trustedBaseUrl : null;
        }

        private static bool TryGetTrustedHttpUrl(string? value, out string trustedUrl)
        {
            trustedUrl = string.Empty;
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
            {
                return false;
            }

            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            {
                return false;
            }

            trustedUrl = uri.ToString();
            return true;
        }
    }
}
