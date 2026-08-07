namespace IntelliRestaurant.ETL.Configuration;

/// <summary>
/// POCO de configuración centralizada mapeado desde appsettings.json.
/// Principio: centralizar credenciales y rutas en un solo lugar (mantenibilidad).
/// </summary>
public class ExtractorSettings
{
    public CsvSettings      Csv      { get; set; } = new();
    public DatabaseSettings Database { get; set; } = new();
    public ApiSettings      Api      { get; set; } = new();
    public StagingSettings  Staging  { get; set; } = new();
}

public class CsvSettings
{
    /// <summary>Ruta relativa al archivo CSV de encuestas.</summary>
    public string FilePath { get; set; } = "data/encuestas.csv";
}

public class DatabaseSettings
{
    /// <summary>Cadena de conexión a IntelliRestaurantDb (SQL Server LocalDB).</summary>
    public string ConnectionString { get; set; } = string.Empty;
}

public class ApiSettings
{
    /// <summary>URL base de TheMealDB API (pública, sin API key).</summary>
    public string BaseUrl { get; set; } = "https://www.themealdb.com/api/json/v1/1/";

    /// <summary>Categorías de comidas a consultar en la API.</summary>
    public List<string> Categorias { get; set; } = new() { "Seafood", "Chicken", "Beef", "Pasta", "Dessert" };

    /// <summary>Timeout en segundos para llamadas HTTP.</summary>
    public int TimeoutSegundos { get; set; } = 30;
}

public class StagingSettings
{
    /// <summary>Directorio donde se guardan archivos JSON de staging.</summary>
    public string Directorio { get; set; } = "staging";
}
