# EnterpriseOperationsAPI

A .NET 10 Web API for managing operational tasks. Teams can track work, search and sort task lists, and update completion status. SQL Server detects conflicting edits so one person’s changes cannot silently overwrite another’s.

**[Open Task Explorer](https://ca-enterpriseoperations-dev.whitebeach-8d6d1664.italynorth.azurecontainerapps.io/)** · [Swagger UI](https://ca-enterpriseoperations-dev.whitebeach-8d6d1664.italynorth.azurecontainerapps.io/swagger/index.html) · [Sample JSON](https://ca-enterpriseoperations-dev.whitebeach-8d6d1664.italynorth.azurecontainerapps.io/api/demo/tasks?pageNumber=1&pageSize=4&sortBy=title&sortDirection=asc&isCompleted=true&searchTerm=venue) · [CI results](https://github.com/AlanRacic/EnterpriseOperationsAPI/actions/workflows/ci.yml)

## Try the demo

Search for `venue`, select **Completed**, and sort by **Title A–Z**. The result contains three tasks. Choose **View JSON** to see how the query parameters map to the response.

The [read-only demo](EnterpriseOperations.API/Extensions/PublicDemo.cs) uses 12 fictional conference tasks held in memory. It requires no account and makes no SQL Server or Redis calls. The demo page, OpenAPI document and task query share a limit of 60 requests per minute per application instance. The first request after inactivity may take a few seconds.

The authenticated API uses EF Core and SQL Server for persistence. The following example shows how it handles concurrent writes.

## What happens when two people edit the same task?

Both clients read the same task and receive its SQL Server `rowversion` as a Base64 string. The first client saves an update. The second submits an edit based on the original version.

| Request | Result |
| --- | --- |
| First `PUT /api/OperationTasks/{id}` with the current version | `204 No Content` and a new database version |
| Second `PUT` with the original version | `409 Conflict` and the first edit remains intact |

The second client can reload the task, review the changes and resubmit with the latest version. The [integration test](tests/EnterpriseOperations.IntegrationTests/OperationTasks/OperationTaskConcurrencyTests.cs) exercises this sequence through the ASP.NET Core request pipeline against SQL Server 2022.

## Run locally

The Docker Compose setup targets Windows with Docker Desktop running Linux containers. The [development override](docker-compose.override.yml) uses `APPDATA` for User Secrets mounts and publishes ports 8080, 1433 and 6379. Use a trusted development machine.

1. From the repository root, create a local configuration file if you do not already have one.

   ```powershell
   if (-not (Test-Path .env)) { Copy-Item .env.example .env }
   ```

2. Set `SQL_SA_PASSWORD` in `.env` to a strong, unique local SQL Server password. Keep this file out of version control. The Compose configuration accepts the SQL Server container EULA.
3. Start the API, SQL Server and Redis.

   ```powershell
   docker compose up --build -d
   ```

4. Check [liveness](http://localhost:8080/health/live) and [SQL readiness](http://localhost:8080/health/ready). Open the [OpenAPI document](http://localhost:8080/openapi/v1.json) in Development to inspect the request schemas.

Docker Compose waits for SQL Server and Redis to pass their health checks before starting the API. Open [Task Explorer](http://localhost:8080/) or [Swagger UI](http://localhost:8080/swagger/index.html) to try the local demo. If Visual Studio already started a separate Compose stack, stop it before using the same ports from the terminal.

Use `docker compose down` to stop the stack. The named SQL Server volume retains local data.

## Try the task API

Use an HTTP client with the local base URL `http://localhost:8080`. Register a local test account with `POST /register`, then send the same email and password to `POST /login?useCookies=false`. Supply the returned access token as `Authorization: Bearer <accessToken>`.

| Method | Route | Purpose |
| --- | --- | --- |
| POST | `/api/OperationTasks` | Create a task |
| GET | `/api/OperationTasks/paged` | Filter, sort and page tasks on the server |
| GET | `/api/OperationTasks/{id}` | Read a task and its current version |
| PUT | `/api/OperationTasks/{id}` | Update a task using the returned `rowVersion` |
| DELETE | `/api/OperationTasks/{id}` | Delete a task as an Admin |

ASP.NET Core Identity handles bearer authentication. The [controller](EnterpriseOperations.API/Controllers/OperationTasksController.cs) requires authentication for task operations and checks the Admin role for deletion.

## Architecture and implementation

The solution follows Clean Architecture. The [domain](EnterpriseOperations.Domain) defines task state. The [application layer](EnterpriseOperations.Application) defines service and persistence contracts. [Infrastructure](EnterpriseOperations.Infrastructure) implements those contracts, and the [API](EnterpriseOperations.API/Program.cs) wires the layers together.

- **Query performance.** EF Core applies filters, ordering and pagination in SQL Server. The [task service](EnterpriseOperations.Application/Services/OperationTaskService.cs) includes the query parameters and a shared version number in each paged cache key.
- **Cache invalidation.** After a successful create, update or delete, the service increments the version. Subsequent reads use a new set of keys without scanning every cached combination of filters and pages. Docker Compose selects Redis. Tests use in-memory caching.
- **External services.** The HTTP client uses timeout, retry and fallback policies for external status checks. When enabled, Hangfire schedules an hourly status check. [Manual job submission](EnterpriseOperations.API/Controllers/BackgroundJobsController.cs) requires the Admin role and returns 503 when background jobs are disabled.
- **Diagnostics.** Structured logs, OpenTelemetry tracing and separate health endpoints help distinguish an unresponsive process from a database connectivity issue. The API returns Problem Details for handled errors.

## Automated tests

Install the .NET 10 SDK and start Docker. The integration suite provisions its own SQL Server container, so the Compose stack can stay stopped.

```shell
dotnet test --solution ./EnterpriseOperationsAPI.slnx --configuration Release
```

| Suite | Coverage |
| --- | --- |
| [Unit tests](tests/EnterpriseOperations.UnitTests) | xUnit and Moq isolate application services from persistence and caching |
| [Integration tests](tests/EnterpriseOperations.IntegrationTests) | WebApplicationFactory and Testcontainers exercise authentication, permissions, CRUD, paging, concurrency and health checks |

The SQL integration suite applies EF Core migrations, disables development seeding and background jobs, and uses SQL Server for database-specific behavior. The [demo tests](tests/EnterpriseOperations.IntegrationTests/Demo/PublicDemoTests.cs) use an isolated test server. The [CI run after merging the demo](https://github.com/AlanRacic/EnterpriseOperationsAPI/actions/runs/50507907087) passed all 29 tests with no skips.

## Delivery to Azure

1. [CI](.github/workflows/ci.yml) restores, builds and tests the solution for pull requests and pushes to `master`.
2. After CI succeeds on `master`, the [image workflow](.github/workflows/publish-image.yml) publishes the Docker image to GitHub Container Registry with a commit-specific tag.
3. The [deployment workflow](.github/workflows/deploy-azure.yml) authenticates through GitHub OIDC and Microsoft Entra ID, then deploys that image to Azure Container Apps.

The cloud deployment uses Azure SQL Database. Environment variables and secret references supply production settings. Database migrations are managed separately from application startup in production.

## License

[MIT](LICENSE)
