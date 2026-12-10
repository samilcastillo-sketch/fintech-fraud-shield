using System.Text;
using FraudShield.Api.Data;
using FraudShield.Api.Hubs;
using FraudShield.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSignalR();

// Database provider: SQLite by default for zero-config local execution; Postgres when configured
var dbProvider = builder.Configuration["Database:Provider"] ?? "Sqlite";
if (string.Equals(dbProvider, "Postgres", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddDbContext<FraudDbContext>(opt =>
        opt.UseNpgsql(builder.Configuration.GetConnectionString("Postgres")));
}
else
{
    var sqliteConn = builder.Configuration.GetConnectionString("Sqlite") ?? "Data Source=fraudshield.db";
    builder.Services.AddDbContext<FraudDbContext>(opt => opt.UseSqlite(sqliteConn));
}

// JWT Authentication
var jwtKey = builder.Configuration["Jwt:Key"] ?? "FraudShield-Super-Secret-Signing-Key-Change-In-Prod-2026!";
var issuer = builder.Configuration["Jwt:Issuer"] ?? "FraudShield.Api";
var audience = builder.Configuration["Jwt:Audience"] ?? "FraudShield.Soc";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = issuer,
            ValidAudience = audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        };
    });

builder.Services.AddAuthorization();

// CORS for React dev server & Docker Nginx frontend
var allowedOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>()
    ?? ["http://localhost:5173", "http://127.0.0.1:5173", "http://localhost:3000"];

builder.Services.AddCors(opt =>
{
    opt.AddPolicy("SocCors", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

// Typed Python ML HTTP client
var mlBaseUrl = builder.Configuration["MlService:BaseUrl"] ?? "http://localhost:8000";
builder.Services.AddHttpClient<IMlScoringClient, MlScoringClient>(client =>
{
    client.BaseAddress = new Uri(mlBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(5);
});

builder.Services.AddScoped<IFraudRulesEngine, FraudRulesEngine>();
builder.Services.AddScoped<ITransactionEvaluationService, TransactionEvaluationService>();
builder.Services.AddSingleton<TransactionSimulatorService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<TransactionSimulatorService>());

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<FraudDbContext>();
    await db.Database.EnsureCreatedAsync();
    await FraudDbContext.SeedAsync(db);
}

app.UseSwagger();
app.UseSwaggerUI();

app.UseCors("SocCors");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<FraudHub>("/hubs/fraud");

app.Run();

public partial class Program;
