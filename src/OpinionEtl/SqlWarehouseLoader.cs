using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;

namespace OpinionEtl;

internal sealed class SqlWarehouseLoader(string connectionString)
{
    public const int BatchSize = 2_000;

    public static async Task<string> TestConnectionAsync(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT DB_NAME();";
        var databaseName = (string?)await command.ExecuteScalarAsync();
        return databaseName ?? throw new InvalidOperationException("SQL Server no devolvió el nombre de la base de datos.");
    }

    public async Task StartBatchAsync(Guid batchId, string sourceFiles)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO etl.LoadBatch (BatchId, SourceFiles, Status)
            VALUES (@BatchId, @SourceFiles, N'PROCESSING');
            """;
        command.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = batchId;
        command.Parameters.Add("@SourceFiles", SqlDbType.NVarChar, -1).Value = sourceFiles;
        await command.ExecuteNonQueryAsync();
    }

    public async Task WriteOpinionsAsync(Guid batchId, IReadOnlyCollection<OpinionRow> rows)
    {
        if (rows.Count == 0)
        {
            return;
        }

        var table = CreateOpinionTable();
        foreach (var row in rows)
        {
            table.Rows.Add(
                batchId,
                row.SourceFile,
                row.RowNumber,
                row.RecordId,
                row.SourceCode,
                row.SourceName,
                row.Channel,
                row.SourceType,
                row.OpinionDate,
                row.ProductSystem,
                row.ProductCode,
                row.ProductName,
                row.Category,
                DbValue(row.Brand),
                row.CustomerSystem,
                row.CustomerCode,
                DbValue(row.CustomerName),
                DbValue(row.Country),
                DbValue(row.Region),
                DbValue(row.City),
                DbValue(row.CustomerType),
                row.EventCode,
                row.EventName,
                row.EventType,
                DbValue(row.EventStart),
                DbValue(row.EventEnd),
                DbValue(row.Age),
                row.OpinionText,
                DbValue(row.OriginalRating),
                DbValue(row.ScaleMinimum),
                DbValue(row.ScaleMaximum),
                DbValue(row.RatingOnFive),
                row.Sentiment,
                row.SentimentMethod);
        }

        await BulkCopyAsync(table, "etl.StagingOpinion");
    }

    public async Task WriteRejectionsAsync(Guid batchId, IReadOnlyCollection<RejectedRow> rows)
    {
        if (rows.Count == 0)
        {
            return;
        }

        var table = new DataTable();
        table.Columns.Add("BatchId", typeof(Guid));
        table.Columns.Add("SourceFile", typeof(string));
        table.Columns.Add("RowNumber", typeof(long));
        table.Columns.Add("RecordId", typeof(string));
        table.Columns.Add("Reason", typeof(string));

        foreach (var row in rows)
        {
            table.Rows.Add(batchId, row.SourceFile, row.RowNumber, DbValue(row.RecordId), row.Reason);
        }

        await BulkCopyAsync(table, "etl.RejectedRecord");
    }

    public async Task<LoadResult> LoadBatchAsync(Guid batchId, int processed, int validationRejected)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = "etl.usp_LoadOpinionsBatch";
        command.CommandTimeout = 0;
        command.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = batchId;
        command.Parameters.Add("@ProcessedCount", SqlDbType.Int).Value = processed;
        command.Parameters.Add("@ValidationRejectedCount", SqlDbType.Int).Value = validationRejected;

        var inserted = command.Parameters.Add("@InsertedCount", SqlDbType.Int);
        inserted.Direction = ParameterDirection.Output;
        var duplicates = command.Parameters.Add("@DuplicateCount", SqlDbType.Int);
        duplicates.Direction = ParameterDirection.Output;

        await command.ExecuteNonQueryAsync();
        return new LoadResult(
            Convert.ToInt32(inserted.Value, CultureInfo.InvariantCulture),
            Convert.ToInt32(duplicates.Value, CultureInfo.InvariantCulture));
    }

    public async Task<string> ExportRejectionsAsync(Guid batchId, string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        var outputPath = Path.Combine(outputDirectory, $"rechazados_{batchId:N}.csv");
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT SourceFile, RowNumber, RecordId, Reason
            FROM etl.RejectedRecord
            WHERE BatchId = @BatchId
            ORDER BY RejectedRecordId;
            """;
        command.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = batchId;

        await using var reader = await command.ExecuteReaderAsync();
        await using var writer = new StreamWriter(outputPath, false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        await writer.WriteLineAsync("archivo,fila,record_id,motivo");
        while (await reader.ReadAsync())
        {
            var fields = new[]
            {
                reader.GetString(0),
                reader.GetInt64(1).ToString(CultureInfo.InvariantCulture),
                reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                reader.GetString(3)
            };
            await writer.WriteLineAsync(string.Join(",", fields.Select(CsvEscape)));
        }

        return outputPath;
    }

    public async Task MarkBatchFailedAsync(Guid batchId, string error)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = "etl.usp_MarkBatchFailed";
        command.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier).Value = batchId;
        command.Parameters.Add("@ErrorMessage", SqlDbType.NVarChar, 2_000).Value =
            error.Length > 2_000 ? error[..2_000] : error;
        await command.ExecuteNonQueryAsync();
    }

    private async Task BulkCopyAsync(DataTable table, string destinationTable)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        using var transaction = connection.BeginTransaction();
        using var bulkCopy = new SqlBulkCopy(
            connection,
            SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.TableLock,
            transaction)
        {
            DestinationTableName = destinationTable,
            BatchSize = BatchSize,
            BulkCopyTimeout = 0
        };

        foreach (DataColumn column in table.Columns)
        {
            bulkCopy.ColumnMappings.Add(column.ColumnName, column.ColumnName);
        }

        try
        {
            await bulkCopy.WriteToServerAsync(table);
            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    private static DataTable CreateOpinionTable()
    {
        var table = new DataTable();
        AddColumn(table, "BatchId", typeof(Guid));
        AddColumn(table, "SourceFile", typeof(string));
        AddColumn(table, "RowNumber", typeof(long));
        AddColumn(table, "RecordId", typeof(string));
        AddColumn(table, "SourceCode", typeof(string));
        AddColumn(table, "SourceName", typeof(string));
        AddColumn(table, "Channel", typeof(string));
        AddColumn(table, "SourceType", typeof(string));
        AddColumn(table, "OpinionDate", typeof(DateTime));
        AddColumn(table, "ProductSystem", typeof(string));
        AddColumn(table, "ProductCode", typeof(string));
        AddColumn(table, "ProductName", typeof(string));
        AddColumn(table, "Category", typeof(string));
        AddColumn(table, "Brand", typeof(string), true);
        AddColumn(table, "CustomerSystem", typeof(string));
        AddColumn(table, "CustomerCode", typeof(string));
        AddColumn(table, "CustomerName", typeof(string), true);
        AddColumn(table, "Country", typeof(string), true);
        AddColumn(table, "Region", typeof(string), true);
        AddColumn(table, "City", typeof(string), true);
        AddColumn(table, "CustomerType", typeof(string), true);
        AddColumn(table, "EventCode", typeof(string));
        AddColumn(table, "EventName", typeof(string));
        AddColumn(table, "EventType", typeof(string));
        AddColumn(table, "EventStart", typeof(DateTime), true);
        AddColumn(table, "EventEnd", typeof(DateTime), true);
        AddColumn(table, "Age", typeof(byte), true);
        AddColumn(table, "OpinionText", typeof(string));
        AddColumn(table, "OriginalRating", typeof(decimal), true);
        AddColumn(table, "ScaleMinimum", typeof(decimal), true);
        AddColumn(table, "ScaleMaximum", typeof(decimal), true);
        AddColumn(table, "RatingOnFive", typeof(decimal), true);
        AddColumn(table, "Sentiment", typeof(string));
        AddColumn(table, "SentimentMethod", typeof(string));
        return table;
    }

    private static void AddColumn(DataTable table, string name, Type type, bool nullable = false)
    {
        table.Columns.Add(new DataColumn(name, type) { AllowDBNull = nullable });
    }

    private static object DbValue(object? value)
    {
        return value ?? DBNull.Value;
    }

    private static string CsvEscape(string value)
    {
        return value.IndexOfAny([',', '"', '\r', '\n']) < 0
            ? value
            : $"\"{value.Replace("\"", "\"\"")}\"";
    }
}

internal sealed record LoadResult(int Inserted, int Duplicates);
