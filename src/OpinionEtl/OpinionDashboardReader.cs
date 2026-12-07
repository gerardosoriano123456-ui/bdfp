using Microsoft.Data.SqlClient;

namespace OpinionEtl;

public sealed record OpinionDashboardSummary(
    long TotalOpinions,
    long PositiveOpinions,
    long NegativeOpinions,
    long NeutralOpinions,
    decimal? SatisfactionPercent,
    decimal? AverageRating);

public sealed record OpinionDashboardSource(
    string SourceCode,
    string Name,
    string Channel,
    long OpinionCount);

public sealed record OpinionDashboardSentiment(
    string Name,
    long OpinionCount,
    decimal? Percent);

public sealed record OpinionDashboardMonth(DateTime Month, long OpinionCount);

public sealed record OpinionDashboardData(
    OpinionDashboardSummary Summary,
    IReadOnlyList<OpinionDashboardSource> Sources,
    IReadOnlyList<OpinionDashboardSentiment> Sentiments,
    IReadOnlyList<OpinionDashboardMonth> MonthlyOpinions);

public sealed class OpinionDashboardReader
{
    private const string DashboardQuery = """
        SELECT total_opiniones, opiniones_positivas, opiniones_negativas,
               opiniones_neutrales, porcentaje_satisfaccion, calificacion_promedio
        FROM dbo.vw_OpinionDashboardKpis;

        SELECT codigo_fuente, fuente, canal, total_opiniones
        FROM dbo.vw_OpinionDashboardSources
        ORDER BY total_opiniones DESC, fuente, codigo_fuente;

        SELECT sentimiento, total_opiniones, porcentaje
        FROM dbo.vw_OpinionDashboardSentiments
        ORDER BY CASE sentimiento
                     WHEN N'POSITIVO' THEN 1
                     WHEN N'NEUTRO' THEN 2
                     WHEN N'NEGATIVO' THEN 3
                     ELSE 4
                 END;

        SELECT fecha_mes, total_opiniones
        FROM dbo.vw_OpinionDashboardMonthly
        ORDER BY fecha_mes;
        """;

    public async Task<OpinionDashboardData> LoadAsync(
        string connectionString,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = DashboardQuery;
        command.CommandTimeout = 30;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException("La consulta de indicadores no devolvió resultados.");
        }

        var summary = new OpinionDashboardSummary(
            reader.GetInt64(0),
            reader.GetInt64(1),
            reader.GetInt64(2),
            reader.GetInt64(3),
            reader.IsDBNull(4) ? null : reader.GetDecimal(4),
            reader.IsDBNull(5) ? null : reader.GetDecimal(5));

        if (!await reader.NextResultAsync(cancellationToken))
        {
            throw new InvalidOperationException("No se devolvieron los datos de opiniones por fuente.");
        }

        var sources = new List<OpinionDashboardSource>();
        while (await reader.ReadAsync(cancellationToken))
        {
            sources.Add(new OpinionDashboardSource(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetInt64(3)));
        }

        if (!await reader.NextResultAsync(cancellationToken))
        {
            throw new InvalidOperationException("No se devolvió la distribución de sentimientos.");
        }

        var sentiments = new List<OpinionDashboardSentiment>();
        while (await reader.ReadAsync(cancellationToken))
        {
            sentiments.Add(new OpinionDashboardSentiment(
                reader.GetString(0),
                reader.GetInt64(1),
                reader.IsDBNull(2) ? null : reader.GetDecimal(2)));
        }

        if (!await reader.NextResultAsync(cancellationToken))
        {
            throw new InvalidOperationException("No se devolvió la evolución mensual de opiniones.");
        }

        var monthlyOpinions = new List<OpinionDashboardMonth>();
        while (await reader.ReadAsync(cancellationToken))
        {
            monthlyOpinions.Add(new OpinionDashboardMonth(
                reader.GetDateTime(0),
                reader.GetInt64(1)));
        }

        return new OpinionDashboardData(summary, sources, sentiments, monthlyOpinions);
    }
}
