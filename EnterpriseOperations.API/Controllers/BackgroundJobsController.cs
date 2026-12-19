using EnterpriseOperations.Infrastructure.BackgroundJobs;
using Hangfire;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EnterpriseOperations.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class BackgroundJobsController(IBackgroundJobClient? jobs = null) : ControllerBase
{
    [HttpPost("external-system-status")]
    public IActionResult EnqueueExternalSystemStatusJob()
    {
        if (jobs is null)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Background jobs are disabled.");
        }

        jobs.Enqueue<ExternalSystemStatusJob>(job => job.CheckStatusAsync());
        return Accepted(new { Message = "External system status job has been enqueued." });
    }
}
