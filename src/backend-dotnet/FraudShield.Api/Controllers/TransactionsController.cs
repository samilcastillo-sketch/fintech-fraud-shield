using FraudShield.Api.Contracts;
using FraudShield.Api.Data;
using FraudShield.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FraudShield.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TransactionsController(
    FraudDbContext db,
    ITransactionEvaluationService evaluationService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<TransactionDto>>> GetAll(
        [FromQuery] string? riskLevel = null,
        [FromQuery] string? decision = null,
        [FromQuery] string? search = null,
        [FromQuery] int limit = 80,
        CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, 250);
        var query = db.Transactions.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(riskLevel) && riskLevel != "ALL")
        {
            query = query.Where(t => t.RiskLevel == riskLevel.ToUpperInvariant());
        }

        if (!string.IsNullOrWhiteSpace(decision) && decision != "ALL")
        {
            query = query.Where(t => t.Decision == decision.ToUpperInvariant());
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(t =>
                t.ExternalTxId.ToLower().Contains(term) ||
                t.CardholderName.ToLower().Contains(term) ||
                t.MerchantName.ToLower().Contains(term) ||
                t.AccountId.ToLower().Contains(term));
        }

        var rows = await query
            .OrderByDescending(t => t.CreatedAt)
            .Take(limit)
            .ToListAsync(ct);

        return Ok(rows.Select(TransactionEvaluationService.MapToDto).ToList());
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<TransactionDto>> GetById(Guid id, CancellationToken ct = default)
    {
        var row = await db.Transactions.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct);
        return row is null ? NotFound() : Ok(TransactionEvaluationService.MapToDto(row));
    }

    [HttpGet("{id:guid}/audit")]
    public async Task<IActionResult> GetAuditTrail(Guid id, CancellationToken ct = default)
    {
        var logs = await db.AuditLogs.AsNoTracking()
            .Where(a => a.TransactionId == id)
            .OrderByDescending(a => a.Timestamp)
            .ToListAsync(ct);

        return Ok(logs);
    }

    [HttpGet("metrics")]
    public async Task<ActionResult<DashboardMetricsDto>> GetMetrics(CancellationToken ct = default)
    {
        return Ok(await evaluationService.GetMetricsAsync(ct));
    }

    [HttpPost("evaluate")]
    public async Task<ActionResult<TransactionDto>> Evaluate(
        [FromBody] EvaluateTransactionRequest request,
        CancellationToken ct = default)
    {
        var actor = User.Identity?.Name ?? "manual-gateway";
        var dto = await evaluationService.EvaluateAsync(request, actor, ct);
        return CreatedAtAction(nameof(GetById), new { id = dto.Id }, dto);
    }

    [HttpPost("{id:guid}/review")]
    [Authorize]
    public async Task<ActionResult<TransactionDto>> Review(
        Guid id,
        [FromBody] AnalystReviewRequest request,
        CancellationToken ct = default)
    {
        var analyst = User.Identity?.Name ?? "soc-analyst";
        var updated = await evaluationService.ReviewAsync(id, request, analyst, ct);
        return updated is null ? NotFound() : Ok(updated);
    }
}
