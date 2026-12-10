using FraudShield.Api.Contracts;

namespace FraudShield.Api.Services;

public interface IMlScoringClient
{
    Task<(MlPredictResponse? Prediction, bool FallbackUsed)> PredictAsync(MlPredictRequest request, CancellationToken ct = default);
    Task<MlHealthResponse?> GetHealthAsync(CancellationToken ct = default);
}

public class MlScoringClient(HttpClient httpClient, ILogger<MlScoringClient> logger) : IMlScoringClient
{
    public async Task<(MlPredictResponse? Prediction, bool FallbackUsed)> PredictAsync(
        MlPredictRequest request,
        CancellationToken ct = default)
    {
        try
        {
            using var response = await httpClient.PostAsJsonAsync("/predict", request, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("ML service returned HTTP {StatusCode}; activating rule-only fallback", response.StatusCode);
                return (null, true);
            }

            var payload = await response.Content.ReadFromJsonAsync<MlPredictResponse>(cancellationToken: ct);
            if (payload is null)
            {
                return (null, true);
            }

            return (payload, false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "ML service unavailable; using deterministic fallback engine");
            return (null, true);
        }
    }

    public async Task<MlHealthResponse?> GetHealthAsync(CancellationToken ct = default)
    {
        try
        {
            return await httpClient.GetFromJsonAsync<MlHealthResponse>("/health", ct);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "ML health check failed");
            return null;
        }
    }
}
