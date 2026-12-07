using KhaledTasks.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KhaledTasks.Api.Data;

/// <summary>
/// Creates the administrator account from configuration and, when SeedDemoData is on,
/// a demo member with a few tasks so the API can be explored straight after start-up.
/// </summary>
public static class DbSeeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration, ILogger logger, CancellationToken cancellationToken = default)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var hasher = services.GetRequiredService<IPasswordHasher<AppUser>>();
        var clock = services.GetRequiredService<TimeProvider>();
        var now = clock.GetUtcNow().UtcDateTime;

        var adminEmail = configuration["Admin:Email"];
        var adminPassword = configuration["Admin:Password"];

        if (!string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrWhiteSpace(adminPassword))
        {
            var normalized = adminEmail.Trim().ToLowerInvariant();
            if (!await db.Users.AnyAsync(u => u.NormalizedEmail == normalized, cancellationToken))
            {
                var admin = new AppUser
                {
                    Email = adminEmail.Trim(),
                    NormalizedEmail = normalized,
                    FullName = configuration["Admin:FullName"] ?? "Administrator",
                    Role = UserRoles.Admin,
                    CreatedAtUtc = now
                };
                admin.PasswordHash = hasher.HashPassword(admin, adminPassword);
                db.Users.Add(admin);
                await db.SaveChangesAsync(cancellationToken);
                logger.LogInformation("Seeded administrator {Email}", admin.Email);
            }
        }

        if (!configuration.GetValue("SeedDemoData", false))
        {
            return;
        }

        var demoEmail = "demo@khaledtasks.local";
        var demoNormalized = demoEmail.ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.NormalizedEmail == demoNormalized, cancellationToken))
        {
            return;
        }

        var demo = new AppUser
        {
            Email = demoEmail,
            NormalizedEmail = demoNormalized,
            FullName = "Demo Member",
            Role = UserRoles.Member,
            CreatedAtUtc = now
        };
        demo.PasswordHash = hasher.HashPassword(demo, "Demo#12345");
        db.Users.Add(demo);
        await db.SaveChangesAsync(cancellationToken);

        var tasks = new[]
        {
            new TaskItem { Title = "Write the API contract for the tasks module", Description = "Document every endpoint, the status codes and the problem details shape.", Status = TaskItemStatus.Done, Priority = TaskPriority.High, OwnerId = demo.Id, CreatedAtUtc = now.AddDays(-6), UpdatedAtUtc = now.AddDays(-2), DueDateUtc = now.AddDays(-2) },
            new TaskItem { Title = "Add refresh token rotation", Description = "Rotate on every refresh and revoke the whole family when a used token comes back.", Status = TaskItemStatus.InProgress, Priority = TaskPriority.Critical, OwnerId = demo.Id, CreatedAtUtc = now.AddDays(-3), UpdatedAtUtc = now.AddDays(-1), DueDateUtc = now.AddDays(1) },
            new TaskItem { Title = "Cover the auth flow with integration tests", Description = "Register, login, refresh, reuse detection and role checks.", Status = TaskItemStatus.Todo, Priority = TaskPriority.Medium, OwnerId = demo.Id, CreatedAtUtc = now.AddDays(-2), UpdatedAtUtc = now.AddDays(-2), DueDateUtc = now.AddDays(3) },
            new TaskItem { Title = "Prepare the deployment checklist", Description = "Environment variables, SQLite backup and log retention.", Status = TaskItemStatus.Todo, Priority = TaskPriority.Low, OwnerId = demo.Id, CreatedAtUtc = now.AddDays(-1), UpdatedAtUtc = now.AddDays(-1), DueDateUtc = now.AddDays(7) }
        };
        db.Tasks.AddRange(tasks);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded demo member {Email} with {Count} tasks", demoEmail, tasks.Length);
    }
}
