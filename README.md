# Sistema de análisis de opiniones de clientes — ETL y Data Warehouse

Proyecto académico de Big Data para integrar opiniones de encuestas, reseñas web y redes sociales en un Data Warehouse dimensional de SQL Server. La aplicación ETL está desarrollada en .NET 8 y consume archivos CSV con un esquema común.

> Los tres CSV de `data/` contienen **datos sintéticos de demostración**, porque los documentos entregados no incluían archivos de opiniones. No representan clientes ni transacciones reales.

## Arquitectura

```mermaid
flowchart LR
    A[Encuestas CSV] --> E[ETL .NET 8]
    B[Reseñas web CSV] --> E
    C[Comentarios sociales CSV] --> E
    E --> V[Validar estructura y filas]
    V --> T[Normalizar, deduplicar y clasificar]
    T --> S[Staging SQL Server por lotes]
    S --> D[Dimensiones: fecha, producto, cliente, fuente, sentimiento y evento]
    D --> F[Fact: fact_opinion]
    E --> R[Auditoría y filas rechazadas]
    F --> Q[Vistas y consultas analíticas]
```

Se carga primero la dimensión y luego la tabla de hechos. Las claves de negocio se resuelven a claves subrogadas; la tabla de hechos tiene claves foráneas a todas las dimensiones y una restricción única por fuente e identificador original. La carga es incremental e idempotente: volver a procesar un archivo no vuelve a insertar sus opiniones.

### Atributos de calidad

| Atributo | Decisión aplicada |
|---|---|
| Rendimiento | Lectura secuencial, escritura con `SqlBulkCopy` en bloques de 2,000 filas, carga set-based en un procedimiento y un índice analítico por fecha/producto. |
| Escalabilidad | Memoria acotada al bloque actual; el staging desacopla extracción y carga, y permite migrar la orquestación a ADF/SSIS. |
| Seguridad | Autenticación integrada local o cadena externa por variable de entorno; no se guardan secretos ni comentarios rechazados en los logs. En producción, validar el certificado del servidor. |
| Mantenibilidad | Lector CSV, transformaciones y acceso SQL separados; esquema idempotente, lotes auditables y pruebas unitarias sin dependencia de la base. |

## Requisitos

- Windows y .NET SDK 8.
- SQL Server (Express, Developer o Azure SQL) con permisos para crear objetos en `analisis_opiniones_dw`.
- `sqlcmd` para ejecutar los scripts SQL. En la carpeta de trabajo hay una instalación local SQL Server usada durante la validación.

## Preparar el Data Warehouse

Desde PowerShell, en la raíz del proyecto:

```powershell
sqlcmd -S localhost -E -C -i sql\01_create_dw.sql
```

El script crea `analisis_opiniones_dw` cuando no existe, crea el modelo estrella y los objetos de ETL, y agrega procedimientos y vistas sin borrar los datos existentes. `-C` confía en el certificado local para desarrollo; no se recomienda en producción.

El modelo incorpora:

- Dimensiones `dim_fecha`, `dim_producto`, `dim_cliente`, `dim_fuente`, `dim_sentimiento` y `dim_evento`.
- Hecho `fact_opinion`, PK/FK, controles de calidad e índice único para la clave natural de opinión.
- Área `etl` para staging, historial de lotes y rechazos sin almacenar el texto completo de filas inválidas.
- Procedimientos `etl.usp_LoadOpinionsBatch` y `etl.usp_MarkBatchFailed`.
- Vistas `dbo.vw_OpinionSummary`, `dbo.vw_ProductSatisfactionMonthly` y `dbo.vw_EtlLoadHistory`.

El SQL está escrito para el esquema `analisis_opiniones_dw` usado en los documentos y en la base de datos de modelado disponible. Los scripts son idempotentes para ese esquema; no eliminan ni recrean tablas con datos.

## Ejecutar el proceso ETL

La conexión local predeterminada usa autenticación integrada de Windows y apunta a `localhost`. Para otra instancia o credenciales, configura una cadena de conexión fuera del código:

```powershell
$env:BDFP_SQLSERVER_CONNECTION = "Server=MI_SERVIDOR;Database=analisis_opiniones_dw;Integrated Security=True;Encrypt=True;TrustServerCertificate=False"
```

Restaurar dependencias y ejecutar:

```powershell
dotnet restore Bdfp.sln
dotnet test Bdfp.sln
dotnet run --project src\OpinionEtl -- --input data --rejected evidence
```

El proceso lee los CSV secuencialmente y envía filas válidas a SQL Server en bloques. Al finalizar muestra archivos, procesados, insertados, duplicados y rechazados. El historial queda en `etl.LoadBatch`; el detalle de rechazos se guarda en `etl.RejectedRecord` y en un CSV con identificador de lote dentro de `evidence/`. Las excepciones de conexión, estructura o carga se muestran en stderr y marcan el lote como fallido.

Para automatizar ejecuciones, programa ese mismo comando con el Programador de tareas de Windows o ejecútalo desde un pipeline de Azure Data Factory/SSIS. Las credenciales deben guardarse en el almacén de secretos de la plataforma, nunca en el repositorio.

## Interfaz de escritorio

En Windows también puedes ejecutar la aplicación con ventanas, selector de carpetas, prueba de conexión y resumen de resultados:

```powershell
dotnet run --project .\src\OpinionEtl.Desktop\OpinionEtl.Desktop.csproj
```

O haz doble clic en `Iniciar ETL.bat` desde el Explorador de archivos. Este compila la interfaz y abre el programa de escritorio.

También puedes abrir el proyecto en VS Code, seleccionar **Ejecutar ETL de escritorio (WPF)** en el panel **Ejecutar y depurar** y pulsar **F5**. La ventana permite elegir las carpetas de entrada y salida, editar la cadena de conexión solo para esa sesión, probar la conexión y ejecutar el mismo proceso ETL. Prepara la base de datos una vez con el script anterior antes de ejecutar la carga.

Si Windows muestra un bloqueo de Smart App Control al iniciar el ejecutable generado, F5 no puede saltarse esa política; pide al administrador del equipo el procedimiento aprobado para permitir o firmar aplicaciones de desarrollo.

## Contrato de los archivos CSV

Los encabezados requeridos son `record_id`, `source_code`, `source_name`, `channel`, `source_type`, `opinion_date`, `product_id`, `product_name`, `category` y `comment`. Las demás columnas de los archivos de ejemplo son opcionales:

| Grupo | Columnas |
|---|---|
| Fuente | `source_code`, `source_name`, `channel`, `source_type` |
| Opinión | `record_id`, `opinion_date`, `comment`, `rating`, `rating_min`, `rating_max` |
| Producto | `product_system`, `product_id`, `product_name`, `category`, `brand` |
| Cliente | `customer_system`, `customer_id`, `customer_name`, `country`, `region`, `city`, `customer_type`, `age` |
| Evento | `event_code`, `event_name`, `event_type`, `event_start`, `event_end` |

`channel` acepta `ENCUESTA`, `WEB` o `RED_SOCIAL`; el tipo de fuente correspondiente es `CSV`, `BASE_DATOS` o `API_REST`. Las fechas se interpretan con cultura invariante. Si se informa una calificación, sus límites deben ser válidos y la calificación debe estar dentro de ellos; el valor se normaliza a escala 1–5. Si no hay calificación, se intenta clasificar el comentario con un vocabulario básico. Sin coincidencias se marca `SIN_CLASIFICAR`. Si no se conoce el cliente, se usa la fila técnica `ANONIMO`.

Se rechazan filas con campos obligatorios vacíos, tipos/formatos inválidos, puntuaciones fuera de rango o estructura de columnas incorrecta. Identificadores repetidos en el lote o ya cargados se contabilizan como duplicados y no generan otra fila de hecho. Las filas rechazadas se reportan por archivo, número de fila e identificador, sin copiar su comentario al reporte.

## Consultas de validación y evidencias

Ejecuta las ocho consultas incluidas:

```powershell
sqlcmd -S localhost -E -C -i sql\02_consultas_validacion.sql
```

Verifican la auditoría del ETL, agregados por producto/canal, tendencias de satisfacción, integridad referencial, claves naturales duplicadas, rechazos y consistencia de las claves de fecha. Para las validaciones de huérfanos y duplicados se espera cero filas.

La primera ejecución de los datos de demostración procesa 14 filas: 12 se insertan, 1 se rechaza por calificación fuera de rango y 1 por duplicidad. Una segunda ejecución no vuelve a insertar las 12 opiniones válidas y las registra como duplicados. Para la entrega, conserva la salida de consola y toma capturas desde SQL Server Management Studio/Azure Data Studio de `dbo.fact_opinion`, las dimensiones y las consultas de validación.

## Dashboard de opiniones

La aplicación de escritorio incluye **Ver dashboard**, que abre una vista de indicadores consultados en vivo desde el Data Warehouse usando la misma cadena de conexión configurada para el ETL. Al abrirlo, la ventana ETL se cierra; **Volver al sistema** o cerrar el dashboard reabre la ventana ETL con la misma cadena de conexión. El tablero conserva el proceso de carga y muestra:

- Total y cantidad de opiniones positivas, negativas y neutrales.
- Porcentaje de satisfacción, calculado como opiniones positivas divididas entre el total de opiniones (incluidas las no clasificadas).
- Opiniones por fuente y canal, distribución de sentimientos y evolución mensual por fecha de opinión.
- Calificación promedio en escala de 1 a 5; las opiniones sin calificación no participan en el promedio.

Los valores se leen de `dbo.fact_opinion` y sus dimensiones a través de vistas del Data Warehouse; no se usan cifras de ejemplo ni datos locales alternativos. Si el almacén no está disponible, el tablero muestra el error de conexión en vez de presentar valores simulados. Al crear o actualizar el esquema, ejecuta `sql\01_create_dw.sql` para instalar las vistas del dashboard. Las cuatro consultas para revisión directa están en:

```powershell
sqlcmd -S localhost -E -C -i sql\03_consultas_dashboard.sql
```

## Alcance y evolución

Los documentos describen también una base relacional transaccional y API REST. No se proporcionaron credenciales, contratos de API ni datos completos de esas fuentes; por eso esta versión implementa la extracción de CSV solicitada y deja sus códigos de fuente modelados para esos canales. La base transaccional local disponible contiene opiniones con fecha e identificador, pero no comentario, producto, cliente ni calificación, por lo que no se usa como sustituto de los CSV ni se completan esos campos inventando datos.

Para incorporar fuentes en vivo, se puede añadir un extractor por fuente que normalice su salida al mismo contrato CSV/staging, manteniendo intacta la etapa de carga del Data Warehouse.
