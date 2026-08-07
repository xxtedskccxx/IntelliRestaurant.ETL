using IntelliRestaurant.ETL.Abstractions;
using IntelliRestaurant.ETL.Configuration;
using IntelliRestaurant.ETL.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace IntelliRestaurant.ETL.Extractors;

/// <summary>
/// Extrae Platos con su Categoría desde la BD relacional (IntelliRestaurantDb).
/// Usa ADO.NET directamente para máximo control sobre la query SQL.
/// </summary>
public class DatabaseExtractor : IExtractor<PlatoRecord>
{
    private readonly ExtractorSettings       _settings;
    private readonly ILogger<DatabaseExtractor> _logger;

    public string Nombre => "DatabaseExtractor (Platos + Categorías)";

    private const string Query = """
        SELECT 
            p.Id,
            p.Nombre,
            p.Descripcion,
            p.Precio,
            p.Disponible,
            p.FechaCreacion,
            c.Nombre AS CategoriaNombre
        FROM Platos p
        INNER JOIN Categorias c ON p.CategoriaId = c.Id
        WHERE c.Activo = 1
        ORDER BY c.Nombre, p.Nombre
        """;

    public DatabaseExtractor(ExtractorSettings settings, ILogger<DatabaseExtractor> logger)
    {
        _settings = settings;
        _logger   = logger;
    }

    public async Task<IEnumerable<PlatoRecord>> ExtraerAsync(CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        _logger.LogInformation("[{Extractor}] Conectando a SQL Server...", Nombre);

        var registros = new List<PlatoRecord>();

        try
        {
            await using var conn = new SqlConnection(_settings.Database.ConnectionString);
            await conn.OpenAsync(cancellationToken);

            _logger.LogInformation("[{Extractor}] Conexión establecida. Ejecutando query...", Nombre);

            await using var cmd    = new SqlCommand(Query, conn);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                registros.Add(new PlatoRecord
                {
                    Id              = reader.GetInt32(reader.GetOrdinal("Id")),
                    Nombre          = reader.GetString(reader.GetOrdinal("Nombre")),
                    Descripcion     = reader.GetString(reader.GetOrdinal("Descripcion")),
                    Precio          = reader.GetDecimal(reader.GetOrdinal("Precio")),
                    Disponible      = reader.GetBoolean(reader.GetOrdinal("Disponible")),
                    FechaCreacion   = reader.GetDateTime(reader.GetOrdinal("FechaCreacion")),
                    CategoriaNombre = reader.GetString(reader.GetOrdinal("CategoriaNombre"))
                });
            }

            sw.Stop();
            _logger.LogInformation("[{Extractor}] ✅ {Total} platos en {Ms}ms", Nombre, registros.Count, sw.ElapsedMilliseconds);
        }
        catch (SqlException ex)
        {
            sw.Stop();
            _logger.LogError(ex, "[{Extractor}] ❌ Error SQL #{Num} después de {Ms}ms", Nombre, ex.Number, sw.ElapsedMilliseconds);
            throw;
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogError(ex, "[{Extractor}] ❌ Error inesperado después de {Ms}ms", Nombre, sw.ElapsedMilliseconds);
            throw;
        }

        return registros;
    }
}
