namespace IntelliRestaurant.ETL.Models;

/// <summary>Modelo que representa una encuesta de satisfacción leída del CSV.</summary>
public class EncuestaRecord
{
    public string PlatoNombre   { get; set; } = string.Empty;
    public int    Calificacion  { get; set; }   // 1–5
    public string Comentario    { get; set; } = string.Empty;
    public string NombreCliente { get; set; } = string.Empty;
    public DateTime FechaEncuesta { get; set; }
}
