using FraudShield.Api.Contracts;
using FraudShield.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace FraudShield.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class SimulatorController(TransactionSimulatorService simulator) : ControllerBase
{
    [HttpGet("status")]
    public IActionResult GetStatus()
    {
        return Ok(new { isRunning = simulator.IsRunning, mode = simulator.Mode });
    }

    [HttpPost("toggle")]
    public IActionResult Toggle([FromQuery] bool? running = null, [FromQuery] string? mode = null)
    {
        bool nextState = running ?? !simulator.IsRunning;
        simulator.SetRunning(nextState, mode);
        return Ok(new { isRunning = simulator.IsRunning, mode = simulator.Mode });
    }

    [HttpPost("burst")]
    public async Task<IActionResult> TriggerBurst([FromBody] SimulatorBurstRequest request, CancellationToken ct = default)
    {
        var generated = await simulator.GenerateBurstAsync(request.Pattern, request.Count, ct);
        return Ok(new { count = generated.Count, items = generated });
    }
}
