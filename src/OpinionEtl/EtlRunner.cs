namespace OpinionEtl;

public sealed record EtlRunOptions(
    string InputDirectory,
    string RejectedDirectory,
    string ConnectionString);

public sealed record EtlProgress(string Message, int Processed, string? CurrentFile = null);

public sealed record EtlRunResult(
    Guid BatchId,
    int FileCount,
    int Processed,
    int Inserted,
    int Duplicates,
    int Rejected,
    string RejectedFile);

public sealed class EtlRunner
{
    public static string DefaultConnectionString =>
        Environment.GetEnvironmentVariable("BDFP_SQLSERVER_CONNECTION")
        ?? "Server=localhost;Database=analisis_opiniones_dw;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Application Name=Bdfp.OpinionEtl";

    public static Task<string> TestConnectionAsync(string connectionString)
    {
        return SqlWarehouseLoader.TestConnectionAsync(connectionString);
    }

    public async Task<EtlRunResult> RunAsync(
        EtlRunOptions options,
        IProgress<EtlProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.InputDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.RejectedDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.ConnectionString);

        var inputDirectory = Path.GetFullPath(options.InputDirectory);
        var rejectedDirectory = Path.GetFullPath(options.RejectedDirectory);
        if (!Directory.Exists(inputDirectory))
        {
            throw new DirectoryNotFoundException($"No existe la carpeta de archivos CSV: {inputDirectory}");
        }

        var files = Directory.GetFiles(inputDirectory, "*.csv", SearchOption.TopDirectoryOnly)
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (files.Length == 0)
        {
            throw new FileNotFoundException($"No se encontraron archivos CSV en: {inputDirectory}");
        }

        var batchId = Guid.NewGuid();
        var sourceFiles = string.Join("; ", files.Select(Path.GetFileName));
        var loader = new SqlWarehouseLoader(options.ConnectionString);
        var processed = 0;
        var validationRejected = 0;
        var opinions = new List<OpinionRow>(SqlWarehouseLoader.BatchSize);
        var rejections = new List<RejectedRow>(SqlWarehouseLoader.BatchSize);

        try
        {
            await loader.StartBatchAsync(batchId, sourceFiles);

            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new EtlProgress($"Leyendo {Path.GetFileName(file)}", processed, Path.GetFileName(file)));
                using var reader = new StreamReader(file, detectEncodingFromByteOrderMarks: true);
                using var records = CsvRecordReader.Read(reader).GetEnumerator();
                if (!records.MoveNext())
                {
                    throw new InvalidDataException($"El archivo '{Path.GetFileName(file)}' está vacío.");
                }

                var headers = CsvHeaders.Create(records.Current);
                while (records.MoveNext())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var csvRecord = records.Current;
                    if (csvRecord.Fields.Count == 1 && string.IsNullOrWhiteSpace(csvRecord.Fields[0]))
                    {
                        continue;
                    }

                    processed++;
                    var sourceFile = Path.GetFileName(file);
                    try
                    {
                        opinions.Add(OpinionTransformer.Transform(headers, csvRecord, sourceFile));
                        if (opinions.Count >= SqlWarehouseLoader.BatchSize)
                        {
                            await loader.WriteOpinionsAsync(batchId, opinions);
                            opinions.Clear();
                        }
                    }
                    catch (DataValidationException exception)
                    {
                        validationRejected++;
                        var rejectedRecordId = headers.TryGet(csvRecord, "record_id").Trim();
                        if (rejectedRecordId.Length > 400)
                        {
                            rejectedRecordId = rejectedRecordId[..400];
                        }

                        rejections.Add(new RejectedRow(sourceFile, csvRecord.StartLine, rejectedRecordId, exception.Message));
                        if (rejections.Count >= SqlWarehouseLoader.BatchSize)
                        {
                            await loader.WriteRejectionsAsync(batchId, rejections);
                            rejections.Clear();
                        }
                    }

                    if (processed % 500 == 0)
                    {
                        progress?.Report(new EtlProgress($"Procesando {Path.GetFileName(file)}", processed, Path.GetFileName(file)));
                    }
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            await loader.WriteOpinionsAsync(batchId, opinions);
            await loader.WriteRejectionsAsync(batchId, rejections);
            progress?.Report(new EtlProgress("Insertando opiniones y dimensiones en SQL Server", processed));
            var result = await loader.LoadBatchAsync(batchId, processed, validationRejected);
            progress?.Report(new EtlProgress("Generando el informe de filas rechazadas", processed));
            var rejectedFile = await loader.ExportRejectionsAsync(batchId, rejectedDirectory);

            return new EtlRunResult(
                batchId,
                files.Length,
                processed,
                result.Inserted,
                result.Duplicates,
                validationRejected + result.Duplicates,
                rejectedFile);
        }
        catch (Exception exception)
        {
            try
            {
                await loader.MarkBatchFailedAsync(batchId, exception.Message);
            }
            catch (Exception loggingException)
            {
                throw new AggregateException(
                    $"Error ETL: {exception.Message} No se pudo registrar el fallo del lote: {loggingException.Message}",
                    exception,
                    loggingException);
            }

            throw;
        }
    }
}
