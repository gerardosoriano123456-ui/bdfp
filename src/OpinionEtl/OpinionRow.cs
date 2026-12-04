namespace OpinionEtl;

internal sealed record OpinionRow(
    string SourceFile,
    long RowNumber,
    string RecordId,
    string SourceCode,
    string SourceName,
    string Channel,
    string SourceType,
    DateTime OpinionDate,
    string ProductSystem,
    string ProductCode,
    string ProductName,
    string Category,
    string? Brand,
    string CustomerSystem,
    string CustomerCode,
    string? CustomerName,
    string? Country,
    string? Region,
    string? City,
    string? CustomerType,
    string EventCode,
    string EventName,
    string EventType,
    DateTime? EventStart,
    DateTime? EventEnd,
    byte? Age,
    string OpinionText,
    decimal? OriginalRating,
    decimal? ScaleMinimum,
    decimal? ScaleMaximum,
    decimal? RatingOnFive,
    string Sentiment,
    string SentimentMethod);

internal sealed record RejectedRow(string SourceFile, long RowNumber, string RecordId, string Reason);

internal sealed class DataValidationException(string message) : Exception(message);
