using System.IO;
using OpinionEtl;

namespace OpinionEtl.Tests;

public sealed class OpinionEtlTests
{
    private const string RequiredHeader =
        "record_id,source_code,source_name,channel,source_type,opinion_date,product_id,product_name,category,comment";

    [Fact]
    public void CsvReaderSupportsQuotedCommasEscapedQuotesAndMultilineFields()
    {
        const string input = "name,comment\r\nAna,\"Me gusta, dijo \"\"sí\"\".\r\nSigue\"\r\n";

        var records = CsvRecordReader.Read(new StringReader(input)).ToArray();

        Assert.Equal(2, records.Length);
        Assert.Equal("Me gusta, dijo \"sí\".\r\nSigue", records[1].Fields[1]);
        Assert.Equal(2, records[1].StartLine);
    }

    [Fact]
    public void TransformerClassifiesCommentWhenRatingIsMissing()
    {
        var opinion = Transform(
            RequiredHeader,
            "ID-1,SRC,Encuestas,ENCUESTA,CSV,2026-10-15,501,Audífonos,Audio,El sonido excelente es útil.");

        Assert.Null(opinion.RatingOnFive);
        Assert.Equal("DICCIONARIO_BASICO", opinion.SentimentMethod);
        Assert.Equal("POSITIVO", opinion.Sentiment);
    }

    [Fact]
    public void TransformerNormalizesRatingFromDeclaredScale()
    {
        var opinion = Transform(
            $"{RequiredHeader},rating,rating_min,rating_max",
            "ID-2,SRC,Encuestas,ENCUESTA,CSV,2026-10-15,501,Audífonos,Audio,Calidad aceptable,5,0,10");

        Assert.Equal(3m, opinion.RatingOnFive);
        Assert.Equal("NEUTRO", opinion.Sentiment);
        Assert.Equal("ESCALA_CALIFICACION", opinion.SentimentMethod);
    }

    [Fact]
    public void TransformerRejectsRowsWithUnexpectedColumnCount()
    {
        var headers = CsvHeaders.Create(new CsvRecord(1, RequiredHeader.Split(',')));
        var row = new CsvRecord(2, "ID-3,SRC,Encuestas,ENCUESTA,CSV,2026-10-15,501,Audífonos,Audio".Split(','));

        var exception = Assert.Throws<DataValidationException>(
            () => OpinionTransformer.Transform(headers, row, "test.csv"));

        Assert.Contains("Cantidad de columnas incorrecta", exception.Message);
    }

    [Fact]
    public void TransformerRejectsRatingsThatCannotBeStoredWithoutRounding()
    {
        var exception = Assert.Throws<DataValidationException>(() => Transform(
            $"{RequiredHeader},rating,rating_min,rating_max",
            "ID-4,SRC,Encuestas,ENCUESTA,CSV,2026-10-15,501,Audífonos,Audio,Comentario,4.12345,1,5"));

        Assert.Contains("precisión decimal", exception.Message);
    }

    private static OpinionRow Transform(string header, string row)
    {
        var records = CsvRecordReader.Read(new StringReader($"{header}\r\n{row}\r\n")).ToArray();
        var headers = CsvHeaders.Create(records[0]);
        return OpinionTransformer.Transform(headers, records[1], "test.csv");
    }
}
