using FraudShield.Api.Contracts;
using FraudShield.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FraudShield.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class RulesController(FraudDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetRules(CancellationToken ct = default)
    {
        var rules = await db.FraudRules.AsNoTracking().OrderBy(r => r.Code).ToListAsync(ct);
        return Ok(rules);
    }

    [HttpPut("{id:guid}")]
    [Authorize]
    public async Task<IActionResult> UpdateRule(Guid id, [FromBody] RuleUpdateRequest request, CancellationToken ct = default)
    {
        var rule = await db.FraudRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule is null) return NotFound();

        rule.IsEnabled = request.IsEnabled;
        rule.Threshold = request.Threshold;
        rule.RiskBoost = request.RiskBoost;
        rule.ForceBlock = request.ForceBlock;
        rule.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);
        return Ok(rule);
    }
}
