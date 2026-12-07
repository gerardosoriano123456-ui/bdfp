IF DB_ID(N'analisis_opiniones_dw') IS NULL
BEGIN
    EXEC(N'CREATE DATABASE [analisis_opiniones_dw]');
END;
GO

USE [analisis_opiniones_dw];
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF SCHEMA_ID(N'etl') IS NULL
BEGIN
    EXEC(N'CREATE SCHEMA [etl]');
END;
GO

IF OBJECT_ID(N'dbo.dim_fecha', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.dim_fecha
    (
        fecha_id int NOT NULL CONSTRAINT PK_dim_fecha PRIMARY KEY,
        fecha date NOT NULL,
        anio AS DATEPART(year, fecha),
        trimestre AS DATEPART(quarter, fecha),
        mes AS DATEPART(month, fecha),
        dia AS DATEPART(day, fecha),
        CONSTRAINT UQ_dim_fecha UNIQUE (fecha),
        CONSTRAINT CK_dim_fecha_clave CHECK
            (fecha_id = DATEPART(year, fecha) * 10000 + DATEPART(month, fecha) * 100 + DATEPART(day, fecha))
    );
END;
GO

IF OBJECT_ID(N'dbo.dim_fuente', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.dim_fuente
    (
        fuente_id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_dim_fuente PRIMARY KEY,
        codigo nvarchar(160) NOT NULL,
        nombre nvarchar(300) NOT NULL,
        canal nvarchar(40) NOT NULL,
        tipo_origen nvarchar(40) NOT NULL,
        CONSTRAINT UQ_dim_fuente_codigo UNIQUE (codigo),
        CONSTRAINT CK_dim_fuente_canal CHECK (canal IN (N'ENCUESTA', N'WEB', N'RED_SOCIAL')),
        CONSTRAINT CK_dim_fuente_tipo CHECK (tipo_origen IN (N'CSV', N'BASE_DATOS', N'API_REST'))
    );
END;
GO

IF OBJECT_ID(N'dbo.dim_producto', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.dim_producto
    (
        producto_id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_dim_producto PRIMARY KEY,
        sistema_origen nvarchar(160) NOT NULL,
        codigo_origen nvarchar(200) NOT NULL,
        nombre nvarchar(400) NOT NULL,
        categoria nvarchar(300) NOT NULL,
        marca nvarchar(200) NULL,
        CONSTRAINT UQ_dim_producto_origen UNIQUE (sistema_origen, codigo_origen)
    );
END;
GO

IF OBJECT_ID(N'dbo.dim_cliente', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.dim_cliente
    (
        cliente_id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_dim_cliente PRIMARY KEY,
        sistema_origen nvarchar(160) NOT NULL,
        codigo_origen nvarchar(200) NOT NULL,
        nombre nvarchar(400) NULL,
        pais nvarchar(200) NULL,
        region nvarchar(200) NULL,
        ciudad nvarchar(200) NULL,
        tipo_cliente nvarchar(160) NULL,
        CONSTRAINT UQ_dim_cliente_origen UNIQUE (sistema_origen, codigo_origen)
    );
END;
GO

IF OBJECT_ID(N'dbo.dim_sentimiento', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.dim_sentimiento
    (
        sentimiento_id tinyint NOT NULL CONSTRAINT PK_dim_sentimiento PRIMARY KEY,
        nombre nvarchar(60) NOT NULL CONSTRAINT UQ_dim_sentimiento_nombre UNIQUE,
        CONSTRAINT CK_dim_sentimiento_valor CHECK
        (
            (sentimiento_id = 0 AND nombre = N'SIN_CLASIFICAR') OR
            (sentimiento_id = 1 AND nombre = N'POSITIVO') OR
            (sentimiento_id = 2 AND nombre = N'NEGATIVO') OR
            (sentimiento_id = 3 AND nombre = N'NEUTRO')
        )
    );
END;
GO

IF OBJECT_ID(N'dbo.dim_evento', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.dim_evento
    (
        evento_id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_dim_evento PRIMARY KEY,
        codigo nvarchar(160) NOT NULL,
        nombre nvarchar(400) NOT NULL,
        tipo nvarchar(160) NOT NULL,
        fecha_inicio date NULL,
        fecha_fin date NULL,
        CONSTRAINT UQ_dim_evento_codigo UNIQUE (codigo),
        CONSTRAINT CK_dim_evento_fechas CHECK
        (
            (fecha_inicio IS NULL AND fecha_fin IS NULL) OR
            (fecha_inicio IS NOT NULL AND fecha_fin IS NOT NULL AND fecha_fin >= fecha_inicio)
        )
    );
END;
GO

IF OBJECT_ID(N'dbo.fact_opinion', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.fact_opinion
    (
        opinion_id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_fact_opinion PRIMARY KEY,
        id_opinion_origen nvarchar(400) NOT NULL,
        fecha_id int NOT NULL,
        producto_id int NOT NULL,
        cliente_id int NOT NULL CONSTRAINT DF_fact_cliente DEFAULT (0),
        fuente_id int NOT NULL,
        sentimiento_id tinyint NOT NULL CONSTRAINT DF_fact_sentimiento DEFAULT (0),
        evento_id int NOT NULL CONSTRAINT DF_fact_evento DEFAULT (0),
        fecha_opinion datetime2(0) NOT NULL,
        edad_al_opinar tinyint NULL,
        texto nvarchar(max) NULL,
        calificacion_5 decimal(4,2) NULL,
        valoracion_original decimal(10,4) NULL,
        escala_minima decimal(10,4) NULL,
        escala_maxima decimal(10,4) NULL,
        metodo_sentimiento nvarchar(200) NULL,
        fecha_carga_utc datetime2(0) NOT NULL CONSTRAINT DF_fact_fecha_carga DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT FK_fact_fecha FOREIGN KEY (fecha_id) REFERENCES dbo.dim_fecha (fecha_id),
        CONSTRAINT FK_fact_producto FOREIGN KEY (producto_id) REFERENCES dbo.dim_producto (producto_id),
        CONSTRAINT FK_fact_cliente FOREIGN KEY (cliente_id) REFERENCES dbo.dim_cliente (cliente_id),
        CONSTRAINT FK_fact_fuente FOREIGN KEY (fuente_id) REFERENCES dbo.dim_fuente (fuente_id),
        CONSTRAINT FK_fact_sentimiento FOREIGN KEY (sentimiento_id) REFERENCES dbo.dim_sentimiento (sentimiento_id),
        CONSTRAINT FK_fact_evento FOREIGN KEY (evento_id) REFERENCES dbo.dim_evento (evento_id),
        CONSTRAINT CK_fact_fecha CHECK
            (fecha_id = DATEPART(year, fecha_opinion) * 10000 + DATEPART(month, fecha_opinion) * 100 + DATEPART(day, fecha_opinion)),
        CONSTRAINT CK_fact_id_origen CHECK (LEN(LTRIM(RTRIM(id_opinion_origen))) > 0),
        CONSTRAINT CK_fact_edad CHECK (edad_al_opinar IS NULL OR edad_al_opinar <= 120),
        CONSTRAINT CK_fact_calificacion CHECK (calificacion_5 IS NULL OR calificacion_5 BETWEEN 1 AND 5),
        CONSTRAINT CK_fact_escala CHECK
        (
            (valoracion_original IS NULL AND escala_minima IS NULL AND escala_maxima IS NULL AND calificacion_5 IS NULL) OR
            (valoracion_original IS NOT NULL AND escala_minima IS NOT NULL AND escala_maxima IS NOT NULL
             AND escala_minima < escala_maxima
             AND valoracion_original BETWEEN escala_minima AND escala_maxima
             AND calificacion_5 IS NOT NULL AND calificacion_5 BETWEEN 1 AND 5)
        )
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_fact_fecha' AND parent_object_id = OBJECT_ID(N'dbo.fact_opinion'))
    ALTER TABLE dbo.fact_opinion ADD CONSTRAINT FK_fact_fecha FOREIGN KEY (fecha_id) REFERENCES dbo.dim_fecha (fecha_id);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_fact_producto' AND parent_object_id = OBJECT_ID(N'dbo.fact_opinion'))
    ALTER TABLE dbo.fact_opinion ADD CONSTRAINT FK_fact_producto FOREIGN KEY (producto_id) REFERENCES dbo.dim_producto (producto_id);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_fact_cliente' AND parent_object_id = OBJECT_ID(N'dbo.fact_opinion'))
    ALTER TABLE dbo.fact_opinion ADD CONSTRAINT FK_fact_cliente FOREIGN KEY (cliente_id) REFERENCES dbo.dim_cliente (cliente_id);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_fact_fuente' AND parent_object_id = OBJECT_ID(N'dbo.fact_opinion'))
    ALTER TABLE dbo.fact_opinion ADD CONSTRAINT FK_fact_fuente FOREIGN KEY (fuente_id) REFERENCES dbo.dim_fuente (fuente_id);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_fact_sentimiento' AND parent_object_id = OBJECT_ID(N'dbo.fact_opinion'))
    ALTER TABLE dbo.fact_opinion ADD CONSTRAINT FK_fact_sentimiento FOREIGN KEY (sentimiento_id) REFERENCES dbo.dim_sentimiento (sentimiento_id);
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_fact_evento' AND parent_object_id = OBJECT_ID(N'dbo.fact_opinion'))
    ALTER TABLE dbo.fact_opinion ADD CONSTRAINT FK_fact_evento FOREIGN KEY (evento_id) REFERENCES dbo.dim_evento (evento_id);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fact_opinion') AND name = N'UQ_fact_opinion_origen')
    CREATE UNIQUE INDEX UQ_fact_opinion_origen ON dbo.fact_opinion (fuente_id, id_opinion_origen);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.fact_opinion') AND name = N'IX_fact_opinion_fecha_producto')
    CREATE INDEX IX_fact_opinion_fecha_producto
        ON dbo.fact_opinion (fecha_id, producto_id)
        INCLUDE (fuente_id, cliente_id, sentimiento_id, calificacion_5);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.dim_fuente') AND name = N'UQ_dim_fuente_codigo')
    CREATE UNIQUE INDEX UQ_dim_fuente_codigo ON dbo.dim_fuente (codigo);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.dim_producto') AND name = N'UQ_dim_producto_origen')
    CREATE UNIQUE INDEX UQ_dim_producto_origen ON dbo.dim_producto (sistema_origen, codigo_origen);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.dim_cliente') AND name = N'UQ_dim_cliente_origen')
    CREATE UNIQUE INDEX UQ_dim_cliente_origen ON dbo.dim_cliente (sistema_origen, codigo_origen);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.dim_evento') AND name = N'UQ_dim_evento_codigo')
    CREATE UNIQUE INDEX UQ_dim_evento_codigo ON dbo.dim_evento (codigo);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.dim_sentimiento') AND name = N'UQ_dim_sentimiento_nombre')
    CREATE UNIQUE INDEX UQ_dim_sentimiento_nombre ON dbo.dim_sentimiento (nombre);
GO

IF OBJECT_ID(N'etl.LoadBatch', N'U') IS NULL
BEGIN
    CREATE TABLE etl.LoadBatch
    (
        BatchId uniqueidentifier NOT NULL CONSTRAINT PK_LoadBatch PRIMARY KEY,
        SourceFiles nvarchar(max) NOT NULL,
        StartedAtUtc datetime2(0) NOT NULL CONSTRAINT DF_LoadBatch_Started DEFAULT (SYSUTCDATETIME()),
        CompletedAtUtc datetime2(0) NULL,
        RecordsProcessed int NOT NULL CONSTRAINT DF_LoadBatch_Processed DEFAULT (0),
        RecordsInserted int NOT NULL CONSTRAINT DF_LoadBatch_Inserted DEFAULT (0),
        RecordsRejected int NOT NULL CONSTRAINT DF_LoadBatch_Rejected DEFAULT (0),
        Duplicates int NOT NULL CONSTRAINT DF_LoadBatch_Duplicates DEFAULT (0),
        Status nvarchar(20) NOT NULL,
        ErrorMessage nvarchar(2000) NULL,
        CONSTRAINT CK_LoadBatch_Status CHECK (Status IN (N'PROCESSING', N'COMPLETED', N'FAILED'))
    );
END;
GO

IF OBJECT_ID(N'etl.StagingOpinion', N'U') IS NULL
BEGIN
    CREATE TABLE etl.StagingOpinion
    (
        StageId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_StagingOpinion PRIMARY KEY,
        BatchId uniqueidentifier NOT NULL,
        SourceFile nvarchar(260) NOT NULL,
        RowNumber bigint NOT NULL,
        RecordId nvarchar(400) NOT NULL,
        SourceCode nvarchar(160) NOT NULL,
        SourceName nvarchar(300) NOT NULL,
        Channel nvarchar(40) NOT NULL,
        SourceType nvarchar(40) NOT NULL,
        OpinionDate datetime2(0) NOT NULL,
        ProductSystem nvarchar(160) NOT NULL,
        ProductCode nvarchar(200) NOT NULL,
        ProductName nvarchar(400) NOT NULL,
        Category nvarchar(300) NOT NULL,
        Brand nvarchar(200) NULL,
        CustomerSystem nvarchar(160) NOT NULL,
        CustomerCode nvarchar(200) NOT NULL,
        CustomerName nvarchar(400) NULL,
        Country nvarchar(200) NULL,
        Region nvarchar(200) NULL,
        City nvarchar(200) NULL,
        CustomerType nvarchar(160) NULL,
        EventCode nvarchar(160) NOT NULL,
        EventName nvarchar(400) NOT NULL,
        EventType nvarchar(160) NOT NULL,
        EventStart date NULL,
        EventEnd date NULL,
        Age tinyint NULL,
        OpinionText nvarchar(max) NOT NULL,
        OriginalRating decimal(10,4) NULL,
        ScaleMinimum decimal(10,4) NULL,
        ScaleMaximum decimal(10,4) NULL,
        RatingOnFive decimal(4,2) NULL,
        Sentiment nvarchar(60) NOT NULL,
        SentimentMethod nvarchar(200) NOT NULL,
        CONSTRAINT FK_StagingOpinion_LoadBatch FOREIGN KEY (BatchId) REFERENCES etl.LoadBatch (BatchId)
    );
END;
GO

IF OBJECT_ID(N'etl.RejectedRecord', N'U') IS NULL
BEGIN
    CREATE TABLE etl.RejectedRecord
    (
        RejectedRecordId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_RejectedRecord PRIMARY KEY,
        BatchId uniqueidentifier NOT NULL,
        SourceFile nvarchar(260) NOT NULL,
        RowNumber bigint NOT NULL,
        RecordId nvarchar(400) NULL,
        Reason nvarchar(500) NOT NULL,
        CreatedAtUtc datetime2(0) NOT NULL CONSTRAINT DF_RejectedRecord_Created DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT FK_RejectedRecord_LoadBatch FOREIGN KEY (BatchId) REFERENCES etl.LoadBatch (BatchId)
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'etl.StagingOpinion') AND name = N'IX_StagingOpinion_BatchId')
    CREATE INDEX IX_StagingOpinion_BatchId ON etl.StagingOpinion (BatchId, StageId)
        INCLUDE (SourceCode, RecordId);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'etl.RejectedRecord') AND name = N'IX_RejectedRecord_BatchId')
    CREATE INDEX IX_RejectedRecord_BatchId ON etl.RejectedRecord (BatchId, RejectedRecordId);
GO

IF NOT EXISTS (SELECT 1 FROM dbo.dim_sentimiento WHERE sentimiento_id = 0)
    INSERT INTO dbo.dim_sentimiento (sentimiento_id, nombre) VALUES (0, N'SIN_CLASIFICAR');
IF NOT EXISTS (SELECT 1 FROM dbo.dim_sentimiento WHERE sentimiento_id = 1)
    INSERT INTO dbo.dim_sentimiento (sentimiento_id, nombre) VALUES (1, N'POSITIVO');
IF NOT EXISTS (SELECT 1 FROM dbo.dim_sentimiento WHERE sentimiento_id = 2)
    INSERT INTO dbo.dim_sentimiento (sentimiento_id, nombre) VALUES (2, N'NEGATIVO');
IF NOT EXISTS (SELECT 1 FROM dbo.dim_sentimiento WHERE sentimiento_id = 3)
    INSERT INTO dbo.dim_sentimiento (sentimiento_id, nombre) VALUES (3, N'NEUTRO');
GO

SET IDENTITY_INSERT dbo.dim_cliente ON;
IF NOT EXISTS (SELECT 1 FROM dbo.dim_cliente WHERE sistema_origen = N'TECNICO' AND codigo_origen = N'ANONIMO')
    INSERT INTO dbo.dim_cliente (cliente_id, sistema_origen, codigo_origen, nombre)
    VALUES (0, N'TECNICO', N'ANONIMO', N'Cliente no identificado');
SET IDENTITY_INSERT dbo.dim_cliente OFF;
GO

SET IDENTITY_INSERT dbo.dim_evento ON;
IF NOT EXISTS (SELECT 1 FROM dbo.dim_evento WHERE codigo = N'SIN_EVENTO')
    INSERT INTO dbo.dim_evento (evento_id, codigo, nombre, tipo)
    VALUES (0, N'SIN_EVENTO', N'Sin evento identificado', N'NO_APLICA');
SET IDENTITY_INSERT dbo.dim_evento OFF;
GO

CREATE OR ALTER PROCEDURE etl.usp_LoadOpinionsBatch
    @BatchId uniqueidentifier,
    @ProcessedCount int,
    @ValidationRejectedCount int,
    @InsertedCount int OUTPUT,
    @DuplicateCount int OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    SET @InsertedCount = 0;
    SET @DuplicateCount = 0;

    IF NOT EXISTS (SELECT 1 FROM etl.LoadBatch WHERE BatchId = @BatchId AND Status = N'PROCESSING')
        THROW 51000, 'El lote no existe o no está en estado PROCESSING.', 1;

    BEGIN TRY
        BEGIN TRANSACTION;

        ;WITH SourceRows AS
        (
            SELECT s.SourceCode, s.SourceName, s.Channel, s.SourceType,
                   ROW_NUMBER() OVER (PARTITION BY s.SourceCode ORDER BY s.StageId) AS row_num
            FROM etl.StagingOpinion AS s
            WHERE s.BatchId = @BatchId
        )
        INSERT INTO dbo.dim_fuente (codigo, nombre, canal, tipo_origen)
        SELECT s.SourceCode, s.SourceName, s.Channel, s.SourceType
        FROM SourceRows AS s
        WHERE s.row_num = 1
          AND NOT EXISTS
          (
              SELECT 1
              FROM dbo.dim_fuente AS d WITH (UPDLOCK, HOLDLOCK)
              WHERE d.codigo = s.SourceCode
          );

        SELECT s.*,
               d.fuente_id AS SourceId,
               ROW_NUMBER() OVER
               (
                   PARTITION BY s.SourceCode, s.RecordId
                   ORDER BY s.StageId
               ) AS DuplicateOrdinal
        INTO #Ranked
        FROM etl.StagingOpinion AS s
        INNER JOIN dbo.dim_fuente AS d ON d.codigo = s.SourceCode
        WHERE s.BatchId = @BatchId;

        CREATE CLUSTERED INDEX IX_Ranked_StageId ON #Ranked (StageId);

        SELECT r.*
        INTO #Pending
        FROM #Ranked AS r
        WHERE r.DuplicateOrdinal = 1
          AND NOT EXISTS
          (
              SELECT 1
              FROM dbo.fact_opinion AS f WITH (UPDLOCK, HOLDLOCK, INDEX(UQ_fact_opinion_origen))
              WHERE f.fuente_id = r.SourceId
                AND f.id_opinion_origen = r.RecordId
          );

        SELECT @DuplicateCount = (SELECT COUNT(*) FROM #Ranked) - (SELECT COUNT(*) FROM #Pending);

        INSERT INTO etl.RejectedRecord (BatchId, SourceFile, RowNumber, RecordId, Reason)
        SELECT @BatchId, r.SourceFile, r.RowNumber, r.RecordId,
               CASE WHEN r.DuplicateOrdinal > 1
                    THEN N'Registro duplicado dentro del lote.'
                    ELSE N'El registro ya existe en el Data Warehouse.'
               END
        FROM #Ranked AS r
        WHERE NOT EXISTS (SELECT 1 FROM #Pending AS p WHERE p.StageId = r.StageId);

        ;WITH ProductRows AS
        (
            SELECT p.ProductSystem, p.ProductCode, p.ProductName, p.Category, p.Brand,
                   ROW_NUMBER() OVER
                   (
                       PARTITION BY p.ProductSystem, p.ProductCode
                       ORDER BY p.StageId
                   ) AS row_num
            FROM #Pending AS p
        )
        INSERT INTO dbo.dim_producto (sistema_origen, codigo_origen, nombre, categoria, marca)
        SELECT p.ProductSystem, p.ProductCode, p.ProductName, p.Category, p.Brand
        FROM ProductRows AS p
        WHERE p.row_num = 1
          AND NOT EXISTS
          (
              SELECT 1
              FROM dbo.dim_producto AS d WITH (UPDLOCK, HOLDLOCK)
              WHERE d.sistema_origen = p.ProductSystem
                AND d.codigo_origen = p.ProductCode
          );

        ;WITH CustomerRows AS
        (
            SELECT p.CustomerSystem, p.CustomerCode, p.CustomerName, p.Country,
                   p.Region, p.City, p.CustomerType,
                   ROW_NUMBER() OVER
                   (
                       PARTITION BY p.CustomerSystem, p.CustomerCode
                       ORDER BY p.StageId
                   ) AS row_num
            FROM #Pending AS p
        )
        INSERT INTO dbo.dim_cliente
            (sistema_origen, codigo_origen, nombre, pais, region, ciudad, tipo_cliente)
        SELECT c.CustomerSystem, c.CustomerCode, c.CustomerName, c.Country,
               c.Region, c.City, c.CustomerType
        FROM CustomerRows AS c
        WHERE c.row_num = 1
          AND NOT EXISTS
          (
              SELECT 1
              FROM dbo.dim_cliente AS d WITH (UPDLOCK, HOLDLOCK)
              WHERE d.sistema_origen = c.CustomerSystem
                AND d.codigo_origen = c.CustomerCode
          );

        ;WITH EventRows AS
        (
            SELECT p.EventCode, p.EventName, p.EventType, p.EventStart, p.EventEnd,
                   ROW_NUMBER() OVER (PARTITION BY p.EventCode ORDER BY p.StageId) AS row_num
            FROM #Pending AS p
        )
        INSERT INTO dbo.dim_evento (codigo, nombre, tipo, fecha_inicio, fecha_fin)
        SELECT e.EventCode, e.EventName, e.EventType, e.EventStart, e.EventEnd
        FROM EventRows AS e
        WHERE e.row_num = 1
          AND NOT EXISTS
          (
              SELECT 1
              FROM dbo.dim_evento AS d WITH (UPDLOCK, HOLDLOCK)
              WHERE d.codigo = e.EventCode
          );

        INSERT INTO dbo.dim_fecha (fecha_id, fecha)
        SELECT DISTINCT
               YEAR(CONVERT(date, p.OpinionDate)) * 10000 +
                   MONTH(CONVERT(date, p.OpinionDate)) * 100 +
                   DAY(CONVERT(date, p.OpinionDate)),
               CONVERT(date, p.OpinionDate)
        FROM #Pending AS p
        WHERE NOT EXISTS
        (
            SELECT 1
            FROM dbo.dim_fecha AS d WITH (UPDLOCK, HOLDLOCK)
            WHERE d.fecha = CONVERT(date, p.OpinionDate)
        );

        INSERT INTO dbo.fact_opinion
        (
            id_opinion_origen, fecha_id, producto_id, cliente_id, fuente_id,
            sentimiento_id, evento_id, fecha_opinion, edad_al_opinar, texto,
            calificacion_5, valoracion_original, escala_minima, escala_maxima,
            metodo_sentimiento
        )
        SELECT p.RecordId,
               f.fecha_id,
               pr.producto_id,
               cl.cliente_id,
               p.SourceId,
               se.sentimiento_id,
               ev.evento_id,
               p.OpinionDate,
               p.Age,
               p.OpinionText,
               p.RatingOnFive,
               p.OriginalRating,
               p.ScaleMinimum,
               p.ScaleMaximum,
               p.SentimentMethod
        FROM #Pending AS p
        INNER JOIN dbo.dim_fecha AS f ON f.fecha = CONVERT(date, p.OpinionDate)
        INNER JOIN dbo.dim_producto AS pr
            ON pr.sistema_origen = p.ProductSystem
           AND pr.codigo_origen = p.ProductCode
        INNER JOIN dbo.dim_cliente AS cl
            ON cl.sistema_origen = p.CustomerSystem
           AND cl.codigo_origen = p.CustomerCode
        INNER JOIN dbo.dim_sentimiento AS se ON se.nombre = p.Sentiment
        INNER JOIN dbo.dim_evento AS ev ON ev.codigo = p.EventCode;

        SET @InsertedCount = @@ROWCOUNT;

        DELETE FROM etl.StagingOpinion WHERE BatchId = @BatchId;

        UPDATE etl.LoadBatch
        SET CompletedAtUtc = SYSUTCDATETIME(),
            RecordsProcessed = @ProcessedCount,
            RecordsInserted = @InsertedCount,
            RecordsRejected = @ValidationRejectedCount + @DuplicateCount,
            Duplicates = @DuplicateCount,
            Status = N'COMPLETED',
            ErrorMessage = NULL
        WHERE BatchId = @BatchId;

        COMMIT TRANSACTION;
        SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0
            ROLLBACK TRANSACTION;
        SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE etl.usp_MarkBatchFailed
    @BatchId uniqueidentifier,
    @ErrorMessage nvarchar(2000)
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM etl.StagingOpinion WHERE BatchId = @BatchId;
    UPDATE etl.LoadBatch
    SET Status = N'FAILED',
        CompletedAtUtc = SYSUTCDATETIME(),
        ErrorMessage = @ErrorMessage
    WHERE BatchId = @BatchId AND Status = N'PROCESSING';
END;
GO

CREATE OR ALTER VIEW dbo.vw_OpinionSummary
AS
    SELECT f.fecha_id,
           dt.fecha,
           dt.anio,
           dt.trimestre,
           dt.mes,
           pr.producto_id,
           pr.codigo_origen AS producto_codigo,
           pr.nombre AS producto,
           so.canal,
           so.nombre AS fuente,
           se.nombre AS sentimiento,
           COUNT_BIG(*) AS total_opiniones,
           AVG(CONVERT(decimal(6,2), f.calificacion_5)) AS calificacion_promedio
    FROM dbo.fact_opinion AS f
    INNER JOIN dbo.dim_fecha AS dt ON dt.fecha_id = f.fecha_id
    INNER JOIN dbo.dim_producto AS pr ON pr.producto_id = f.producto_id
    INNER JOIN dbo.dim_fuente AS so ON so.fuente_id = f.fuente_id
    INNER JOIN dbo.dim_sentimiento AS se ON se.sentimiento_id = f.sentimiento_id
    GROUP BY f.fecha_id, dt.fecha, dt.anio, dt.trimestre, dt.mes,
             pr.producto_id, pr.codigo_origen, pr.nombre, so.canal, so.nombre, se.nombre;
GO

CREATE OR ALTER VIEW dbo.vw_ProductSatisfactionMonthly
AS
    SELECT dt.anio,
           dt.mes,
           pr.producto_id,
           pr.codigo_origen AS producto_codigo,
           pr.nombre AS producto,
           COUNT_BIG(*) AS total_opiniones,
           AVG(CONVERT(decimal(6,2), f.calificacion_5)) AS calificacion_promedio,
           CONVERT(decimal(6,2),
               100.0 * SUM(CASE WHEN se.nombre = N'POSITIVO' THEN 1 ELSE 0 END) /
               NULLIF(COUNT_BIG(*), 0)) AS porcentaje_positivo
    FROM dbo.fact_opinion AS f
    INNER JOIN dbo.dim_fecha AS dt ON dt.fecha_id = f.fecha_id
    INNER JOIN dbo.dim_producto AS pr ON pr.producto_id = f.producto_id
    INNER JOIN dbo.dim_sentimiento AS se ON se.sentimiento_id = f.sentimiento_id
    GROUP BY dt.anio, dt.mes, pr.producto_id, pr.codigo_origen, pr.nombre;
GO

CREATE OR ALTER VIEW dbo.vw_EtlLoadHistory
AS
    SELECT BatchId, SourceFiles, StartedAtUtc, CompletedAtUtc,
           RecordsProcessed, RecordsInserted, RecordsRejected, Duplicates,
           Status, ErrorMessage
    FROM etl.LoadBatch;
GO

CREATE OR ALTER VIEW dbo.vw_OpinionDashboardKpis
AS
    SELECT COUNT_BIG(f.opinion_id) AS total_opiniones,
           COALESCE(SUM(CASE WHEN s.nombre = N'POSITIVO' THEN CONVERT(bigint, 1) ELSE CONVERT(bigint, 0) END), 0)
               AS opiniones_positivas,
           COALESCE(SUM(CASE WHEN s.nombre = N'NEGATIVO' THEN CONVERT(bigint, 1) ELSE CONVERT(bigint, 0) END), 0)
               AS opiniones_negativas,
           COALESCE(SUM(CASE WHEN s.nombre = N'NEUTRO' THEN CONVERT(bigint, 1) ELSE CONVERT(bigint, 0) END), 0)
               AS opiniones_neutrales,
           CONVERT(decimal(6,2),
               100.0 * COALESCE(SUM(CASE WHEN s.nombre = N'POSITIVO' THEN CONVERT(bigint, 1) ELSE CONVERT(bigint, 0) END), 0)
               / NULLIF(COUNT_BIG(f.opinion_id), 0)) AS porcentaje_satisfaccion,
           AVG(CONVERT(decimal(6,2), f.calificacion_5)) AS calificacion_promedio
    FROM dbo.fact_opinion AS f
    INNER JOIN dbo.dim_sentimiento AS s ON s.sentimiento_id = f.sentimiento_id;
GO

CREATE OR ALTER VIEW dbo.vw_OpinionDashboardSources
AS
    SELECT s.codigo AS codigo_fuente,
           s.nombre AS fuente,
           s.canal,
           COUNT_BIG(f.opinion_id) AS total_opiniones
    FROM dbo.dim_fuente AS s
    LEFT JOIN dbo.fact_opinion AS f ON f.fuente_id = s.fuente_id
    GROUP BY s.fuente_id, s.codigo, s.nombre, s.canal;
GO

CREATE OR ALTER VIEW dbo.vw_OpinionDashboardSentiments
AS
    WITH sentiment_counts AS
    (
        SELECT s.nombre AS sentimiento,
               COUNT_BIG(f.opinion_id) AS total_opiniones
        FROM dbo.dim_sentimiento AS s
        LEFT JOIN dbo.fact_opinion AS f ON f.sentimiento_id = s.sentimiento_id
        GROUP BY s.sentimiento_id, s.nombre
    )
    SELECT sentimiento,
           total_opiniones,
           CONVERT(decimal(6,2),
               100.0 * total_opiniones / NULLIF(SUM(total_opiniones) OVER (), 0)) AS porcentaje
    FROM sentiment_counts;
GO

CREATE OR ALTER VIEW dbo.vw_OpinionDashboardMonthly
AS
    SELECT DATEFROMPARTS(YEAR(f.fecha_opinion), MONTH(f.fecha_opinion), 1) AS fecha_mes,
           COUNT_BIG(*) AS total_opiniones
    FROM dbo.fact_opinion AS f
    GROUP BY YEAR(f.fecha_opinion), MONTH(f.fecha_opinion);
GO
