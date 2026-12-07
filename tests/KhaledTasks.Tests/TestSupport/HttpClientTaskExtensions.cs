using KhaledTasks.Api.Contracts;

namespace KhaledTasks.Tests.TestSupport;

internal static class HttpClientTaskExtensions
{
    /// <summary>Reads the first page of the caller's tasks using the biggest allowed page size.</summary>
    internal static async Task<PagedResult<TaskResponse>> GetTasksAsync(this HttpClient client, string query = "")
    {
        var url = string.IsNullOrWhiteSpace(query) ? "/api/tasks?pageSize=100" : $"/api/tasks?pageSize=100&{query}";
        var response = await client.GetAsync(url);
        response.EnsureSuccessStatusCode();
        return await response.ReadAsync<PagedResult<TaskResponse>>();
    }
}
