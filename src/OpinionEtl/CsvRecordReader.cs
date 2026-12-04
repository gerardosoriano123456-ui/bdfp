using System.Text;

namespace OpinionEtl;

internal sealed record CsvRecord(long StartLine, IReadOnlyList<string> Fields);

internal static class CsvRecordReader
{
    public static IEnumerable<CsvRecord> Read(TextReader reader)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        var quoteClosed = false;
        var line = 1L;
        var recordStartLine = 1L;
        var hasRecordContent = false;

        while (true)
        {
            var value = reader.Read();
            if (value < 0)
            {
                break;
            }

            var character = (char)value;
            hasRecordContent = true;

            if (inQuotes)
            {
                if (character == '"')
                {
                    if (reader.Peek() == '"')
                    {
                        reader.Read();
                        field.Append('"');
                    }
                    else
                    {
                        inQuotes = false;
                        quoteClosed = true;
                    }
                }
                else if (character is '\r' or '\n')
                {
                    if (character == '\r' && reader.Peek() == '\n')
                    {
                        reader.Read();
                        field.Append("\r\n");
                    }
                    else
                    {
                        field.Append(character);
                    }

                    line++;
                }
                else
                {
                    field.Append(character);
                }

                continue;
            }

            if (quoteClosed)
            {
                if (character is ' ' or '\t')
                {
                    continue;
                }

                if (character == ',')
                {
                    fields.Add(field.ToString());
                    field.Clear();
                    quoteClosed = false;
                    continue;
                }

                if (character is '\r' or '\n')
                {
                    fields.Add(field.ToString());
                    yield return new CsvRecord(recordStartLine, fields.ToArray());
                    fields.Clear();
                    field.Clear();
                    quoteClosed = false;
                    ConsumeLineEnding(reader, character);
                    line++;
                    recordStartLine = line;
                    hasRecordContent = false;
                    continue;
                }

                throw new FormatException($"Carácter inesperado después de una comilla de cierre en la línea {line}.");
            }

            if (character == '"')
            {
                if (field.Length != 0)
                {
                    throw new FormatException($"Comilla fuera de lugar en la línea {line}.");
                }

                inQuotes = true;
            }
            else if (character == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else if (character is '\r' or '\n')
            {
                fields.Add(field.ToString());
                yield return new CsvRecord(recordStartLine, fields.ToArray());
                fields.Clear();
                field.Clear();
                ConsumeLineEnding(reader, character);
                line++;
                recordStartLine = line;
                hasRecordContent = false;
            }
            else
            {
                field.Append(character);
            }
        }

        if (inQuotes)
        {
            throw new FormatException($"Campo entrecomillado sin cierre; comenzó en la línea {recordStartLine}.");
        }

        if (hasRecordContent || fields.Count > 0 || field.Length > 0 || quoteClosed)
        {
            fields.Add(field.ToString());
            yield return new CsvRecord(recordStartLine, fields.ToArray());
        }
    }

    private static void ConsumeLineEnding(TextReader reader, char firstCharacter)
    {
        if (firstCharacter == '\r' && reader.Peek() == '\n')
        {
            reader.Read();
        }
    }
}
