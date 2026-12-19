using EnterpriseOperations.Application.Models;
using Microsoft.AspNetCore.RateLimiting;

namespace EnterpriseOperations.API.Extensions;

public static class PublicDemo
{
    private const string Policy = "public-demo";

    public static IServiceCollection AddPublicDemo(this IServiceCollection services)
    {
        services.AddOpenApi("demo", options =>
        {
            options.ShouldInclude = description => description.GroupName == "demo";
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info.Title = "EnterpriseOperationsAPI | Read-only demo";
                document.Info.Description = "Fictional tasks held in memory. No account or database connection required.";
                // Use the browser origin even when the Azure ingress terminates TLS.
                document.Servers = [new Microsoft.OpenApi.OpenApiServer { Url = "/" }];
                return Task.CompletedTask;
            });
        });

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddFixedWindowLimiter(Policy, limit =>
            {
                limit.PermitLimit = 60;
                limit.Window = TimeSpan.FromMinutes(1);
                limit.QueueLimit = 0;
            });
        });
        return services;
    }

    public static void MapPublicDemo(this WebApplication app)
    {
        app.UseRateLimiter();
        app.UseSwaggerUI(options =>
        {
            options.RoutePrefix = "swagger";
            options.SwaggerEndpoint("/docs/demo.json", "Public demo");
            options.DocumentTitle = "EnterpriseOperationsAPI | Demo reference";
            options.ConfigObject.ValidatorUrl = null;
        });

        // Keep the full development document outside the public route.
        app.MapOpenApi("/docs/{documentName:regex(^demo$)}.json")
            .AllowAnonymous().RequireRateLimiting(Policy);

        app.MapGet("/", (IWebHostEnvironment environment) =>
            Results.File(Path.Combine(environment.ContentRootPath, "wwwroot", "index.html"), "text/html; charset=utf-8"))
            .ExcludeFromDescription().AllowAnonymous().RequireRateLimiting(Policy);

        app.MapGet("/api/demo/tasks", Query)
            .WithGroupName("demo").WithTags("Tasks")
            .WithSummary("Browse sample operational tasks")
            .WithDescription("Filter by isCompleted or searchTerm. Sort by createdAt or title, asc or desc. Page size 1–10. Shared limit of 60 requests per minute per instance across the demo page, schema and task API.")
            .Produces<PagedResult<SampleTask>>()
            .ProducesProblem(400).Produces(429)
            .AllowAnonymous().RequireRateLimiting(Policy);
    }

    public record SampleTask(int Id, string Title, bool IsCompleted, DateOnly CreatedAt);

    private static readonly SampleTask[] Tasks =
    [
        new(101, "Confirm venue capacity", true, new(2026, 11, 2)),
        new(102, "Review supplier agreements", true, new(2026, 11, 3)),
        new(103, "Approve the catering estimate", false, new(2026, 11, 4)),
        new(104, "Verify registration totals", true, new(2026, 11, 5)),
        new(105, "Schedule the technical rehearsal", false, new(2026, 11, 6)),
        new(106, "Confirm speaker arrival times", false, new(2026, 11, 7)),
        new(107, "Publish the venue map", true, new(2026, 11, 8)),
        new(108, "Review accessibility requests", false, new(2026, 11, 9)),
        new(109, "Reconcile supplier invoices", false, new(2026, 11, 10)),
        new(110, "Prepare registration desks", true, new(2026, 11, 11)),
        new(111, "Send the final delegate briefing", false, new(2026, 11, 12)),
        new(112, "Check the venue network", true, new(2026, 11, 13))
    ];

    private static IResult Query(int pageNumber = 1, int pageSize = 4,
        bool? isCompleted = null, string? searchTerm = null,
        string sortBy = "createdAt", string sortDirection = "desc")
    {
        if (pageNumber is < 1 or > 1000 || pageSize is < 1 or > 10 || searchTerm?.Length > 80 ||
            sortBy is not ("createdAt" or "title") || sortDirection is not ("asc" or "desc"))
            return Results.Problem(statusCode: 400, title: "Invalid demo query",
                detail: "Use pageNumber 1–1000, pageSize 1–10, searchTerm up to 80 characters, sortBy createdAt or title, and sortDirection asc or desc.");

        IEnumerable<SampleTask> matches = Tasks;
        if (isCompleted.HasValue)
            matches = matches.Where(task => task.IsCompleted == isCompleted.Value);
        if (!string.IsNullOrWhiteSpace(searchTerm))
            matches = matches.Where(task => task.Title.Contains(searchTerm.Trim(), StringComparison.OrdinalIgnoreCase));

        var ordered = (sortBy, sortDirection) switch
        {
            ("title", "asc") => matches.OrderBy(t => t.Title, StringComparer.OrdinalIgnoreCase),
            ("title", "desc") => matches.OrderByDescending(t => t.Title, StringComparer.OrdinalIgnoreCase),
            ("createdAt", "asc") => matches.OrderBy(t => t.CreatedAt),
            _ => matches.OrderByDescending(t => t.CreatedAt)
        };
        return Results.Ok(new PagedResult<SampleTask>
        {
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalCount = matches.Count(),
            Items = ordered.ThenBy(t => t.Id).Skip((pageNumber - 1) * pageSize).Take(pageSize).ToArray()
        });
    }
}
