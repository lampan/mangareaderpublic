// API Client for TypeScript-generated client
let apiClient = null;

// Initialize the API client
window.initializeApiClient = async function () {
    // Fetch the TypeScript client from the API
    try {
        const response = await fetch('/api/TypeScriptClient/download');
        if (!response.ok) {
            console.error('Failed to fetch TypeScript client:', response.status);
            return;
        }

        const clientCode = await response.text();
        
        // Create a dynamic script element
        const scriptElement = document.createElement('script');
        scriptElement.type = 'module';
        
        // Create a blob with the TypeScript transpiled to JavaScript
        const jsCode = `
            ${clientCode.replace(/export class/g, 'class')}
            
            // Export client instance
            window.mangaApiClient = new MangaReaderApiClient('');
        `;
        
        // Create a blob with the JavaScript code
        const blob = new Blob([jsCode], { type: 'application/javascript' });
        scriptElement.src = URL.createObjectURL(blob);
        
        // Add the script to the page and wait for it to load
        return new Promise((resolve, reject) => {
            scriptElement.onload = () => {
                apiClient = window.mangaApiClient;
                console.log('API client initialized');
                resolve();
            };
            
            scriptElement.onerror = (error) => {
                console.error('Error loading TypeScript client:', error);
                reject(error);
            };
            
            document.head.appendChild(scriptElement);
        });
    } catch (error) {
        console.error('Error initializing API client:', error);
        throw error;
    }
};

// Set the auth token for the client
window.setApiClientAuthToken = function (token) {
    if (!apiClient) {
        console.error('API client not initialized');
        return;
    }
    
    apiClient.token = token;
    
    // Add to default headers
    if (!apiClient.http.defaultHeaders) {
        apiClient.http.defaultHeaders = {};
    }
    
    apiClient.http.defaultHeaders['Authorization'] = `Bearer ${token}`;
    console.log('Auth token set on API client');
};

// Method to invoke any API method from the client
window.invokeApiMethod = async function (methodName, ...args) {
    if (!apiClient) {
        throw new Error('API client not initialized');
    }

    if (!apiClient[methodName]) {
        throw new Error(`Method ${methodName} not found on API client`);
    }

    console.log(`Invoking API method: ${methodName}`, args);
    try {
        const result = await apiClient[methodName](...args);
        return result;
    } catch (error) {
        console.error(`Error invoking ${methodName}:`, error);
        throw error;
    }
};

// Download a file with authentication
window.downloadFileWithAuth = async function (url, filename) {
    try {
        // Get auth token from localStorage
        const token = localStorage.getItem('authToken');

        const headers = {};
        if (token) {
            headers['Authorization'] = `Bearer ${token}`;
        }

        const response = await fetch(url, {
            method: 'GET',
            headers: headers
        });

        if (!response.ok) {
            throw new Error(`Download failed: ${response.status} ${response.statusText}`);
        }

        // Get the blob from the response
        const blob = await response.blob();

        // Create a download link and trigger it
        const downloadUrl = window.URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = downloadUrl;
        link.download = filename || 'download';
        document.body.appendChild(link);
        link.click();
        document.body.removeChild(link);

        // Clean up the blob URL
        window.URL.revokeObjectURL(downloadUrl);

        return true;
    } catch (error) {
        console.error('Error downloading file:', error);
        throw error;
    }
}; 