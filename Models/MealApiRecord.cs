using System.Text.Json.Serialization;

namespace IntelliRestaurant.ETL.Models;

/// <summary>Modelo que representa una receta obtenida de TheMealDB API.</summary>
public class MealApiRecord
{
    [JsonPropertyName("idMeal")]
    public string IdMeal { get; set; } = string.Empty;

    [JsonPropertyName("strMeal")]
    public string Nombre { get; set; } = string.Empty;

    [JsonPropertyName("strCategory")]
    public string Categoria { get; set; } = string.Empty;

    [JsonPropertyName("strArea")]
    public string Area { get; set; } = string.Empty;

    [JsonPropertyName("strMealThumb")]
    public string ImagenUrl { get; set; } = string.Empty;
}

/// <summary>Wrapper del response JSON de TheMealDB: { "meals": [...] }</summary>
public class MealApiResponse
{
    [JsonPropertyName("meals")]
    public List<MealApiRecord>? Meals { get; set; }
}
