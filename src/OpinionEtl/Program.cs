using OpinionEtl;

EtlOptions options;
try
{
    options = EtlOptions.Parse(args);
}
catch (ArgumentException exception)
{
    Console.Error.WriteLine(exception.Message);
    EtlOptions.PrintHelp();
    return 2;
}

if (options.ShowHelp)
{
    EtlOptions.PrintHelp();
    return 0;
}

try
{
    var progress = new Progress<EtlProgress>(update =>
    {
        if (update.CurrentFile is not null && update.Processed % 500 == 0)
        {
            Console.WriteLine($"{update.Message}: {update.Processed} registros");
        }
    });

    var result = await new EtlRunner().RunAsync(
        new EtlRunOptions(options.InputDirectory, options.RejectedDirectory, options.ConnectionString),
        progress);

    Console.WriteLine("Proceso ETL finalizado.");
    Console.WriteLine($"Lote:       {result.BatchId}");
    Console.WriteLine($"Archivos:   {result.FileCount}");
    Console.WriteLine($"Procesados: {result.Processed}");
    Console.WriteLine($"Insertados: {result.Inserted}");
    Console.WriteLine($"Duplicados: {result.Duplicates}");
    Console.WriteLine($"Rechazados: {result.Rejected}");
    Console.WriteLine($"Detalle:    {result.RejectedFile}");
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Error ETL: {exception.Message}");
    return 1;
}
