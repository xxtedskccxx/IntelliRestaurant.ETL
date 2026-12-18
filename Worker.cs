using IntelliRestaurant.ETL.Abstractions;
using IntelliRestaurant.ETL.Extractors;
using IntelliRestaurant.ETL.Models;
using IntelliRestaurant.ETL.Staging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace IntelliRestaurant.ETL;

/// <summary>
/// Orquestador principal del proceso ETL (BackgroundService .NET 9).
/// Coordina la extracción paralela de las 3 fuentes y la carga en staging.
/// </summary>
public class Worker : BackgroundService
{
    private readonly IExtractor<EncuestaRecord> _csvExtractor;
    private readonly IExtractor<PlatoRecord>    _dbExtractor;
    private readonly IExtractor<MealApiRecord>  _apiExtractor;
    private readonly StagingLoader              _stagingLoader;
    private readonly ILogger<Worker>            _logger;
    private readonly IHostApplicationLifetime   _lifetime;

    public Worker(
        IExtractor<EncuestaRecord> csvExtractor,
        IExtractor<PlatoRecord>    dbExtractor,
        IExtractor<MealApiRecord>  apiExtractor,
        StagingLoader              stagingLoader,
        ILogger<Worker>            logger,
        IHostApplicationLifetime   lifetime)
    {
        _csvExtractor  = csvExtractor;
        _dbExtractor   = dbExtractor;
        _apiExtractor  = apiExtractor;
        _stagingLoader = stagingLoader;
        _logger        = logger;
        _lifetime      = lifetime;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var swTotal = Stopwatch.StartNew();

        _logger.LogInformation("╔══════════════════════════════════════════════════╗");
        _logger.LogInformation("║   IntelliRestaurant ETL — Proceso de Extracción ║");
        _logger.LogInformation("║   Inicio: {Fecha}                        ║", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        _logger.LogInformation("╚══════════════════════════════════════════════════╝");

        try
        {
            // ── FASE 1: EXTRACCIÓN PARALELA (3 fuentes simultáneas) ──────────
            _logger.LogInformation("▶ FASE 1: Extracción paralela iniciada...");

            var tareacsv = _csvExtractor.ExtraerAsync(stoppingToken);
            var tareaDb  = _dbExtractor.ExtraerAsync(stoppingToken);
            var tareaApi = _apiExtractor.ExtraerAsync(stoppingToken);

            await Task.WhenAll(tareacsv, tareaDb, tareaApi);

            var encuestas = (await tareacsv).ToList();
            var platos    = (await tareaDb).ToList();
            var recetas   = (await tareaApi).ToList();

            _logger.LogInformation("✅ FASE 1 — CSV: {C} | BD: {D} | API: {A}",
                encuestas.Count, platos.Count, recetas.Count);

            // ── FASE 2: CARGA EN STAGING (JSON + SQL simultáneos) ────────────
            _logger.LogInformation("▶ FASE 2: Persistiendo en staging...");

            var jsonTask = Task.WhenAll(
                _stagingLoader.GuardarEnArchivoAsync(encuestas, "encuestas", stoppingToken),
                _stagingLoader.GuardarEnArchivoAsync(platos,    "platos",    stoppingToken),
                _stagingLoader.GuardarEnArchivoAsync(recetas,   "recetas",   stoppingToken));

            var sqlTask = _stagingLoader.CargarEnBdAsync(encuestas, platos, recetas, stoppingToken);

            await Task.WhenAll(jsonTask, sqlTask);

            swTotal.Stop();

            await _stagingLoader.GenerarReporteHtmlAsync(
                encuestas.Count,
                platos.Count,
                recetas.Count,
                swTotal.ElapsedMilliseconds,
                DateTime.UtcNow,
                stoppingToken);

            // ── RESUMEN FINAL ────────────────────────────────────────────────
            _logger.LogInformation("╔══════════════════════════════════════════════════╗");
            _logger.LogInformation("║  ETL COMPLETADO EXITOSAMENTE                    ║");
            _logger.LogInformation("║  Tiempo total : {Ms}ms                          ║", swTotal.ElapsedMilliseconds);
            _logger.LogInformation("║  Encuestas CSV: {C,5} registros                 ║", encuestas.Count);
            _logger.LogInformation("║  Platos BD    : {D,5} registros                 ║", platos.Count);
            _logger.LogInformation("║  Recetas API  : {A,5} registros                 ║", recetas.Count);
            _logger.LogInformation("╚══════════════════════════════════════════════════╝");
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("⚠ Proceso ETL cancelado.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Error crítico en el proceso ETL: {Msg}", ex.Message);
        }
        finally
        {
            _lifetime.StopApplication();
        }
    }
}
