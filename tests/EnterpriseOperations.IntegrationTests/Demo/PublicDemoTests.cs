using EnterpriseOperations.API.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace EnterpriseOperations.IntegrationTests.Demo;

public class PublicDemoTests
{
    private static async Task<WebApplication> StartAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddApiServices().AddPublicDemo();
        var app = builder.Build();
        app.MapGet("/other", () => "outside the demo");
        app.MapPublicDemo();
        await app.StartAsync();
        return app;
    }

    [Fact]
    public async Task Query_FiltersSortsAndPaginates()
    {
        await using var app = await StartAsync();
        using var client = app.GetTestClient();
        var page = await client.GetFromJsonAsync<JsonElement>(
            "/api/demo/tasks?searchTerm=VENUE&isCompleted=true&sortBy=title&sortDirection=asc&pageSize=1&pageNumber=2",
            TestContext.Current.CancellationToken);
        Assert.Equal(3, page.GetProperty("totalCount").GetInt32());
        Assert.Equal(3, page.GetProperty("totalPages").GetInt32());
        var items = page.GetProperty("items");
        Assert.Equal(1, items.GetArrayLength());
        Assert.Equal(101, items[0].GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task Demo_RejectsInvalidPagingAndWrites()
    {
        await using var app = await StartAsync();
        using var client = app.GetTestClient();
        var ct = TestContext.Current.CancellationToken;
        using var invalid = await client.GetAsync("/api/demo/tasks?pageSize=11", ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var write = await client.PostAsync("/api/demo/tasks", null, ct);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, write.StatusCode);
    }

    [Fact]
    public async Task Swagger_ListsOnlyThePublicQuery()
    {
        await using var app = await StartAsync();
        using var client = app.GetTestClient();
        var ct = TestContext.Current.CancellationToken;
        var schema = await client.GetFromJsonAsync<JsonElement>("/docs/demo.json", ct);
        var server = Assert.Single(schema.GetProperty("servers").EnumerateArray());
        Assert.Equal("/", server.GetProperty("url").GetString());
        var path = Assert.Single(schema.GetProperty("paths").EnumerateObject());
        Assert.Equal("/api/demo/tasks", path.Name);
        Assert.True(path.Value.TryGetProperty("get", out _));
        using var other = await client.GetAsync("/docs/v1.json", ct);
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        var html = await client.GetStringAsync("/swagger/index.html", ct);
        Assert.Contains("swagger-ui", html);
        var script = await client.GetStringAsync("/swagger/index.js", ct);
        Assert.Contains("/docs/demo.json", script);
    }

    [Fact]
    public async Task RateLimit_LeavesOtherRoutesAvailable()
    {
        await using var app = await StartAsync();
        using var client = app.GetTestClient();
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < 60; i++)
        {
            using var ok = await client.GetAsync("/api/demo/tasks", ct);
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }
        using var limited = await client.GetAsync("/api/demo/tasks", ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        using var other = await client.GetAsync("/other", ct);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }
}

