using CsvHelper;
using CsvHelper.Configuration;
using IntelliRestaurant.ETL.Abstractions;
using IntelliRestaurant.ETL.Configuration;
using IntelliRestaurant.ETL.Models;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Globalization;

namespace IntelliRestaurant.ETL.Extractors;

/// <summary>
/// Extrae registros de encuestas de satisfacción desde un archivo CSV.
/// Usa CsvHelper para parsing robusto con validación de columnas.
/// </summary>
public class CsvExtractor : IExtractor<EncuestaRecord>
{
    private readonly ExtractorSettings    _settings;
    private readonly ILogger<CsvExtractor> _logger;

    public string Nombre => "CsvExtractor (Encuestas)";

    public CsvExtractor(ExtractorSettings settings, ILogger<CsvExtractor> logger)
    {
        _settings = settings;
        _logger   = logger;
    }

    public async Task<IEnumerable<EncuestaRecord>> ExtraerAsync(CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        _logger.LogInformation("[{Extractor}] Iniciando extracción desde: {Ruta}", Nombre, _settings.Csv.FilePath);

        if (!File.Exists(_settings.Csv.FilePath))
        {
            _logger.LogWarning("[{Extractor}] Archivo no encontrado. Generando CSV de ejemplo...", Nombre);
            await GenerarCsvEjemploAsync(_settings.Csv.FilePath, cancellationToken);
        }

        var registros = new List<EncuestaRecord>();

        try
        {
            var config = new CsvConfiguration(CultureInfo.InvariantCulture)
            {
                HasHeaderRecord  = true,
                MissingFieldFound = null,
                BadDataFound = ctx =>
                    _logger.LogWarning("[{Extractor}] Dato inválido fila {Row}: {Field}",
                        Nombre, ctx.Context.Parser.Row, ctx.Field)
            };

            var contenido = await File.ReadAllTextAsync(_settings.Csv.FilePath, cancellationToken);
            using var reader = new StringReader(contenido);
            using var csv    = new CsvReader(reader, config);

            await foreach (var r in csv.GetRecordsAsync<EncuestaRecord>().WithCancellation(cancellationToken))
            {
                if (r.Calificacion < 1 || r.Calificacion > 5)
                {
                    _logger.LogWarning("[{Extractor}] Calificación {Cal} fuera de rango. Se omite.", Nombre, r.Calificacion);
                    continue;
                }
                registros.Add(r);
            }

            sw.Stop();
            _logger.LogInformation("[{Extractor}] ✅ {Total} registros en {Ms}ms", Nombre, registros.Count, sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogError(ex, "[{Extractor}] ❌ Error después de {Ms}ms", Nombre, sw.ElapsedMilliseconds);
            throw;
        }

        return registros;
    }

    /// <summary>Genera un CSV de muestra con datos realistas de restaurante.</summary>
    private static async Task GenerarCsvEjemploAsync(string ruta, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ruta) ?? "data");
        var lineas = new[]
        {
            "PlatoNombre,Calificacion,Comentario,NombreCliente,FechaEncuesta",
            "Pasta Carbonara,5,Excelente sabor y presentación,Ana García,2024-01-15",
            "Pizza Margherita,4,Muy buena pero un poco fría,Carlos López,2024-01-16",
            "Ensalada César,3,Regular esperaba más,María Rodríguez,2024-01-17",
            "Pollo a la Brasa,5,Increíble el punto de cocción,José Martínez,2024-01-18",
            "Sopa de Mariscos,4,Buen sabor y abundante,Laura Sánchez,2024-01-19",
            "Lomo Saltado,5,El mejor lomo que he probado,Pedro Díaz,2024-01-20",
            "Tiramisu,5,Postre perfecto,Sofía Herrera,2024-01-21",
            "Ceviche Mixto,4,Fresco y bien condimentado,Andrés Torres,2024-01-22",
            "Arroz con Leche,3,Demasiado dulce para mi gusto,Valentina Mora,2024-01-23",
            "Filete de Res,5,Jugoso y perfectamente cocido,Roberto Jiménez,2024-01-24"
        };
        await File.WriteAllLinesAsync(ruta, lineas, ct);
    }
}
