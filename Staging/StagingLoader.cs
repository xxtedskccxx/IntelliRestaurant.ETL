using IntelliRestaurant.ETL.Configuration;
using IntelliRestaurant.ETL.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Text.Json;

namespace IntelliRestaurant.ETL.Staging;

/// <summary>
/// Responsable de persistir los datos extraídos en archivos JSON y tablas de staging SQL.
/// Principio SRP: única responsabilidad de carga en la capa de staging.
/// </summary>
public class StagingLoader
{
    private readonly ExtractorSettings    _settings;
    private readonly ILogger<StagingLoader> _logger;

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public StagingLoader(ExtractorSettings settings, ILogger<StagingLoader> logger)
    {
        _settings = settings;
        _logger   = logger;
    }

    // ── Persistencia en archivos JSON ─────────────────────────────────────────

    public async Task GuardarEnArchivoAsync<T>(IEnumerable<T> registros, string nombreArchivo,
        CancellationToken ct = default)
    {
        var sw   = Stopwatch.StartNew();
        var lista = registros.ToList();
        Directory.CreateDirectory(_settings.Staging.Directorio);
        var ruta = Path.Combine(_settings.Staging.Directorio,
                                $"{nombreArchivo}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.json");

        _logger.LogInformation("[StagingLoader] Guardando {N} registros → {Ruta}", lista.Count, ruta);

        await File.WriteAllTextAsync(ruta, JsonSerializer.Serialize(lista, JsonOpts), ct);
        sw.Stop();
        _logger.LogInformation("[StagingLoader] ✅ JSON guardado en {Ms}ms", sw.ElapsedMilliseconds);
    }

    // ── Persistencia en tablas staging SQL Server ────────────────────────────

    public async Task CargarEnBdAsync(
        IEnumerable<EncuestaRecord> encuestas,
        IEnumerable<PlatoRecord>    platos,
        IEnumerable<MealApiRecord>  recetas,
        CancellationToken           ct = default)
    {
        var sw = Stopwatch.StartNew();
        _logger.LogInformation("[StagingLoader] Iniciando carga en tablas staging SQL Server...");

        try
        {
            await using var conn = new SqlConnection(_settings.Database.ConnectionString);
            await conn.OpenAsync(ct);

            await CrearTablasStaging(conn, ct);
            await InsertarEncuestas(conn, encuestas, ct);
            await InsertarPlatos(conn, platos, ct);
            await InsertarRecetas(conn, recetas, ct);

            sw.Stop();
            _logger.LogInformation("[StagingLoader] ✅ Carga BD completada en {Ms}ms", sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogError(ex, "[StagingLoader] ❌ Error carga BD después de {Ms}ms", sw.ElapsedMilliseconds);
            throw;
        }
    }

    // ── DDL: crea tablas staging si no existen ───────────────────────────────

    private static async Task CrearTablasStaging(SqlConnection conn, CancellationToken ct)
    {
        const string ddl = """
            IF NOT EXISTS (SELECT * FROM sysobjects WHERE name='staging_encuestas' AND xtype='U')
            CREATE TABLE staging_encuestas (
                Id            INT IDENTITY(1,1) PRIMARY KEY,
                PlatoNombre   NVARCHAR(200),
                Calificacion  INT,
                Comentario    NVARCHAR(500),
                NombreCliente NVARCHAR(200),
                FechaEncuesta DATETIME,
                FechaCarga    DATETIME DEFAULT GETUTCDATE()
            );

            IF NOT EXISTS (SELECT * FROM sysobjects WHERE name='staging_platos' AND xtype='U')
            CREATE TABLE staging_platos (
                Id              INT PRIMARY KEY,
                Nombre          NVARCHAR(200),
                Descripcion     NVARCHAR(500),
                Precio          DECIMAL(10,2),
                Disponible      BIT,
                FechaCreacion   DATETIME,
                CategoriaNombre NVARCHAR(200),
                FechaCarga      DATETIME DEFAULT GETUTCDATE()
            );

            IF NOT EXISTS (SELECT * FROM sysobjects WHERE name='staging_recetas_api' AND xtype='U')
            CREATE TABLE staging_recetas_api (
                Id         INT IDENTITY(1,1) PRIMARY KEY,
                IdMeal     NVARCHAR(50),
                Nombre     NVARCHAR(200),
                Categoria  NVARCHAR(200),
                Area       NVARCHAR(200),
                ImagenUrl  NVARCHAR(500),
                FechaCarga DATETIME DEFAULT GETUTCDATE()
            );
            """;
        await using var cmd = new SqlCommand(ddl, conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    // ── Inserts con full-refresh (DELETE + INSERT) ───────────────────────────

    private static async Task InsertarEncuestas(SqlConnection conn, IEnumerable<EncuestaRecord> items, CancellationToken ct)
    {
        await using var del = new SqlCommand("DELETE FROM staging_encuestas", conn);
        await del.ExecuteNonQueryAsync(ct);

        const string sql = """
            INSERT INTO staging_encuestas (PlatoNombre, Calificacion, Comentario, NombreCliente, FechaEncuesta)
            VALUES (@PlatoNombre, @Calificacion, @Comentario, @NombreCliente, @FechaEncuesta)
            """;
        foreach (var e in items)
        {
            await using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@PlatoNombre",   e.PlatoNombre);
            cmd.Parameters.AddWithValue("@Calificacion",  e.Calificacion);
            cmd.Parameters.AddWithValue("@Comentario",    e.Comentario);
            cmd.Parameters.AddWithValue("@NombreCliente", e.NombreCliente);
            cmd.Parameters.AddWithValue("@FechaEncuesta", e.FechaEncuesta);
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    private static async Task InsertarPlatos(SqlConnection conn, IEnumerable<PlatoRecord> items, CancellationToken ct)
    {
        await using var del = new SqlCommand("DELETE FROM staging_platos", conn);
        await del.ExecuteNonQueryAsync(ct);

        const string sql = """
            INSERT INTO staging_platos (Id, Nombre, Descripcion, Precio, Disponible, FechaCreacion, CategoriaNombre)
            VALUES (@Id, @Nombre, @Descripcion, @Precio, @Disponible, @FechaCreacion, @CategoriaNombre)
            """;
        foreach (var p in items)
        {
            await using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@Id",              p.Id);
            cmd.Parameters.AddWithValue("@Nombre",          p.Nombre);
            cmd.Parameters.AddWithValue("@Descripcion",     p.Descripcion);
            cmd.Parameters.AddWithValue("@Precio",          p.Precio);
            cmd.Parameters.AddWithValue("@Disponible",      p.Disponible);
            cmd.Parameters.AddWithValue("@FechaCreacion",   p.FechaCreacion);
            cmd.Parameters.AddWithValue("@CategoriaNombre", p.CategoriaNombre);
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    private static async Task InsertarRecetas(SqlConnection conn, IEnumerable<MealApiRecord> items, CancellationToken ct)
    {
        await using var del = new SqlCommand("DELETE FROM staging_recetas_api", conn);
        await del.ExecuteNonQueryAsync(ct);

        const string sql = """
            INSERT INTO staging_recetas_api (IdMeal, Nombre, Categoria, Area, ImagenUrl)
            VALUES (@IdMeal, @Nombre, @Categoria, @Area, @ImagenUrl)
            """;
        foreach (var r in items)
        {
            await using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@IdMeal",    r.IdMeal);
            cmd.Parameters.AddWithValue("@Nombre",    r.Nombre);
            cmd.Parameters.AddWithValue("@Categoria", r.Categoria);
            cmd.Parameters.AddWithValue("@Area",      r.Area);
            cmd.Parameters.AddWithValue("@ImagenUrl", r.ImagenUrl);
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }
}
