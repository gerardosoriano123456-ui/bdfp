using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace OpinionEtl;

internal static partial class OpinionTransformer
{
    private static readonly HashSet<string> PositiveWords = new(StringComparer.Ordinal)
    {
        "bueno", "buena", "excelente", "increible", "perfecto", "perfecta",
        "encantado", "encantada", "satisfecho", "satisfecha", "recomendable",
        "rapido", "rapida", "util", "genial", "fantastico", "fantastica"
    };

    private static readonly HashSet<string> NegativeWords = new(StringComparer.Ordinal)
    {
        "malo", "mala", "terrible", "defectuoso", "defectuosa", "falla", "fallo",
        "roto", "rota", "lento", "lenta", "insatisfecho", "insatisfecha",
        "decepcionado", "decepcionada", "problema", "pesimo", "pesima"
    };

    public static OpinionRow Transform(CsvHeaders headers, CsvRecord record, string sourceFile)
    {
        if (record.Fields.Count == 0)
        {
            throw new DataValidationException("Fila CSV vacía.");
        }

        var recordId = Required(headers, record, "record_id", 400);
        var sourceCode = Required(headers, record, "source_code", 160).ToUpperInvariant();
        var sourceName = Required(headers, record, "source_name", 300);
        var channel = NormalizeChannel(Required(headers, record, "channel", 40));
        var sourceType = NormalizeSourceType(Required(headers, record, "source_type", 40), channel);
        var opinionDate = ParseDate(Required(headers, record, "opinion_date", 40), "opinion_date");

        var productCode = Required(headers, record, "product_id", 200);
        var productName = Required(headers, record, "product_name", 400);
        var category = Required(headers, record, "category", 300);
        var productSystem = Optional(headers, record, "product_system", 160) ?? "ANALISIS_OPINIONES";

        var customerCode = Optional(headers, record, "customer_id", 200);
        var customerSystem = Optional(headers, record, "customer_system", 160) ?? "ANALISIS_OPINIONES";
        var customerName = Optional(headers, record, "customer_name", 400);
        var country = Optional(headers, record, "country", 200);
        var region = Optional(headers, record, "region", 200);
        var city = Optional(headers, record, "city", 200);
        var customerType = Optional(headers, record, "customer_type", 160);
        if (customerCode is null)
        {
            customerSystem = "TECNICO";
            customerCode = "ANONIMO";
            customerName = null;
            country = null;
            region = null;
            city = null;
            customerType = null;
        }

        var eventCode = Optional(headers, record, "event_code", 160);
        var eventName = Optional(headers, record, "event_name", 400);
        var eventType = Optional(headers, record, "event_type", 160);
        DateTime? eventStart = null;
        DateTime? eventEnd = null;
        if (eventCode is null)
        {
            eventCode = "SIN_EVENTO";
            eventName = "Sin evento identificado";
            eventType = "NO_APLICA";
        }
        else
        {
            eventName = eventName ?? throw new DataValidationException("event_name es obligatorio cuando se informa event_code.");
            eventType = eventType ?? throw new DataValidationException("event_type es obligatorio cuando se informa event_code.");
            eventStart = OptionalDate(headers, record, "event_start");
            eventEnd = OptionalDate(headers, record, "event_end");
            if (eventStart.HasValue != eventEnd.HasValue || (eventStart.HasValue && eventEnd < eventStart))
            {
                throw new DataValidationException("event_start y event_end deben informarse juntos y en orden cronológico.");
            }
        }

        byte? age = null;
        var ageText = Optional(headers, record, "age", 10);
        if (ageText is not null)
        {
            if (!byte.TryParse(ageText, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedAge) || parsedAge > 120)
            {
                throw new DataValidationException("age debe ser un entero entre 0 y 120.");
            }

            age = parsedAge;
        }

        var comment = Required(headers, record, "comment", int.MaxValue);
        var (originalRating, scaleMinimum, scaleMaximum, ratingOnFive, sentiment, method) =
            ParseRatingAndSentiment(headers, record, comment);

        return new OpinionRow(
            sourceFile,
            record.StartLine,
            recordId,
            sourceCode,
            sourceName,
            channel,
            sourceType,
            opinionDate,
            productSystem,
            productCode,
            productName,
            category,
            Optional(headers, record, "brand", 200),
            customerSystem,
            customerCode,
            customerName,
            country,
            region,
            city,
            customerType,
            eventCode,
            eventName,
            eventType,
            eventStart,
            eventEnd,
            age,
            comment,
            originalRating,
            scaleMinimum,
            scaleMaximum,
            ratingOnFive,
            sentiment,
            method);
    }

    private static (decimal? Original, decimal? Minimum, decimal? Maximum, decimal? OnFive, string Sentiment, string Method)
        ParseRatingAndSentiment(CsvHeaders headers, CsvRecord record, string comment)
    {
        var ratingText = Optional(headers, record, "rating", 40);
        var minimumText = Optional(headers, record, "rating_min", 40);
        var maximumText = Optional(headers, record, "rating_max", 40);

        if (ratingText is null)
        {
            if (minimumText is not null || maximumText is not null)
            {
                throw new DataValidationException("rating_min y rating_max requieren un valor en rating.");
            }

            var sentiment = ClassifyComment(comment);
            return (null, null, null, null, sentiment, "DICCIONARIO_BASICO");
        }

        if (!TryParseDecimal(ratingText, out var original))
        {
            throw new DataValidationException("rating debe ser un número decimal válido.");
        }

        ValidateWarehouseDecimal(original, "rating");
        var minimum = minimumText is null ? 1m : ParseDecimal(minimumText, "rating_min");
        var maximum = maximumText is null ? 5m : ParseDecimal(maximumText, "rating_max");
        ValidateWarehouseDecimal(minimum, "rating_min");
        ValidateWarehouseDecimal(maximum, "rating_max");
        if (minimum >= maximum)
        {
            throw new DataValidationException("rating_min debe ser menor que rating_max.");
        }

        if (original < minimum || original > maximum)
        {
            throw new DataValidationException("rating está fuera del rango declarado.");
        }

        var normalized = decimal.Round(1m + ((original - minimum) * 4m / (maximum - minimum)), 2, MidpointRounding.AwayFromZero);
        var ratingSentiment = normalized >= 4m ? "POSITIVO" : normalized <= 2m ? "NEGATIVO" : "NEUTRO";
        return (original, minimum, maximum, normalized, ratingSentiment, "ESCALA_CALIFICACION");
    }

    private static void ValidateWarehouseDecimal(decimal value, string fieldName)
    {
        if (value is < -999999.9999m or > 999999.9999m || decimal.Round(value, 4) != value)
        {
            throw new DataValidationException($"{fieldName} excede la precisión decimal permitida.");
        }
    }

    private static string ClassifyComment(string comment)
    {
        var tokens = WordRegex().Matches(RemoveDiacritics(comment.ToLowerInvariant()))
            .Select(match => match.Value);
        var positive = 0;
        var negative = 0;
        foreach (var token in tokens)
        {
            if (PositiveWords.Contains(token))
            {
                positive++;
            }

            if (NegativeWords.Contains(token))
            {
                negative++;
            }
        }

        if (positive == negative)
        {
            return "SIN_CLASIFICAR";
        }

        return positive > negative ? "POSITIVO" : "NEGATIVO";
    }

    private static string NormalizeChannel(string value)
    {
        var normalized = RemoveDiacritics(value.Trim().ToUpperInvariant()).Replace(' ', '_');
        return normalized switch
        {
            "ENCUESTA" or "ENCUESTAS" or "SURVEY" or "SURVEYS" => "ENCUESTA",
            "WEB" or "RESENA_WEB" or "RESENAS_WEB" or "REVIEWS" => "WEB",
            "RED_SOCIAL" or "REDES_SOCIALES" or "SOCIAL" or "SOCIAL_MEDIA" or "FACEBOOK" or "INSTAGRAM" => "RED_SOCIAL",
            _ => throw new DataValidationException("channel debe ser ENCUESTA, WEB o RED_SOCIAL.")
        };
    }

    private static string NormalizeSourceType(string value, string channel)
    {
        var sourceType = value.Trim().ToUpperInvariant();
        var expected = channel switch
        {
            "ENCUESTA" => "CSV",
            "WEB" => "BASE_DATOS",
            "RED_SOCIAL" => "API_REST",
            _ => throw new InvalidOperationException("Canal ya validado no reconocido.")
        };

        if (!string.Equals(sourceType, expected, StringComparison.Ordinal))
        {
            throw new DataValidationException($"source_type debe ser {expected} para el canal {channel}.");
        }

        return sourceType;
    }

    private static string Required(CsvHeaders headers, CsvRecord record, string name, int maximumLength)
    {
        var value = NormalizeText(headers.Get(record, name));
        if (value.Length == 0)
        {
            throw new DataValidationException($"{name} es obligatorio.");
        }

        if (value.Length > maximumLength)
        {
            throw new DataValidationException($"{name} excede el máximo de {maximumLength} caracteres.");
        }

        return value;
    }

    private static string? Optional(CsvHeaders headers, CsvRecord record, string name, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(headers.TryGet(record, name)))
        {
            return null;
        }

        var value = NormalizeText(headers.Get(record, name));
        if (value.Length > maximumLength)
        {
            throw new DataValidationException($"{name} excede el máximo de {maximumLength} caracteres.");
        }

        return value;
    }

    private static DateTime? OptionalDate(CsvHeaders headers, CsvRecord record, string name)
    {
        var value = Optional(headers, record, name, 40);
        return value is null ? null : ParseDate(value, name);
    }

    private static DateTime ParseDate(string value, string fieldName)
    {
        if (!DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal,
                out var parsed))
        {
            throw new DataValidationException($"{fieldName} no tiene un formato de fecha válido.");
        }

        return parsed.UtcDateTime;
    }

    private static decimal ParseDecimal(string value, string fieldName)
    {
        if (!TryParseDecimal(value, out var parsed))
        {
            throw new DataValidationException($"{fieldName} debe ser un número decimal válido.");
        }

        return parsed;
    }

    private static bool TryParseDecimal(string value, out decimal parsed)
    {
        return decimal.TryParse(
            value,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out parsed);
    }

    private static string NormalizeText(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormKC).Trim();
        return WhitespaceRegex().Replace(normalized, " ");
    }

    private static string RemoveDiacritics(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var result = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                result.Append(character);
            }
        }

        return result.ToString().Normalize(NormalizationForm.FormC);
    }

    [GeneratedRegex(@"\p{L}+", RegexOptions.CultureInvariant)]
    private static partial Regex WordRegex();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRegex();
}
