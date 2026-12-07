using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using KhaledTasks.Api.Contracts;

namespace KhaledTasks.Tests.TestSupport;

internal static class ApiTestExtensions
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    internal static string UniqueEmail(string prefix = "user") =>
        $"{prefix}.{Guid.NewGuid():N}@example.test";

    internal static async Task<AuthResponse> RegisterAsync(
        this HttpClient client,
        string email,
        string password = "Passw0rd1",
        string fullName = "Test User")
    {
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest { Email = email, Password = password, FullName = fullName }, Json);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
    }

    internal static async Task<AuthResponse> LoginAsync(this HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Email = email, Password = password }, Json);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
    }

    /// <summary>Registers a fresh member and returns a client already sending its token.</summary>
    internal static async Task<(HttpClient Client, AuthResponse Auth)> CreateMemberClientAsync(this ApiFactory factory)
    {
        var client = factory.CreateApiClient();
        var auth = await client.RegisterAsync(UniqueEmail("member"));
        client.WithToken(auth.AccessToken);
        return (client, auth);
    }

    internal static async Task<HttpClient> CreateAdminClientAsync(this ApiFactory factory)
    {
        var client = factory.CreateApiClient();
        var auth = await client.LoginAsync(ApiFactory.AdminEmail, ApiFactory.AdminPassword);
        client.WithToken(auth.AccessToken);
        return client;
    }

    internal static HttpClient WithToken(this HttpClient client, string accessToken)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    internal static Task<HttpResponseMessage> PostJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PostAsJsonAsync(url, body, Json);

    internal static Task<HttpResponseMessage> PutJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PutAsJsonAsync(url, body, Json);

    internal static Task<HttpResponseMessage> PatchJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PatchAsJsonAsync(url, body, Json);

    internal static async Task<T> ReadAsync<T>(this HttpResponseMessage response)
    {
        var value = await response.Content.ReadFromJsonAsync<T>(Json);
        Assert.NotNull(value);
        return value!;
    }

    internal static async Task<JsonObject> ReadProblemAsync(this HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        var node = JsonNode.Parse(body);
        Assert.NotNull(node);
        return node!.AsObject();
    }

    internal static async Task<TaskResponse> CreateTaskAsync(this HttpClient client, CreateTaskRequest request)
    {
        var response = await client.PostJsonAsync("/api/tasks", request);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<TaskResponse>();
    }
}
