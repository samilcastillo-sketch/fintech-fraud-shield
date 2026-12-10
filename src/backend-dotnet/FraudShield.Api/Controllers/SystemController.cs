using FraudShield.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace FraudShield.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class SystemController(IMlScoringClient mlClient) : ControllerBase
{
    [HttpGet("health")]
    public async Task<IActionResult> Health(CancellationToken ct = default)
    {
        var mlHealth = await mlClient.GetHealthAsync(ct);
        return Ok(new
        {
            gateway = "healthy",
            timestamp = DateTimeOffset.UtcNow,
            mlEngine = mlHealth is not null
                ? new
                {
                    status = mlHealth.Status,
                    online = true,
                    modelVersion = mlHealth.ModelVersion,
                    metrics = mlHealth.Metrics,
                }
                : new
                {
                    status = "degraded-fallback",
                    online = false,
                    modelVersion = "rules-fallback-v1",
                    metrics = new Dictionary<string, double>(),
                }
        });
    }
}
