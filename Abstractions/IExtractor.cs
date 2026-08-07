namespace IntelliRestaurant.ETL.Abstractions;

/// <summary>
/// Contrato genérico para todos los extractores del proceso ETL.
/// Principio SOLID: Interface Segregation + Dependency Inversion.
/// </summary>
/// <typeparam name="T">Tipo de registro que extrae esta fuente.</typeparam>
public interface IExtractor<T>
{
    /// <summary>Nombre descriptivo del extractor para logging.</summary>
    string Nombre { get; }

    /// <summary>
    /// Extrae datos de la fuente correspondiente de forma asíncrona.
    /// </summary>
    Task<IEnumerable<T>> ExtraerAsync(CancellationToken cancellationToken = default);
}
