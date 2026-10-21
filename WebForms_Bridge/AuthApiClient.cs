using System.Net.Http;
using System.Text;
using System.Text.Json;

public class AuthApiClient
{
    private readonly string _baseUrl;

    public AuthApiClient(string baseUrl)
    {
        _baseUrl = baseUrl.TrimEnd('/');
    }

    public async Task<ApiLoginResponse> LoginAsync(string username, string password)
    {
        using var client = new HttpClient();

        string json = JsonSerializer.Serialize(new
        {
            Username = username,
            Password = password
        });

        using var content = new StringContent(
            json,
            Encoding.UTF8,
            "application/json");

        var response = await client.PostAsync(
            _baseUrl + "/api/auth/login",
            content);

        string body = await response.Content.ReadAsStringAsync();

        return JsonSerializer.Deserialize<ApiLoginResponse>(
            body,
            new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            }) ?? new ApiLoginResponse
            {
                Success = false,
                Message = "Invalid API response."
            };
    }
}

public class ApiLoginResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public long UserId { get; set; }
    public string Email { get; set; } = "";
    public int LoginType { get; set; }
    public int? LocationId { get; set; }
    public bool OtpRequired { get; set; }
}
