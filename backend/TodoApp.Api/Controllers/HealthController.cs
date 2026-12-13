using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using TodoApp.Api.Configuration;

namespace TodoApp.Api.Controllers;

/// <summary>
/// Exposes API health and startup metadata for operational verification.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public sealed class HealthController : ControllerBase
{
    private readonly TimeProvider _timeProvider;
    private readonly ApiOptions _apiOptions;

    public HealthController(TimeProvider timeProvider, IOptions<ApiOptions> apiOptions)
    {
        _timeProvider = timeProvider;
        _apiOptions = apiOptions.Value;
    }

    /// <summary>
    /// Returns the current API health status and server UTC timestamp.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(HealthStatusResponse), StatusCodes.Status200OK)]
    public ActionResult<HealthStatusResponse> Get()
    {
        return Ok(new HealthStatusResponse(
            Status: "Healthy",
            Application: _apiOptions.ApplicationName,
            TimestampUtc: _timeProvider.GetUtcNow()));
    }
}

/// <summary>
/// Response payload returned by the API health endpoint.
/// </summary>
public sealed record HealthStatusResponse(
    string Status,
    string Application,
    DateTimeOffset TimestampUtc);
