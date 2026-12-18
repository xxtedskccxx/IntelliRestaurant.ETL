using System.Net;
using System.Text;
using System.Text.Json;
using IntelliRestaurant.ETL.Configuration;
using IntelliRestaurant.ETL.Extractors;
using IntelliRestaurant.ETL.Infrastructure;
using IntelliRestaurant.ETL.Models;
using IntelliRestaurant.ETL.Staging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace IntelliRestaurant.ETL.Tests;

public class EtlPipelineTests : IDisposable
{
    private readonly string _tempDir;

    public EtlPipelineTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"intellirestaurant-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    [Fact]
    public async Task CsvExtractor_GeneratesSampleFile_WhenMissing_AndReturnsValidRecords()
    {
        var csvPath = Path.Combine(_tempDir, "encuestas.csv");
        var settings = new ExtractorSettings { Csv = new CsvSettings { FilePath = csvPath } };
        var extractor = new CsvExtractor(settings, NullLogger<CsvExtractor>.Instance);

        var records = (await extractor.ExtraerAsync()).ToList();

        Assert.True(File.Exists(csvPath));
        Assert.Equal(10, records.Count);
        Assert.All(records, r => Assert.InRange(r.Calificacion, 1, 5));
    }

    [Fact]
    public async Task CsvExtractor_FiltersOutRatingsOutsideValidRange()
    {
        var csvPath = Path.Combine(_tempDir, "mixed.csv");
        await File.WriteAllLinesAsync(csvPath, new[]
        {
            "PlatoNombre,Calificacion,Comentario,NombreCliente,FechaEncuesta",
            "Pasta,5,Excelente,Ana,2026-01-01",
            "Sopa,0,Invalida baja,Luis,2026-01-02",
            "Pizza,6,Invalida alta,Marta,2026-01-03",
            "Ceviche,4,Muy bueno,Carlos,2026-01-04"
        });

        var settings = new ExtractorSettings { Csv = new CsvSettings { FilePath = csvPath } };
        var extractor = new CsvExtractor(settings, NullLogger<CsvExtractor>.Instance);

        var records = (await extractor.ExtraerAsync()).ToList();

        Assert.Equal(2, records.Count);
        Assert.Contains(records, r => r.PlatoNombre == "Pasta");
        Assert.Contains(records, r => r.PlatoNombre == "Ceviche");
    }

    [Fact]
    public async Task ApiExtractor_FetchesCategoriesInParallel_AndDegradesGracefullyOnHttpError()
    {
        var handler = new StubHttpMessageHandler(req =>
        {
            var url = req.RequestUri?.ToString() ?? string.Empty;
            if (url.Contains("BrokenCat"))
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);

            var payload = new
            {
                meals = Enumerable.Range(1, 7).Select(i => new
                {
                    idMeal = $"{i}",
                    strMeal = $"Dish {i}",
                    strCategory = "Seafood",
                    strArea = "Italian",
                    strMealThumb = $"https://img.example/{i}.jpg"
                })
            };

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
        });

        var factory = new StubHttpClientFactory(new HttpClient(handler)
        {
            BaseAddress = new Uri("https://www.themealdb.com/api/json/v1/1/")
        });

        var settings = new ExtractorSettings
        {
            Api = new ApiSettings { Categorias = new List<string> { "Seafood", "BrokenCat" } }
        };

        var extractor = new ApiExtractor(factory, settings, NullLogger<ApiExtractor>.Instance);

        var records = (await extractor.ExtraerAsync()).ToList();

        // Caps at 5 per valid category and ignores the failing category without throwing
        Assert.Equal(5, records.Count);
    }

    [Fact]
    public async Task StagingLoader_WritesJsonAndVisualHtmlReport()
    {
        var stagingDir = Path.Combine(_tempDir, "staging");
        var settings = new ExtractorSettings { Staging = new StagingSettings { Directorio = stagingDir } };
        var loader = new StagingLoader(settings, NullLogger<StagingLoader>.Instance);

        var sample = new[]
        {
            new EncuestaRecord
            {
                PlatoNombre = "Lomo Saltado",
                Calificacion = 5,
                Comentario = "Excelente",
                NombreCliente = "Erick",
                FechaEncuesta = new DateTime(2026, 6, 1)
            }
        };

        var jsonPath = await loader.GuardarEnArchivoAsync(sample, "encuestas");
        var htmlPath = await loader.GenerarReporteHtmlAsync(10, 24, 25, 420, new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc));

        Assert.True(File.Exists(jsonPath));
        Assert.True(File.Exists(htmlPath));

        var html = await File.ReadAllTextAsync(htmlPath);
        Assert.Contains("IntelliRestaurant ETL", html);
        Assert.Contains("59", html); // 10 + 24 + 25 total records
        Assert.Contains("420 ms", html);
    }

    [Fact]
    public async Task RetryDelegatingHandler_RetriesTransient503_AndSucceedsOnThirdAttempt()
    {
        var attempts = 0;
        var inner = new StubHttpMessageHandler(_ =>
        {
            attempts++;
            return attempts < 3
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(HttpStatusCode.OK);
        });

        var retryHandler = new RetryDelegatingHandler(
            NullLogger<RetryDelegatingHandler>.Instance,
            maxRetries: 3,
            baseDelay: TimeSpan.FromMilliseconds(5))
        {
            InnerHandler = inner
        };

        using var client = new HttpClient(retryHandler);
        var response = await client.GetAsync("https://example.test/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, attempts);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    private sealed class StubHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }
}
