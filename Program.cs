using IntelliRestaurant.ETL;
using IntelliRestaurant.ETL.Abstractions;
using IntelliRestaurant.ETL.Configuration;
using IntelliRestaurant.ETL.Extractors;
using IntelliRestaurant.ETL.Infrastructure;
using IntelliRestaurant.ETL.Models;
using IntelliRestaurant.ETL.Staging;
using Serilog;

// ── Serilog: consola + archivo rotativo diario ───────────────────────────────
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console(outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
    .WriteTo.File(
        path: "logs/etl-.txt",
        rollingInterval: RollingInterval.Day,
        outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
    .CreateLogger();

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSerilog();

// ── Configuración centralizada desde appsettings.json ────────────────────────
var settings = builder.Configuration
    .GetSection("ExtractorSettings")
    .Get<ExtractorSettings>() ?? new ExtractorSettings();

// La cadena de conexión se lee de ConnectionStrings (convención .NET)
var connStr = builder.Configuration.GetConnectionString("DefaultConnection");
if (!string.IsNullOrWhiteSpace(connStr))
    settings.Database.ConnectionString = connStr;

builder.Services.AddSingleton(settings);

// ── HttpClient con nombre y resiliencia (backoff exponencial en 5xx/429) ─────
builder.Services.AddTransient<RetryDelegatingHandler>();
builder.Services.AddHttpClient("TheMealDB", client =>
{
    client.BaseAddress = new Uri(settings.Api.BaseUrl);
    client.Timeout     = TimeSpan.FromSeconds(settings.Api.TimeoutSegundos);
    client.DefaultRequestHeaders.Add("User-Agent", "IntelliRestaurant-ETL/1.0");
}).AddHttpMessageHandler<RetryDelegatingHandler>();

// ── Extractores registrados por interfaz (Dependency Inversion) ──────────────
builder.Services.AddScoped<IExtractor<EncuestaRecord>, CsvExtractor>();
builder.Services.AddScoped<IExtractor<PlatoRecord>,    DatabaseExtractor>();
builder.Services.AddScoped<IExtractor<MealApiRecord>,  ApiExtractor>();
builder.Services.AddScoped<StagingLoader>();

// ── Worker Service ────────────────────────────────────────────────────────────
builder.Services.AddHostedService<Worker>();

var host = builder.Build();

try
{
    Log.Information("🚀 Iniciando IntelliRestaurant ETL Worker Service...");
    await host.RunAsync();
    return 0;
}
catch (Exception ex)
{
    Log.Fatal(ex, "❌ Error fatal al iniciar el ETL");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}
