using MangaReaderV3Web.Generated;
using System.Text.Json;

namespace MangaReaderV3Web.Htmx.Services;

public class AuthApiClient(IAuthClient authClient)
{
    public async Task<LoginResult> LoginAsync(string username, string password)
    {
        try
        {
            var response = await authClient.LoginAsync(new Login
            {
                Email = username,
                Password = password
            });

            return new LoginResult
            {
                Success = true,
                Token = response.AccessToken,
                RefreshToken = response.RefreshToken
            };
        }
        catch (ApiException ex) when (ex.StatusCode is 401 or 403)
        {
            return new LoginResult
            {
                Success = false,
                Error = "Invalid username or password"
            };
        }
        catch (ApiException ex)
        {
            return new LoginResult
            {
                Success = false,
                Error = string.IsNullOrWhiteSpace(ex.Response) ? ex.Message : ex.Response
            };
        }
    }

    public async Task<RegisterResult> RegisterAsync(string username, string email, string password)
    {
        try
        {
            await authClient.RegisterAsync(new Registration
            {
                Username = username,
                Email = email,
                Password = password,
                ConfirmPassword = password
            });

            return new RegisterResult { Success = true };
        }
        catch (ApiException<ICollection<string>> ex) when (ex.Result is { Count: > 0 })
        {
            return new RegisterResult
            {
                Success = false,
                Error = ex.Result.FirstOrDefault() ?? "Registration failed"
            };
        }
        catch (ApiException ex)
        {
            return new RegisterResult
            {
                Success = false,
                Error = ExtractApiError(ex)
            };
        }
    }

    private static string ExtractApiError(ApiException ex)
    {
        if (!string.IsNullOrWhiteSpace(ex.Response))
        {
            try
            {
                using var doc = JsonDocument.Parse(ex.Response);
                if (doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0)
                    return doc.RootElement[0].GetString() ?? ex.Response;
                if (doc.RootElement.ValueKind == JsonValueKind.String)
                    return doc.RootElement.GetString() ?? ex.Response;
            }
            catch
            {
                // Fall back to raw response text if it's not JSON.
            }

            return ex.Response;
        }

        return ex.Message;
    }
}

public class LoginResult
{
    public bool Success { get; set; }
    public string? Token { get; set; }
    public string? RefreshToken { get; set; }
    public string? Error { get; set; }
}

public class RegisterResult
{
    public bool Success { get; set; }
    public string? Error { get; set; }
}
