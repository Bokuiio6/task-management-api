using System.Net;
using KhaledTasks.Api.Contracts;
using KhaledTasks.Api.Domain;
using KhaledTasks.Tests.TestSupport;

namespace KhaledTasks.Tests;

public sealed class TaskTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public TaskTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task CreateTask_Returns201AndAssignsTheCallerAsOwner()
    {
        var (client, auth) = await _factory.CreateMemberClientAsync();

        var response = await client.PostJsonAsync("/api/tasks", new CreateTaskRequest
        {
            Title = "Ship the task API",
            Description = "Wire the endpoints and the tests",
            Priority = TaskPriority.High,
            DueDateUtc = DateTime.UtcNow.AddDays(3)
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var task = await response.ReadAsync<TaskResponse>();
        Assert.True(task.Id > 0);
        Assert.Equal("Ship the task API", task.Title);
        Assert.Equal(TaskItemStatus.Todo, task.Status);
        Assert.Equal(TaskPriority.High, task.Priority);
        Assert.Equal(auth.User.Id, task.OwnerId);
        Assert.Equal(auth.User.Email, task.OwnerEmail);
        Assert.Contains($"/api/tasks/{task.Id}", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task CreateTask_WithoutTitle_Returns400WithValidationErrors()
    {
        var (client, _) = await _factory.CreateMemberClientAsync();

        var response = await client.PostJsonAsync("/api/tasks", new CreateTaskRequest { Title = "   ", Description = "no title" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadProblemAsync();
        var errors = problem["errors"]!.AsObject();
        Assert.Contains(errors, pair => pair.Key.Contains("title", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task CreateTask_AsMemberWithAnotherOwner_Returns403()
    {
        var (client, _) = await _factory.CreateMemberClientAsync();
        var (other, otherAuth) = await _factory.CreateMemberClientAsync();

        var response = await client.PostJsonAsync("/api/tasks", new CreateTaskRequest
        {
            Title = "Task for somebody else",
            OwnerId = otherAuth.User.Id
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty((await other.GetTasksAsync()).Items);
    }

    [Fact]
    public async Task GetTasks_AsMember_ReturnsOnlyOwnTasks()
    {
        var (client, auth) = await _factory.CreateMemberClientAsync();
        var (_, otherAuth) = await _factory.CreateMemberClientAsync();

        await client.CreateTaskAsync(new CreateTaskRequest { Title = "Mine one" });
        await client.CreateTaskAsync(new CreateTaskRequest { Title = "Mine two" });
        var otherClient = _factory.CreateApiClient().WithToken(otherAuth.AccessToken);
        await otherClient.CreateTaskAsync(new CreateTaskRequest { Title = "Not mine" });

        var tasks = await client.GetTasksAsync();

        Assert.Equal(2, tasks.TotalCount);
        Assert.All(tasks.Items, task => Assert.Equal(auth.User.Id, task.OwnerId));
        Assert.DoesNotContain(tasks.Items, task => task.Title == "Not mine");
    }

    [Fact]
    public async Task GetTasks_AsAdmin_ReturnsTasksOfEveryOwner()
    {
        var (memberClient, memberAuth) = await _factory.CreateMemberClientAsync();
        await memberClient.CreateTaskAsync(new CreateTaskRequest { Title = "Member task for admin view" });
        using var admin = await _factory.CreateAdminClientAsync();

        var response = await admin.GetAsync("/api/tasks?pageSize=100&sortBy=CreatedAt&sortDir=Asc");
        response.EnsureSuccessStatusCode();
        var page = await response.ReadAsync<PagedResult<TaskResponse>>();

        Assert.Contains(page.Items, task => task.OwnerId == memberAuth.User.Id && task.Title == "Member task for admin view");

        var filtered = await admin.GetAsync($"/api/tasks?ownerId={memberAuth.User.Id}&pageSize=100");
        filtered.EnsureSuccessStatusCode();
        var own = await filtered.ReadAsync<PagedResult<TaskResponse>>();
        Assert.All(own.Items, task => Assert.Equal(memberAuth.User.Id, task.OwnerId));
    }

    [Fact]
    public async Task GetTask_OfAnotherMember_Returns404()
    {
        var (client, _) = await _factory.CreateMemberClientAsync();
        var (_, otherAuth) = await _factory.CreateMemberClientAsync();
        var otherClient = _factory.CreateApiClient().WithToken(otherAuth.AccessToken);
        var foreign = await otherClient.CreateTaskAsync(new CreateTaskRequest { Title = "Private task" });

        var response = await client.GetAsync($"/api/tasks/{foreign.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.ReadProblemAsync();
        Assert.Equal(404, problem["status"]!.GetValue<int>());
        Assert.NotNull(problem["traceId"]);
    }

    [Fact]
    public async Task UpdateTask_ChangesEveryEditableField()
    {
        var (client, _) = await _factory.CreateMemberClientAsync();
        var task = await client.CreateTaskAsync(new CreateTaskRequest { Title = "Draft" });
        var dueDate = DateTime.UtcNow.AddDays(5);

        var response = await client.PutJsonAsync($"/api/tasks/{task.Id}", new UpdateTaskRequest
        {
            Title = "Final",
            Description = "Updated description",
            Status = TaskItemStatus.InProgress,
            Priority = TaskPriority.Critical,
            DueDateUtc = dueDate
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.ReadAsync<TaskResponse>();
        Assert.Equal("Final", updated.Title);
        Assert.Equal("Updated description", updated.Description);
        Assert.Equal(TaskItemStatus.InProgress, updated.Status);
        Assert.Equal(TaskPriority.Critical, updated.Priority);
        Assert.NotNull(updated.DueDateUtc);
        Assert.True(updated.UpdatedAtUtc >= task.UpdatedAtUtc);
    }

    [Fact]
    public async Task UpdateTask_OfAnotherMember_Returns404()
    {
        var (client, _) = await _factory.CreateMemberClientAsync();
        var (_, otherAuth) = await _factory.CreateMemberClientAsync();
        var otherClient = _factory.CreateApiClient().WithToken(otherAuth.AccessToken);
        var foreign = await otherClient.CreateTaskAsync(new CreateTaskRequest { Title = "Not yours" });

        var response = await client.PutJsonAsync($"/api/tasks/{foreign.Id}", new UpdateTaskRequest
        {
            Title = "Hijacked",
            Status = TaskItemStatus.Done,
            Priority = TaskPriority.Low
        });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var unchanged = await otherClient.GetAsync($"/api/tasks/{foreign.Id}");
        var reloaded = await unchanged.ReadAsync<TaskResponse>();
        Assert.Equal("Not yours", reloaded.Title);
    }

    [Fact]
    public async Task PatchStatus_OnlyTouchesTheStatus()
    {
        var (client, _) = await _factory.CreateMemberClientAsync();
        var task = await client.CreateTaskAsync(new CreateTaskRequest
        {
            Title = "Keep my title",
            Priority = TaskPriority.High
        });

        var response = await client.PatchJsonAsync($"/api/tasks/{task.Id}/status", new UpdateTaskStatusRequest { Status = TaskItemStatus.Done });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await response.ReadAsync<TaskResponse>();
        Assert.Equal(TaskItemStatus.Done, updated.Status);
        Assert.Equal("Keep my title", updated.Title);
        Assert.Equal(TaskPriority.High, updated.Priority);
    }

    [Fact]
    public async Task DeleteTask_Returns204AndTheTaskIsGone()
    {
        var (client, _) = await _factory.CreateMemberClientAsync();
        var task = await client.CreateTaskAsync(new CreateTaskRequest { Title = "Delete me" });

        var delete = await client.DeleteAsync($"/api/tasks/{task.Id}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var after = await client.GetAsync($"/api/tasks/{task.Id}");
        Assert.Equal(HttpStatusCode.NotFound, after.StatusCode);
    }

    [Fact]
    public async Task DeleteTask_OfAnotherMember_Returns404AndKeepsTheTask()
    {
        var (client, _) = await _factory.CreateMemberClientAsync();
        var (_, otherAuth) = await _factory.CreateMemberClientAsync();
        var otherClient = _factory.CreateApiClient().WithToken(otherAuth.AccessToken);
        var foreign = await otherClient.CreateTaskAsync(new CreateTaskRequest { Title = "Protected" });

        var delete = await client.DeleteAsync($"/api/tasks/{foreign.Id}");

        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        var stillThere = await otherClient.GetAsync($"/api/tasks/{foreign.Id}");
        Assert.Equal(HttpStatusCode.OK, stillThere.StatusCode);
    }

    [Fact]
    public async Task Admin_CanDeleteAMemberTask()
    {
        var (memberClient, _) = await _factory.CreateMemberClientAsync();
        var task = await memberClient.CreateTaskAsync(new CreateTaskRequest { Title = "Admin cleanup" });
        using var admin = await _factory.CreateAdminClientAsync();

        var delete = await admin.DeleteAsync($"/api/tasks/{task.Id}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
    }

    [Fact]
    public async Task Admin_CanCreateATaskForAnotherUser()
    {
        var (_, memberAuth) = await _factory.CreateMemberClientAsync();
        using var admin = await _factory.CreateAdminClientAsync();

        var response = await admin.PostJsonAsync("/api/tasks", new CreateTaskRequest
        {
            Title = "Assigned by the admin",
            OwnerId = memberAuth.User.Id,
            Priority = TaskPriority.High
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var task = await response.ReadAsync<TaskResponse>();
        Assert.Equal(memberAuth.User.Id, task.OwnerId);
    }

    [Fact]
    public async Task GetTasks_FiltersByStatusAndPriority()
    {
        var (client, _) = await _factory.CreateMemberClientAsync();
        await client.CreateTaskAsync(new CreateTaskRequest { Title = "Todo low", Status = TaskItemStatus.Todo, Priority = TaskPriority.Low });
        await client.CreateTaskAsync(new CreateTaskRequest { Title = "Doing high", Status = TaskItemStatus.InProgress, Priority = TaskPriority.High });
        await client.CreateTaskAsync(new CreateTaskRequest { Title = "Done high", Status = TaskItemStatus.Done, Priority = TaskPriority.High });

        var byStatus = await client.GetAsync("/api/tasks?status=InProgress");
        byStatus.EnsureSuccessStatusCode();
        var statusPage = await byStatus.ReadAsync<PagedResult<TaskResponse>>();
        Assert.Single(statusPage.Items);
        Assert.Equal("Doing high", statusPage.Items[0].Title);

        var byPriority = await client.GetAsync("/api/tasks?priority=High");
        byPriority.EnsureSuccessStatusCode();
        var priorityPage = await byPriority.ReadAsync<PagedResult<TaskResponse>>();
        Assert.Equal(2, priorityPage.TotalCount);
        Assert.All(priorityPage.Items, task => Assert.Equal(TaskPriority.High, task.Priority));
    }

    [Fact]
    public async Task GetTasks_SearchIsCaseInsensitiveAcrossTitleAndDescription()
    {
        var (client, _) = await _factory.CreateMemberClientAsync();
        await client.CreateTaskAsync(new CreateTaskRequest { Title = "Write the DEPLOYMENT checklist" });
        await client.CreateTaskAsync(new CreateTaskRequest { Title = "Something else", Description = "remember the deployment notes" });
        await client.CreateTaskAsync(new CreateTaskRequest { Title = "Unrelated chore" });

        var response = await client.GetAsync("/api/tasks?search=deployment");

        response.EnsureSuccessStatusCode();
        var page = await response.ReadAsync<PagedResult<TaskResponse>>();
        Assert.Equal(2, page.TotalCount);
        Assert.DoesNotContain(page.Items, task => task.Title == "Unrelated chore");
    }

    [Fact]
    public async Task GetTasks_SortsByPriorityDescending()
    {
        var (client, _) = await _factory.CreateMemberClientAsync();
        await client.CreateTaskAsync(new CreateTaskRequest { Title = "Low one", Priority = TaskPriority.Low });
        await client.CreateTaskAsync(new CreateTaskRequest { Title = "Critical one", Priority = TaskPriority.Critical });
        await client.CreateTaskAsync(new CreateTaskRequest { Title = "Medium one", Priority = TaskPriority.Medium });

        var response = await client.GetAsync("/api/tasks?sortBy=Priority&sortDir=Desc");

        response.EnsureSuccessStatusCode();
        var page = await response.ReadAsync<PagedResult<TaskResponse>>();
        Assert.Equal(new[] { "Critical one", "Medium one", "Low one" }, page.Items.Select(task => task.Title).ToArray());
    }

    [Fact]
    public async Task GetTasks_SortsByDueDateAscendingWithUndatedTasksLast()
    {
        var (client, _) = await _factory.CreateMemberClientAsync();
        await client.CreateTaskAsync(new CreateTaskRequest { Title = "Later", DueDateUtc = DateTime.UtcNow.AddDays(3) });
        await client.CreateTaskAsync(new CreateTaskRequest { Title = "No date" });
        await client.CreateTaskAsync(new CreateTaskRequest { Title = "Sooner", DueDateUtc = DateTime.UtcNow.AddDays(1) });

        var response = await client.GetAsync("/api/tasks?sortBy=DueDate&sortDir=Asc");

        response.EnsureSuccessStatusCode();
        var page = await response.ReadAsync<PagedResult<TaskResponse>>();
        Assert.Equal(new[] { "Sooner", "Later", "No date" }, page.Items.Select(task => task.Title).ToArray());
    }

    [Fact]
    public async Task GetTasks_PaginatesWithMetadata()
    {
        var (client, _) = await _factory.CreateMemberClientAsync();
        for (var index = 1; index <= 5; index++)
        {
            await client.CreateTaskAsync(new CreateTaskRequest { Title = $"Task {index}" });
        }

        var response = await client.GetAsync("/api/tasks?page=2&pageSize=2&sortBy=CreatedAt&sortDir=Asc");

        response.EnsureSuccessStatusCode();
        var page = await response.ReadAsync<PagedResult<TaskResponse>>();
        Assert.Equal(2, page.Items.Count);
        Assert.Equal(2, page.Page);
        Assert.Equal(2, page.PageSize);
        Assert.Equal(5, page.TotalCount);
        Assert.Equal(3, page.TotalPages);
        Assert.Equal(new[] { "Task 3", "Task 4" }, page.Items.Select(task => task.Title).ToArray());
    }

    [Fact]
    public async Task GetTasks_WithPageSizeAboveTheLimit_Returns400()
    {
        var (client, _) = await _factory.CreateMemberClientAsync();

        var response = await client.GetAsync("/api/tasks?pageSize=500");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadProblemAsync();
        var errors = problem["errors"]!.AsObject();
        Assert.Contains(errors, pair => pair.Key.Contains("pageSize", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GetTasks_WithInvalidStatusValue_Returns400()
    {
        var (client, _) = await _factory.CreateMemberClientAsync();

        var response = await client.GetAsync("/api/tasks?status=Banana");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
