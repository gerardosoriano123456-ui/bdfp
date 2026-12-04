USE [analisis_opiniones_dw];
GO

-- 1. Resumen de ejecución del ETL y conciliación de filas.
SELECT TOP (20)
       BatchId, SourceFiles, StartedAtUtc, CompletedAtUtc,
       RecordsProcessed, RecordsInserted, RecordsRejected, Duplicates, Status
FROM dbo.vw_EtlLoadHistory
ORDER BY StartedAtUtc DESC;
GO

-- 2. Volumen y promedio de calificación por producto.
SELECT p.codigo_origen AS producto_codigo, p.nombre AS producto,
       COUNT_BIG(*) AS total_opiniones,
       AVG(CONVERT(decimal(6,2), calificacion_5)) AS calificacion_promedio
FROM dbo.fact_opinion AS f
INNER JOIN dbo.dim_producto AS p ON p.producto_id = f.producto_id
GROUP BY p.codigo_origen, p.nombre
ORDER BY total_opiniones DESC, producto;
GO

-- 3. Distribución de sentimiento por canal.
SELECT s.canal, se.nombre AS sentimiento, COUNT_BIG(*) AS total_opiniones,
       CONVERT(decimal(6,2),
           100.0 * COUNT_BIG(*) /
           NULLIF(SUM(COUNT_BIG(*)) OVER (PARTITION BY s.canal), 0)) AS porcentaje_canal
FROM dbo.fact_opinion AS f
INNER JOIN dbo.dim_fuente AS s ON s.fuente_id = f.fuente_id
INNER JOIN dbo.dim_sentimiento AS se ON se.sentimiento_id = f.sentimiento_id
GROUP BY s.canal, se.nombre
ORDER BY s.canal, se.nombre;
GO

-- 4. Tendencia mensual de satisfacción por producto.
SELECT anio, mes, producto_codigo, producto, total_opiniones,
       calificacion_promedio, porcentaje_positivo
FROM dbo.vw_ProductSatisfactionMonthly
ORDER BY anio, mes, producto;
GO

-- 5. Integridad referencial: cada consulta debe devolver cero filas.
SELECT f.opinion_id, f.id_opinion_origen
FROM dbo.fact_opinion AS f
LEFT JOIN dbo.dim_fecha AS d ON d.fecha_id = f.fecha_id
LEFT JOIN dbo.dim_producto AS p ON p.producto_id = f.producto_id
LEFT JOIN dbo.dim_cliente AS c ON c.cliente_id = f.cliente_id
LEFT JOIN dbo.dim_fuente AS s ON s.fuente_id = f.fuente_id
LEFT JOIN dbo.dim_sentimiento AS se ON se.sentimiento_id = f.sentimiento_id
LEFT JOIN dbo.dim_evento AS e ON e.evento_id = f.evento_id
WHERE d.fecha_id IS NULL OR p.producto_id IS NULL OR c.cliente_id IS NULL
   OR s.fuente_id IS NULL OR se.sentimiento_id IS NULL OR e.evento_id IS NULL;
GO

-- 6. Duplicados por clave natural de origen: el resultado debe estar vacío.
SELECT fuente_id, id_opinion_origen, COUNT_BIG(*) AS repeticiones
FROM dbo.fact_opinion
GROUP BY fuente_id, id_opinion_origen
HAVING COUNT_BIG(*) > 1;
GO

-- 7. Filas rechazadas o duplicadas de cada lote.
SELECT b.BatchId, r.SourceFile, r.RowNumber, r.RecordId, r.Reason
FROM etl.RejectedRecord AS r
INNER JOIN etl.LoadBatch AS b ON b.BatchId = r.BatchId
ORDER BY b.StartedAtUtc DESC, r.RejectedRecordId DESC;
GO

-- 8. Verificar que la clave de fecha concuerda con la fecha del hecho.
SELECT f.opinion_id, f.fecha_id, f.fecha_opinion
FROM dbo.fact_opinion AS f
WHERE f.fecha_id <>
      YEAR(f.fecha_opinion) * 10000 +
      MONTH(f.fecha_opinion) * 100 +
      DAY(f.fecha_opinion);
GO
