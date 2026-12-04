namespace OpinionEtl;

internal sealed class CsvHeaders
{
    private static readonly string[] RequiredHeaders =
    [
        "record_id", "source_code", "source_name", "channel", "source_type",
        "opinion_date", "product_id", "product_name", "category", "comment"
    ];

    private readonly Dictionary<string, int> _positions;

    private CsvHeaders(Dictionary<string, int> positions)
    {
        _positions = positions;
    }

    public static CsvHeaders Create(CsvRecord headerRecord)
    {
        var positions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < headerRecord.Fields.Count; index++)
        {
            var name = headerRecord.Fields[index].Trim().TrimStart('\uFEFF');
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new InvalidDataException($"Encabezado vacío en la columna {index + 1}.");
            }

            if (!positions.TryAdd(name, index))
            {
                throw new InvalidDataException($"Encabezado duplicado: '{name}'.");
            }
        }

        var missing = RequiredHeaders.Where(header => !positions.ContainsKey(header)).ToArray();
        if (missing.Length > 0)
        {
            throw new InvalidDataException(
                $"Faltan columnas requeridas en la línea {headerRecord.StartLine}: {string.Join(", ", missing)}.");
        }

        return new CsvHeaders(positions);
    }

    public string Get(CsvRecord record, string header)
    {
        if (!_positions.TryGetValue(header, out var index))
        {
            return string.Empty;
        }

        if (record.Fields.Count != _positions.Count)
        {
            throw new DataValidationException(
                $"Cantidad de columnas incorrecta: se esperaban {_positions.Count} y se recibieron {record.Fields.Count}.");
        }

        return record.Fields[index];
    }

    public string TryGet(CsvRecord record, string header)
    {
        if (!_positions.TryGetValue(header, out var index) || index >= record.Fields.Count)
        {
            return string.Empty;
        }

        return record.Fields[index];
    }
}
