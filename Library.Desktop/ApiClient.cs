using System.Net.Http.Json;
using System.Text.Json;

namespace Library.Desktop;

public sealed class ApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http = new()
    {
        BaseAddress = new Uri("http://localhost:5000")
    };

    public UserDto? User { get; private set; }

    public bool IsStaff => User?.Role is "Admin" or "Manager";

    public bool IsAdmin => User?.Role == "Admin";

    public void SetSession(string token, UserDto user)
    {
        _http.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        User = user;
    }

    public void ClearSession()
    {
        _http.DefaultRequestHeaders.Authorization = null;
        User = null;
    }

    public async Task<T?> GetAsync<T>(string path) =>
        await SendAsync<T>(HttpMethod.Get, path);

    public async Task<T?> SendAsync<T>(HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }

        using var response = await _http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            var message = "Ошибка запроса.";

            try
            {
                using var document = JsonDocument.Parse(text);
                if (document.RootElement.TryGetProperty("message", out var value))
                {
                    message = value.GetString() ?? message;
                }
            }
            catch (JsonException)
            {
                // Ответ не JSON — используем общий текст ошибки.
            }

            throw new ApiException(message, (int)response.StatusCode);
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return default;
        }

        return JsonSerializer.Deserialize<T>(text, JsonOptions);
    }

    public async Task SendAsync(HttpMethod method, string path, object? body = null) =>
        await SendAsync<object>(method, path, body);
}

public sealed class ApiException(string message, int statusCode) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
