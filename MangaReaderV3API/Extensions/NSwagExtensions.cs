using System.Net.Http;
using System.Reflection;
using NJsonSchema;
using NJsonSchema.CodeGeneration.TypeScript;
using NJsonSchema.Generation;
using NSwag;
using NSwag.AspNetCore;
using NSwag.CodeGeneration.TypeScript;
using NSwag.Generation;
using NSwag.Generation.Processors.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace MangaReaderAPI.Extensions
{
    public static class NSwagExtensions
    {
        public static bool ShouldExposeApiDocs(IHostEnvironment environment, IConfiguration configuration)
        {
            if (environment.IsDevelopment())
            {
                return true;
            }

            return configuration.GetValue<bool>("AppSettings:ExposeApiDocs", false);
        }

        public static IServiceCollection AddNSwagDocumentation(this IServiceCollection services)
        {
            // Register the OpenAPI/Swagger document generator
            services.AddEndpointsApiExplorer();

            // Add NSwag services
            services.AddOpenApiDocument(config =>
            {
                // Document configuration
                config.DocumentName = "v1";
                config.Title = "MangaReader API";
                config.Version = "v1";
                config.Description = "API for the MangaReader application";

                // Add JWT bearer authentication
                config.AddSecurity("JWT", Enumerable.Empty<string>(), new OpenApiSecurityScheme
                {
                    Type = OpenApiSecuritySchemeType.ApiKey,
                    Name = "Authorization",
                    In = OpenApiSecurityApiKeyLocation.Header,
                    Description = "Type into the textbox: Bearer {your JWT token}."
                });

                config.OperationProcessors.Add(new AspNetCoreOperationSecurityScopeProcessor("JWT"));

                // Include XML comments - we'll skip this for now as it's causing issues
                // The XML comments should still be picked up automatically if the project
                // has GenerateDocumentationFile set to true in the csproj file
            });

            return services;
        }

        public static WebApplication UseNSwagDocumentation(this WebApplication app)
        {
            // Enable middleware to serve the OpenAPI/Swagger document
            app.UseOpenApi(options =>
            {
                options.Path = "/api-docs/{documentName}/swagger.json";
            });

            // Enable middleware to serve the Swagger UI
            app.UseSwaggerUi(options =>
            {
                options.Path = "/api-docs";
                options.DocumentPath = "/api-docs/{documentName}/swagger.json";

                // Customize the Swagger UI
                options.DocExpansion = "list";
                options.DefaultModelsExpandDepth = 2;

                // Add custom CSS
                options.CustomInlineStyles = File.Exists(Path.Combine(app.Environment.WebRootPath, "swagger-ui", "custom.css"))
                    ? File.ReadAllText(Path.Combine(app.Environment.WebRootPath, "swagger-ui", "custom.css"))
                    : string.Empty;
            });

            // Enable middleware to serve ReDoc UI
            app.UseReDoc(options =>
            {
                options.Path = "/api-docs/redoc";
                options.DocumentPath = "/api-docs/v1/swagger.json";
                options.DocumentTitle = "MangaReader API Documentation";
            });

            return app;
        }

        public static async Task<WebApplication> GenerateTypeScriptClientAsync(this WebApplication app)
        {
            try
            {
                var logger = app.Services.GetRequiredService<ILogger<Program>>();
                logger.LogInformation("Generating TypeScript client...");

                var baseUrl = app.Urls.FirstOrDefault()?.TrimEnd('/') ?? "http://localhost:5000";
                if (baseUrl.StartsWith("http://0.0.0.0"))
                    baseUrl = baseUrl.Replace("http://0.0.0.0", "http://localhost");
                else if (baseUrl.StartsWith("http://[::]"))
                    baseUrl = baseUrl.Replace("http://[::]", "http://localhost");

                var swaggerUrl = $"{baseUrl}/api-docs/v1/swagger.json";
                logger.LogInformation("Fetching OpenAPI document from {Url}", swaggerUrl);

                using var httpClient = new HttpClient();

                if (app.Environment.IsDevelopment())
                {
                    httpClient.DefaultRequestHeaders.Add("User-Agent", "MangaReaderAPI TypeScript Client Generator");
                    var handler = new HttpClientHandler
                    {
                        ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true
                    };
                    using var secureClient = new HttpClient(handler);
                    try
                    {
                        var secureResponse = await secureClient.GetAsync(swaggerUrl);
                        if (secureResponse.IsSuccessStatusCode)
                        {
                            var jsonString = await secureResponse.Content.ReadAsStringAsync();
                            var document = await OpenApiDocument.FromJsonAsync(jsonString);
                            if (document != null)
                            {
                                GenerateClientFromDocument(app, document, logger);
                                return app;
                            }
                        }
                        logger.LogWarning("Failed to fetch OpenAPI document with secure client. Trying standard client.");
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "Error fetching OpenAPI document with secure client. Trying standard client.");
                    }
                }

                try
                {
                    var response = await httpClient.GetAsync(swaggerUrl);
                    if (!response.IsSuccessStatusCode)
                    {
                        logger.LogError("Failed to retrieve OpenAPI document. Status: {StatusCode}", response.StatusCode);
                        return app;
                    }

                    var jsonString = await response.Content.ReadAsStringAsync();
                    var document = await OpenApiDocument.FromJsonAsync(jsonString);

                    if (document == null)
                    {
                        logger.LogError("Failed to parse OpenAPI document");
                        return app;
                    }

                    GenerateClientFromDocument(app, document, logger);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error generating TypeScript client");
                }
            }
            catch (Exception ex)
            {
                var logger = app.Services.GetRequiredService<ILogger<Program>>();
                logger.LogError(ex, "Error generating TypeScript client");
            }

            return app;
        }

        private static void GenerateClientFromDocument(WebApplication app, OpenApiDocument document, ILogger logger)
        {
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

            // Create TypeScript client generator
            var generator = new TypeScriptClientGenerator(document, settings);

            // Generate the TypeScript client code
            var clientCode = generator.GenerateFile();

            // Ensure directory exists
            var clientDir = Path.Combine(app.Environment.WebRootPath, "ts-client");
            Directory.CreateDirectory(clientDir);

            // Save the client code to a file
            var clientPath = Path.Combine(clientDir, "manga-reader-api-client.ts");
            System.IO.File.WriteAllText(clientPath, clientCode);

            logger.LogInformation("TypeScript client generated successfully at {Path}", clientPath);

            // Create a simple client demo HTML file
            GenerateTypeScriptClientDemo(app);
        }

        private static void GenerateTypeScriptClientDemo(WebApplication app)
        {
            try
            {
                var logger = app.Services.GetRequiredService<ILogger<Program>>();
                logger.LogInformation("Generating TypeScript client demo...");

                // Demo HTML content
                var demoHtml = @"
<!DOCTYPE html>
<html lang=""en"">
<head>
    <meta charset=""UTF-8"">
    <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
    <title>MangaReader API TypeScript Client Demo</title>
    <style>
        body { font-family: Arial, sans-serif; line-height: 1.6; max-width: 1200px; margin: 0 auto; padding: 20px; }
        h1, h2 { color: #333; }
        pre { background-color: #f4f4f4; padding: 10px; border-radius: 5px; overflow-x: auto; }
        code { font-family: Consolas, monospace; }
        .panel { border: 1px solid #ddd; border-radius: 4px; padding: 15px; margin-bottom: 20px; }
        .response { background-color: #f9f9f9; border: 1px solid #ddd; padding: 10px; min-height: 100px; margin-top: 10px; }
        .endpoint-list { display: flex; flex-wrap: wrap; gap: 10px; }
        .endpoint { padding: 8px 16px; background-color: #e0e0e0; border-radius: 4px; cursor: pointer; }
        .endpoint:hover { background-color: #d0d0d0; }
        button { padding: 8px 16px; background-color: #4CAF50; color: white; border: none; border-radius: 4px; cursor: pointer; }
        button:hover { background-color: #45a049; }
        input, select { padding: 8px; margin: 5px 0; width: 100%; }
        .form-group { margin-bottom: 15px; }
        .tab-container { display: flex; margin-bottom: 20px; }
        .tab { padding: 10px 20px; cursor: pointer; background-color: #f1f1f1; border: 1px solid #ddd; border-bottom: none; }
        .tab.active { background-color: white; border-bottom: 1px solid white; }
        .tab-content { display: none; padding: 20px; border: 1px solid #ddd; }
        .tab-content.active { display: block; }
        #apiEndpoints { margin-top: 20px; }
        #downloadLink { display: inline-block; margin: 20px 0; padding: 10px 20px; background-color: #3f51b5; color: white; text-decoration: none; border-radius: 4px; }
        #downloadLink:hover { background-color: #303f9f; }
        .loading { display: none; margin-left: 10px; }
        .error { color: #f44336; }
    </style>
</head>
<body>
    <h1>MangaReader API TypeScript Client Demo</h1>
    
    <div class=""panel"">
        <h2>Client Information</h2>
        <p>This demo showcases the auto-generated TypeScript client for the MangaReader API.</p>
        <a id=""downloadLink"" href=""/api/TypeScriptClient/download"" download=""manga-reader-api-client.ts"">Download TypeScript Client</a>
    </div>

    <div class=""tab-container"">
        <div class=""tab active"" onclick=""openTab('endpointsTab')"">API Endpoints</div>
        <div class=""tab"" onclick=""openTab('authTab')"">Authentication</div>
        <div class=""tab"" onclick=""openTab('codeTab')"">Client Code</div>
    </div>

    <div id=""endpointsTab"" class=""tab-content active"">
        <h2>Available Endpoints</h2>
        <div class=""endpoint-list"" id=""endpointList""></div>
        
        <div id=""apiEndpoints"">
            <h3 id=""currentEndpoint"">Select an endpoint</h3>
            <div id=""endpointForm""></div>
            <button id=""executeButton"" disabled>Execute Request</button>
            <span class=""loading"" id=""loadingIndicator"">Loading...</span>
            <h3>Response</h3>
            <pre class=""response"" id=""responseContainer"">No response yet</pre>
        </div>
    </div>

    <div id=""authTab"" class=""tab-content"">
        <h2>Authentication</h2>
        <div class=""form-group"">
            <label for=""username"">Username/Email:</label>
            <input type=""text"" id=""username"" placeholder=""Enter username or email"">
        </div>
        <div class=""form-group"">
            <label for=""password"">Password:</label>
            <input type=""password"" id=""password"" placeholder=""Enter password"">
        </div>
        <button id=""loginButton"">Login</button>
        <div class=""form-group"">
            <p>Token: <span id=""authToken"">Not authenticated</span></p>
        </div>
    </div>

    <div id=""codeTab"" class=""tab-content"">
        <h2>TypeScript Client Code Sample</h2>
        <pre><code id=""clientCodeSample"">// Loading client code sample...</code></pre>
    </div>

    <script>
        // Load client
        let client = null;
        let endpoints = [];
        let authToken = localStorage.getItem('authToken') || '';
        let currentEndpoint = '';

        // Update auth token display
        document.getElementById('authToken').textContent = authToken ? authToken.substring(0, 15) + '...' : 'Not authenticated';

        // Tab functionality
        function openTab(tabName) {
            const tabs = document.getElementsByClassName('tab');
            const tabContents = document.getElementsByClassName('tab-content');
            
            for (let i = 0; i < tabs.length; i++) {
                tabs[i].className = tabs[i].className.replace("" active"", """");
            }
            
            for (let i = 0; i < tabContents.length; i++) {
                tabContents[i].className = tabContents[i].className.replace("" active"", """");
            }
            
            document.getElementById(tabName).className += "" active"";
            document.querySelector(`.tab[onclick=""openTab('${tabName}')""]`).className += "" active"";
        }

        // Dynamically load the TypeScript client
        async function loadClient() {
            try {
                const response = await fetch('/api/TypeScriptClient/download');
                const clientCode = await response.text();
                
                // Display in code tab
                document.getElementById('clientCodeSample').textContent = clientCode;
                
                // Create a dynamic script element
                const scriptElement = document.createElement('script');
                scriptElement.type = 'module';
                
                // Create a blob with the TypeScript transpiled to JavaScript
                const jsCode = `
                    ${clientCode.replace(/export class/g, 'class')}
                    
                    // Add helper method for setting auth token
                    MangaReaderApiClient.prototype.setAuthToken = function(token) {
                        this.token = token;
                        // Add to default headers
                        this.http.defaultHeaders = this.http.defaultHeaders || {};
                        this.http.defaultHeaders['Authorization'] = \`Bearer \${token}\`;
                    };
                    
                    // Export client instance
                    window.client = new MangaReaderApiClient('');
                    window.MangaReaderApiClient = MangaReaderApiClient;
                    window.clientLoaded();
                `;
                
                const blob = new Blob([jsCode], { type: 'application/javascript' });
                scriptElement.src = URL.createObjectURL(blob);
                
                document.head.appendChild(scriptElement);
            } catch (error) {
                console.error('Error loading client:', error);
            }
        }

        // Initialize after client is loaded
        window.clientLoaded = function() {
            client = window.client;
            
            // If we have a token, set it
            if (authToken) {
                client.setAuthToken(authToken);
            }
            
            // Get all available endpoints
            const clientPrototype = Object.getPrototypeOf(client);
            const methods = Object.getOwnPropertyNames(clientPrototype)
                .filter(name => typeof clientPrototype[name] === 'function' && name !== 'constructor');
            
            endpoints = methods;
            
            // Populate endpoint list
            const endpointList = document.getElementById('endpointList');
            endpointList.innerHTML = '';
            
            methods.forEach(method => {
                const endpointElement = document.createElement('div');
                endpointElement.className = 'endpoint';
                endpointElement.textContent = method;
                endpointElement.onclick = () => selectEndpoint(method);
                endpointList.appendChild(endpointElement);
            });
        };

        // Select an endpoint
        function selectEndpoint(endpoint) {
            currentEndpoint = endpoint;
            document.getElementById('currentEndpoint').textContent = endpoint;
            
            // Get the function to analyze parameters
            const clientPrototype = Object.getPrototypeOf(client);
            const func = clientPrototype[endpoint];
            const funcStr = func.toString();
            
            // Extract parameters from function string
            const paramMatch = funcStr.match(/function.*?\((.*?)\)/);
            const params = paramMatch ? paramMatch[1].split(',').map(p => p.trim()).filter(p => p && p !== 'this') : [];
            
            // Create form fields for parameters
            const endpointForm = document.getElementById('endpointForm');
            endpointForm.innerHTML = '';
            
            params.forEach(param => {
                const formGroup = document.createElement('div');
                formGroup.className = 'form-group';
                
                const label = document.createElement('label');
                label.textContent = `${param}:`;
                label.setAttribute('for', param);
                
                const input = document.createElement('input');
                input.id = param;
                input.placeholder = `Enter ${param}`;
                
                formGroup.appendChild(label);
                formGroup.appendChild(input);
                endpointForm.appendChild(formGroup);
            });
            
            // Enable execute button
            document.getElementById('executeButton').disabled = false;
        }

        // Execute API request
        document.getElementById('executeButton').addEventListener('click', async () => {
            if (!currentEndpoint) return;
            
            try {
                // Get parameter values
                const endpointForm = document.getElementById('endpointForm');
                const inputs = endpointForm.querySelectorAll('input');
                const params = {};
                
                inputs.forEach(input => {
                    // Try to parse as JSON if it looks like an object/array
                    let value = input.value;
                    if (value.startsWith('{') || value.startsWith('[')) {
                        try {
                            value = JSON.parse(value);
                        } catch (e) {
                            // Keep as string if parsing fails
                        }
                    }
                    params[input.id] = value;
                });
                
                // Show loading indicator
                document.getElementById('loadingIndicator').style.display = 'inline';
                
                // Call the API
                const result = await client[currentEndpoint](...Object.values(params));
                
                // Display response
                document.getElementById('responseContainer').textContent = 
                    typeof result === 'object' ? JSON.stringify(result, null, 2) : result;
            } catch (error) {
                document.getElementById('responseContainer').textContent = `Error: ${error.message}`;
                console.error('API request error:', error);
            } finally {
                document.getElementById('loadingIndicator').style.display = 'none';
            }
        });

        // Handle login
        document.getElementById('loginButton').addEventListener('click', async () => {
            const username = document.getElementById('username').value;
            const password = document.getElementById('password').value;
            
            if (!username || !password) {
                alert('Please enter username and password');
                return;
            }
            
            try {
                // Call the login endpoint
                const response = await client.login({ username, password });
                
                if (response && response.token) {
                    authToken = response.token;
                    localStorage.setItem('authToken', authToken);
                    
                    // Set token in client
                    client.setAuthToken(authToken);
                    
                    // Update UI
                    document.getElementById('authToken').textContent = 
                        authToken ? authToken.substring(0, 15) + '...' : 'Not authenticated';
                    
                    alert('Login successful');
                } else {
                    alert('Login failed: No token received');
                }
            } catch (error) {
                alert(`Login failed: ${error.message}`);
                console.error('Login error:', error);
            }
        });

        // Start loading
        loadClient();
    </script>
</body>
</html>";

                // Save the demo HTML file
                var demoPath = Path.Combine(app.Environment.WebRootPath, "ts-client-demo.html");
                System.IO.File.WriteAllText(demoPath, demoHtml);

                logger.LogInformation("TypeScript client demo HTML generated successfully at {Path}", demoPath);
            }
            catch (Exception ex)
            {
                var logger = app.Services.GetRequiredService<ILogger<Program>>();
                logger.LogError(ex, "Error generating TypeScript client demo");
            }
        }
    }
}
