USE [analisis_opiniones_dw];
GO

-- Indicadores generales. La satisfacción es el porcentaje de opiniones positivas
-- sobre el total de opiniones; la calificación promedia solo las opiniones calificadas.
SELECT total_opiniones, opiniones_positivas, opiniones_negativas,
       opiniones_neutrales, porcentaje_satisfaccion, calificacion_promedio
FROM dbo.vw_OpinionDashboardKpis;
GO

-- Volumen por origen de datos (fuente y canal).
SELECT codigo_fuente, fuente, canal, total_opiniones
FROM dbo.vw_OpinionDashboardSources
ORDER BY total_opiniones DESC, fuente, codigo_fuente;
GO

-- Distribución de sentimientos; incluye SIN_CLASIFICAR si tiene registros.
SELECT sentimiento, total_opiniones, porcentaje
FROM dbo.vw_OpinionDashboardSentiments
ORDER BY CASE sentimiento
             WHEN N'POSITIVO' THEN 1
             WHEN N'NEUTRO' THEN 2
             WHEN N'NEGATIVO' THEN 3
             ELSE 4
         END;
GO

-- Evolución mensual según la fecha de la opinión.
SELECT fecha_mes, total_opiniones
FROM dbo.vw_OpinionDashboardMonthly
ORDER BY fecha_mes;
GO
