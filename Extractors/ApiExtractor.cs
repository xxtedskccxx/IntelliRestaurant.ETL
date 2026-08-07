using System.Net.Http.Json;
using IntelliRestaurant.ETL.Abstractions;
using IntelliRestaurant.ETL.Configuration;
using IntelliRestaurant.ETL.Models;
using Microsoft.Extensions.Logging;
using System.Diagnostics;


namespace IntelliRestaurant.ETL.Extractors;

/// <summary>
/// Extrae recetas desde TheMealDB REST API usando IHttpClientFactory.
/// Implementa paralelismo controlado: consulta múltiples categorías simultáneamente.
/// </summary>
public class ApiExtractor : IExtractor<MealApiRecord>
{
    private readonly HttpClient            _httpClient;
    private readonly ExtractorSettings     _settings;
    private readonly ILogger<ApiExtractor> _logger;

    public string Nombre => "ApiExtractor (TheMealDB)";

    public ApiExtractor(IHttpClientFactory httpClientFactory, ExtractorSettings settings, ILogger<ApiExtractor> logger)
    {
        _httpClient = httpClientFactory.CreateClient("TheMealDB");
        _settings   = settings;
        _logger     = logger;
    }

    public async Task<IEnumerable<MealApiRecord>> ExtraerAsync(CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        _logger.LogInformation("[{Extractor}] Consultando {N} categorías: {Cats}",
            Nombre, _settings.Api.Categorias.Count, string.Join(", ", _settings.Api.Categorias));

        // Paralelismo: lanza todas las categorías al mismo tiempo con Task.WhenAll
        var tareas = _settings.Api.Categorias
            .Select(cat => ExtraerPorCategoriaAsync(cat, cancellationToken))
            .ToList();

        var resultados = new List<MealApiRecord>();

        try
        {
            var grupos = await Task.WhenAll(tareas);
            foreach (var grupo in grupos)
                resultados.AddRange(grupo);

            sw.Stop();
            _logger.LogInformation("[{Extractor}] ✅ {Total} recetas en {Ms}ms", Nombre, resultados.Count, sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogError(ex, "[{Extractor}] ❌ Error después de {Ms}ms", Nombre, sw.ElapsedMilliseconds);
            throw;
        }

        return resultados;
    }

    private async Task<IEnumerable<MealApiRecord>> ExtraerPorCategoriaAsync(string categoria, CancellationToken ct)
    {
        try
        {
            _logger.LogDebug("[{Extractor}] → Consultando categoría '{Cat}'", Nombre, categoria);
            var url      = $"filter.php?c={Uri.EscapeDataString(categoria)}";
            var response = await _httpClient.GetFromJsonAsync<MealApiResponse>(url, ct);

            if (response?.Meals is null || response.Meals.Count == 0)
            {
                _logger.LogWarning("[{Extractor}] Sin resultados para '{Cat}'", Nombre, categoria);
                return Enumerable.Empty<MealApiRecord>();
            }

            // Tomamos máximo 5 por categoría para no sobrecargar la API
            return response.Meals.Take(5);
        }
        catch (HttpRequestException ex)
        {
            // Degradación elegante: un fallo en una categoría no detiene el proceso completo
            _logger.LogError(ex, "[{Extractor}] ❌ Error HTTP en categoría '{Cat}'", Nombre, categoria);
            return Enumerable.Empty<MealApiRecord>();
        }
    }
}
