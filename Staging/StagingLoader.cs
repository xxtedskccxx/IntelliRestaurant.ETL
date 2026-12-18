using IntelliRestaurant.ETL.Configuration;
using IntelliRestaurant.ETL.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using System.Data;
using System.Diagnostics;
using System.Text.Json;

namespace IntelliRestaurant.ETL.Staging;

/// <summary>
/// Responsable de persistir los datos extraídos en archivos JSON,
/// tablas de staging SQL Server (con transacción ACID y SqlBulkCopy)
/// y un reporte HTML visual de cada ejecución.
/// </summary>
public class StagingLoader
{
    private readonly ExtractorSettings      _settings;
    private readonly ILogger<StagingLoader> _logger;

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public StagingLoader(ExtractorSettings settings, ILogger<StagingLoader> logger)
    {
        _settings = settings;
        _logger   = logger;
    }

    // ── Persistencia en archivos JSON ─────────────────────────────────────────

    public async Task<string> GuardarEnArchivoAsync<T>(IEnumerable<T> registros, string nombreArchivo,
        CancellationToken ct = default)
    {
        var sw    = Stopwatch.StartNew();
        var lista = registros.ToList();
        Directory.CreateDirectory(_settings.Staging.Directorio);
        var ruta = Path.Combine(_settings.Staging.Directorio,
                                $"{nombreArchivo}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.json");

        _logger.LogInformation("[StagingLoader] Guardando {N} registros → {Ruta}", lista.Count, ruta);

        await File.WriteAllTextAsync(ruta, JsonSerializer.Serialize(lista, JsonOpts), ct);
        sw.Stop();
        _logger.LogInformation("[StagingLoader] ✅ JSON guardado en {Ms}ms", sw.ElapsedMilliseconds);
        return ruta;
    }

    // ── Reporte visual HTML de la corrida ETL ────────────────────────────────

    public async Task<string> GenerarReporteHtmlAsync(
        int totalEncuestas,
        int totalPlatos,
        int totalRecetas,
        long duracionMs,
        DateTime ejecutadoUtc,
        CancellationToken ct = default)
    {
        Directory.CreateDirectory(_settings.Staging.Directorio);
        var ruta  = Path.Combine(_settings.Staging.Directorio, "etl_report_latest.html");
        var total = totalEncuestas + totalPlatos + totalRecetas;
        var max   = Math.Max(1, new[] { totalEncuestas, totalPlatos, totalRecetas }.Max());

        int Pct(int value) => (int)Math.Round(value * 100.0 / max);

        var html = $$"""
            <!DOCTYPE html>
            <html lang="es">
            <head>
              <meta charset="UTF-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1.0" />
              <title>IntelliRestaurant ETL — Reporte de Ejecución</title>
              <style>
                :root { color-scheme: dark; }
                body { font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif; background: #0f172a; color: #e2e8f0; margin: 0; padding: 32px; }
                .container { max-width: 860px; margin: 0 auto; }
                .header { display: flex; justify-content: space-between; align-items: center; border-bottom: 1px solid #1e293b; padding-bottom: 16px; margin-bottom: 24px; }
                .badge { background: #064e3b; color: #34d399; padding: 6px 12px; border-radius: 999px; font-weight: 600; font-size: 0.85rem; }
                .grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(180px, 1fr)); gap: 16px; margin-bottom: 28px; }
                .card { background: #1e293b; border: 1px solid #334155; border-radius: 12px; padding: 18px; }
                .label { color: #94a3b8; font-size: 0.82rem; text-transform: uppercase; letter-spacing: 0.05em; }
                .value { font-size: 1.9rem; font-weight: 700; margin-top: 6px; color: #f8fafc; }
                .chart { background: #1e293b; border: 1px solid #334155; border-radius: 12px; padding: 20px; }
                .bar-row { margin-bottom: 14px; }
                .bar-meta { display: flex; justify-content: space-between; font-size: 0.9rem; margin-bottom: 6px; }
                .bar-track { background: #0f172a; border-radius: 6px; height: 12px; overflow: hidden; }
                .bar-fill { height: 100%; border-radius: 6px; }
                .footer { color: #64748b; font-size: 0.82rem; margin-top: 20px; text-align: right; }
              </style>
            </head>
            <body>
              <div class="container">
                <div class="header">
                  <div>
                    <h1 style="margin:0;font-size:1.45rem;">IntelliRestaurant ETL</h1>
                    <p style="margin:4px 0 0;color:#94a3b8;font-size:0.9rem;">Resumen de extracción paralela y carga en Staging (.NET 9 Worker Service)</p>
                  </div>
                  <span class="badge">COMPLETADO</span>
                </div>
                <div class="grid">
                  <div class="card"><div class="label">Total Registros</div><div class="value">{{total}}</div></div>
                  <div class="card"><div class="label">Duración Total</div><div class="value">{{duracionMs}} ms</div></div>
                  <div class="card"><div class="label">Fuentes Activas</div><div class="value">3</div></div>
                  <div class="card"><div class="label">Carga SQL</div><div class="value">ACID Bulk</div></div>
                </div>
                <div class="chart">
                  <h2 style="margin:0 0 16px;font-size:1rem;">Registros por fuente</h2>
                  <div class="bar-row">
                    <div class="bar-meta"><span>CSV — Encuestas de satisfacción</span><strong>{{totalEncuestas}}</strong></div>
                    <div class="bar-track"><div class="bar-fill" style="width:{{Pct(totalEncuestas)}}%;background:#38bdf8;"></div></div>
                  </div>
                  <div class="bar-row">
                    <div class="bar-meta"><span>SQL Server — Platos y categorías</span><strong>{{totalPlatos}}</strong></div>
                    <div class="bar-track"><div class="bar-fill" style="width:{{Pct(totalPlatos)}}%;background:#a78bfa;"></div></div>
                  </div>
                  <div class="bar-row" style="margin-bottom:0;">
                    <div class="bar-meta"><span>REST API — Recetas TheMealDB</span><strong>{{totalRecetas}}</strong></div>
                    <div class="bar-track"><div class="bar-fill" style="width:{{Pct(totalRecetas)}}%;background:#34d399;"></div></div>
                  </div>
                </div>
                <div class="footer">Generado automáticamente el {{ejecutadoUtc:yyyy-MM-dd HH:mm:ss}} UTC</div>
              </div>
            </body>
            </html>
            """;

        await File.WriteAllTextAsync(ruta, html, ct);
        _logger.LogInformation("[StagingLoader] 📊 Reporte visual HTML generado → {Ruta}", ruta);
        return ruta;
    }

    // ── Persistencia atómica en tablas staging SQL Server (Transaction + BulkCopy) ─

    public async Task CargarEnBdAsync(
        IEnumerable<EncuestaRecord> encuestas,
        IEnumerable<PlatoRecord>    platos,
        IEnumerable<MealApiRecord>  recetas,
        CancellationToken           ct = default)
    {
        var sw = Stopwatch.StartNew();
        _logger.LogInformation("[StagingLoader] Iniciando carga transaccional (SqlBulkCopy) en SQL Server...");

        await using var conn = new SqlConnection(_settings.Database.ConnectionString);
        await conn.OpenAsync(ct);

        await CrearTablasStaging(conn, ct);

        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);

        try
        {
            await BulkRefreshEncuestasAsync(conn, tx, encuestas, ct);
            await BulkRefreshPlatosAsync(conn, tx, platos, ct);
            await BulkRefreshRecetasAsync(conn, tx, recetas, ct);

            await tx.CommitAsync(ct);
            sw.Stop();
            _logger.LogInformation("[StagingLoader] ✅ Carga BD atómica completada en {Ms}ms", sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(CancellationToken.None);
            sw.Stop();
            _logger.LogError(ex, "[StagingLoader] ❌ Error en carga BD después de {Ms}ms — transacción revertida", sw.ElapsedMilliseconds);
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

    // ── Full-refresh atómico con SqlBulkCopy ─────────────────────────────────

    private static async Task BulkRefreshEncuestasAsync(
        SqlConnection conn, SqlTransaction tx, IEnumerable<EncuestaRecord> items, CancellationToken ct)
    {
        await using var del = new SqlCommand("DELETE FROM staging_encuestas", conn, tx);
        await del.ExecuteNonQueryAsync(ct);

        var table = new DataTable();
        table.Columns.Add("PlatoNombre",   typeof(string));
        table.Columns.Add("Calificacion",  typeof(int));
        table.Columns.Add("Comentario",    typeof(string));
        table.Columns.Add("NombreCliente", typeof(string));
        table.Columns.Add("FechaEncuesta", typeof(DateTime));

        foreach (var e in items)
            table.Rows.Add(e.PlatoNombre, e.Calificacion, e.Comentario, e.NombreCliente, e.FechaEncuesta);

        await BulkWriteAsync(conn, tx, "staging_encuestas", table, ct);
    }

    private static async Task BulkRefreshPlatosAsync(
        SqlConnection conn, SqlTransaction tx, IEnumerable<PlatoRecord> items, CancellationToken ct)
    {
        await using var del = new SqlCommand("DELETE FROM staging_platos", conn, tx);
        await del.ExecuteNonQueryAsync(ct);

        var table = new DataTable();
        table.Columns.Add("Id",              typeof(int));
        table.Columns.Add("Nombre",          typeof(string));
        table.Columns.Add("Descripcion",     typeof(string));
        table.Columns.Add("Precio",          typeof(decimal));
        table.Columns.Add("Disponible",      typeof(bool));
        table.Columns.Add("FechaCreacion",   typeof(DateTime));
        table.Columns.Add("CategoriaNombre", typeof(string));

        foreach (var p in items)
            table.Rows.Add(p.Id, p.Nombre, p.Descripcion, p.Precio, p.Disponible, p.FechaCreacion, p.CategoriaNombre);

        await BulkWriteAsync(conn, tx, "staging_platos", table, ct);
    }

    private static async Task BulkRefreshRecetasAsync(
        SqlConnection conn, SqlTransaction tx, IEnumerable<MealApiRecord> items, CancellationToken ct)
    {
        await using var del = new SqlCommand("DELETE FROM staging_recetas_api", conn, tx);
        await del.ExecuteNonQueryAsync(ct);

        var table = new DataTable();
        table.Columns.Add("IdMeal",    typeof(string));
        table.Columns.Add("Nombre",    typeof(string));
        table.Columns.Add("Categoria", typeof(string));
        table.Columns.Add("Area",      typeof(string));
        table.Columns.Add("ImagenUrl", typeof(string));

        foreach (var r in items)
            table.Rows.Add(r.IdMeal, r.Nombre, r.Categoria, r.Area, r.ImagenUrl);

        await BulkWriteAsync(conn, tx, "staging_recetas_api", table, ct);
    }

    private static async Task BulkWriteAsync(
        SqlConnection conn, SqlTransaction tx, string destinationTable, DataTable table, CancellationToken ct)
    {
        if (table.Rows.Count == 0) return;

        using var bulk = new SqlBulkCopy(conn, SqlBulkCopyOptions.Default, tx)
        {
            DestinationTableName = destinationTable,
            BatchSize            = 1000
        };

        foreach (DataColumn col in table.Columns)
            bulk.ColumnMappings.Add(col.ColumnName, col.ColumnName);

        await bulk.WriteToServerAsync(table, ct);
    }
}
