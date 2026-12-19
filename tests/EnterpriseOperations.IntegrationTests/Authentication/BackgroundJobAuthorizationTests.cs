using EnterpriseOperations.IntegrationTests.Infrastructure;
using System.Net;
using System.Net.Http.Headers;

namespace EnterpriseOperations.IntegrationTests.Authentication;

[Collection(IntegrationTestCollection.Name)]
public class BackgroundJobAuthorizationTests(MsSqlContainerFixture sql)
{
    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("Operator", HttpStatusCode.Forbidden)]
    [InlineData("Admin", HttpStatusCode.ServiceUnavailable)]
    public async Task Enqueue_WhenJobsAreDisabled_ChecksAccessBeforeAvailability(
        string? role, HttpStatusCode expected)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new CustomWebApplicationFactory(sql.ConnectionString);
        using var client = factory.CreateClient();

        if (role is not null)
        {
            var email = $"jobs-{role}@example.com";
            var password = $"Test!9a{Guid.NewGuid():N}";
            await factory.CreateUserWithRoleAsync(email, password, role);
            var token = await factory.LoginAsync(client, email, password, ct);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await client.PostAsync("/api/BackgroundJobs/external-system-status", null, ct);
        Assert.Equal(expected, response.StatusCode);
    }
}
