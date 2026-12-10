using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using FraudShield.Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;

namespace FraudShield.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController(IConfiguration config) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    public ActionResult<LoginResponse> Login([FromBody] LoginRequest request)
    {
        var role = request.Username.Trim().ToLowerInvariant() switch
        {
            "admin" or "admin@fraudshield.local" when request.Password == "FraudShield!2026" => "LeadAnalyst",
            "analyst" or "analyst@fraudshield.local" when request.Password == "Analyst!2026" => "FraudAnalyst",
            _ => string.Empty
        };

        if (string.IsNullOrEmpty(role))
        {
            return Unauthorized(new { message = "Invalid credentials." });
        }

        var jwtKey = config["Jwt:Key"] ?? "FraudShield-Super-Secret-Signing-Key-Change-In-Prod-2026!";
        var issuer = config["Jwt:Issuer"] ?? "FraudShield.Api";
        var audience = config["Jwt:Audience"] ?? "FraudShield.Soc";
        var expiresAt = DateTimeOffset.UtcNow.AddHours(12);

        var claims = new[]
        {
            new Claim(ClaimTypes.Name, request.Username),
            new Claim(ClaimTypes.Role, role),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };

        var creds = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            SecurityAlgorithms.HmacSha256
        );

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expiresAt.UtcDateTime,
            signingCredentials: creds
        );

        return Ok(new LoginResponse(
            Token: new JwtSecurityTokenHandler().WriteToken(token),
            Username: request.Username,
            Role: role,
            ExpiresAt: expiresAt
        ));
    }
}
