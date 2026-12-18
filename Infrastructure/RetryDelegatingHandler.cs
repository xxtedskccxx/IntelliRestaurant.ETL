using System.Net;
using Microsoft.Extensions.Logging;

namespace IntelliRestaurant.ETL.Infrastructure;

/// <summary>
/// DelegatingHandler HTTP con reintentos y backoff exponencial ante fallos transitorios (5xx, 429 o red).
/// </summary>
public sealed class RetryDelegatingHandler : DelegatingHandler
{
    private readonly ILogger<RetryDelegatingHandler> _logger;
    private readonly int _maxRetries;
    private readonly TimeSpan _baseDelay;

    public RetryDelegatingHandler(
        ILogger<RetryDelegatingHandler> logger,
        int maxRetries = 3,
        TimeSpan? baseDelay = null)
    {
        _logger     = logger;
        _maxRetries = maxRetries;
        _baseDelay  = baseDelay ?? TimeSpan.FromMilliseconds(250);
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var response = await base.SendAsync(request, cancellationToken);
                if (!IsTransient(response.StatusCode) || attempt >= _maxRetries)
                    return response;

                var delay = ComputeDelay(attempt);
                _logger.LogWarning(
                    "[HttpRetry] HTTP {Status} en {Url}. Reintento {Attempt}/{Max} en {Ms}ms",
                    (int)response.StatusCode, request.RequestUri, attempt + 1, _maxRetries, (int)delay.TotalMilliseconds);

                response.Dispose();
                await Task.Delay(delay, cancellationToken);
            }
            catch (HttpRequestException ex) when (attempt < _maxRetries)
            {
                var delay = ComputeDelay(attempt);
                _logger.LogWarning(
                    ex,
                    "[HttpRetry] Error de red en {Url}. Reintento {Attempt}/{Max} en {Ms}ms",
                    request.RequestUri, attempt + 1, _maxRetries, (int)delay.TotalMilliseconds);

                await Task.Delay(delay, cancellationToken);
            }
        }
    }

    private static bool IsTransient(HttpStatusCode statusCode)
        => (int)statusCode >= 500 || statusCode == HttpStatusCode.TooManyRequests;

    private TimeSpan ComputeDelay(int attempt)
        => TimeSpan.FromMilliseconds(_baseDelay.TotalMilliseconds * Math.Pow(2, attempt));
}
