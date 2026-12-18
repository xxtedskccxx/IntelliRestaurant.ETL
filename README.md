# IntelliRestaurant ETL — Worker Service (.NET 9)

[![CI](https://github.com/xxtedskccxx/IntelliRestaurant.ETL/actions/workflows/ci.yml/badge.svg)](https://github.com/xxtedskccxx/IntelliRestaurant.ETL/actions/workflows/ci.yml)
![.NET 9](https://img.shields.io/badge/.NET-9.0-512BD4?logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-13-239120?logo=csharp&logoColor=white)
![SQL Server](https://img.shields.io/badge/SQL_Server-SqlBulkCopy-CC2927?logo=microsoftsqlserver&logoColor=white)
![Serilog](https://img.shields.io/badge/Serilog-Structured_Logs-0066CC)
![xUnit](https://img.shields.io/badge/xUnit-Unit_Tests-512BD4)
![Docker](https://img.shields.io/badge/Docker-Multi--Stage-2496ED?logo=docker&logoColor=white)

Servicio en segundo plano (**Worker Service en C# / .NET 9**) que orquesta la
**extracción paralela** de datos desde múltiples fuentes heterogéneas (archivos
CSV, base de datos relacional SQL Server y API REST externa) y su **carga
atómica en staging** mediante transacciones SQL (`SqlTransaction`) y
`SqlBulkCopy`, generando además un **reporte visual HTML** de cada ejecución.

## Aspectos técnicos destacados

- **Extracción concurrente (`Task.WhenAll`):** Ejecuta en paralelo
  `CsvExtractor`, `DatabaseExtractor` y `ApiExtractor` desacoplados mediante la
  interfaz genérica `IExtractor<T>` e inyección de dependencias.
- **Carga atómica y alto rendimiento:** `StagingLoader` ejecuta el full-refresh
  dentro de una transacción ACID (`SqlTransaction`) usando `SqlBulkCopy` con
  rollback automático ante fallos, junto con snapshots en JSON.
- **Resiliencia HTTP:** `IHttpClientFactory` con `RetryDelegatingHandler`
  (reintentos con backoff exponencial ante HTTP 5xx/429 y fallos de red) más
  degradación elegante por categoría.
- **Observabilidad y reporte visual:** Logging estructurado en consola y
  archivos diarios rotativos con **Serilog**, más reporte ejecutivo
  `staging/etl_report_latest.html` generado automáticamente al finalizar.
- **Calidad y contenedores:** Suite de pruebas unitarias con **xUnit**,
  pipeline CI en GitHub Actions y `Dockerfile` multi-stage con usuario no-root.

## Arquitectura y flujo ETL

```mermaid
flowchart LR
  subgraph Sources["Fuentes Heterogéneas (Extracción Paralela)"]
    CSV["CSV Encuestas\n(CsvHelper)"]
    DB[("SQL Server\n(Platos + Categorías)")]
    API["TheMealDB REST API\n(HttpClient + Resilience)"]
  end

  subgraph Worker["Worker Service (.NET 9)"]
    ORCH["Worker\n(Task.WhenAll + DI)"]
    LOADER["StagingLoader\n(SRP)"]
  end

  subgraph Outputs["Salidas de Staging"]
    JSON["Snapshots JSON\n(staging/*.json)"]
    SQL[("Tablas Staging SQL\n(SqlTransaction + SqlBulkCopy)")]
    HTML["Reporte Visual HTML\n(etl_report_latest.html)"]
  end

  CSV & DB & API --> ORCH
  ORCH --> LOADER
  LOADER --> JSON & SQL & HTML
```

### Diagramas de diseño

| Arquitectura | Flujo ETL |
| --- | --- |
| ![Diagrama de Arquitectura](docs/diagrama_arquitectura.jpg) | ![Diagrama de Flujo ETL](docs/diagrama_flujo_etl.jpg) |

## Estructura del proyecto

```text
IntelliRestaurant.ETL/
├── Abstractions/         # Contrato genérico IExtractor<T>
├── Configuration/        # Settings tipados desde appsettings.json
├── Extractors/           # CsvExtractor, DatabaseExtractor, ApiExtractor
├── Models/               # EncuestaRecord, PlatoRecord, MealApiRecord
├── Staging/              # StagingLoader (JSON + SqlTransaction/SqlBulkCopy + Reporte HTML)
├── docs/                 # Diagramas de arquitectura y flujo ETL
├── tests/                # Pruebas unitarias xUnit (IntelliRestaurant.ETL.Tests)
├── Dockerfile            # Contenedor multi-stage .NET 9 no-root
└── .github/workflows/    # Pipeline CI (build + test)
```

## Ejecución y pruebas

### Requisitos
- [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)
- SQL Server / LocalDB (para la fase de base de datos)

### Compilar y ejecutar pruebas unitarias

```powershell
dotnet build IntelliRestaurant.ETL.sln
dotnet test IntelliRestaurant.ETL.sln
```

### Ejecutar el Worker Service

```powershell
dotnet run
```

Al finalizar, revisa:
- Logs rotativos en `logs/etl-YYYYMMDD.txt`
- Snapshots JSON en `staging/`
- Reporte visual en `staging/etl_report_latest.html`

### Docker

```powershell
docker build -t intellirestaurant-etl .
docker run --rm -e ConnectionStrings__DefaultConnection="<tu-connection-string>" intellirestaurant-etl
```
