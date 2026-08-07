namespace IntelliRestaurant.ETL.Models;

/// <summary>Modelo que representa un Plato con su Categoría extraído de la BD relacional.</summary>
public class PlatoRecord
{
    public int      Id              { get; set; }
    public string   Nombre          { get; set; } = string.Empty;
    public string   Descripcion     { get; set; } = string.Empty;
    public decimal  Precio          { get; set; }
    public bool     Disponible      { get; set; }
    public DateTime FechaCreacion   { get; set; }
    public string   CategoriaNombre { get; set; } = string.Empty;
}
