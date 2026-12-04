namespace OpinionEtl;

internal sealed record EtlOptions(
    string InputDirectory,
    string RejectedDirectory,
    string ConnectionString,
    bool ShowHelp)
{
    public static EtlOptions Parse(string[] args)
    {
        var inputDirectory = Path.Combine(Environment.CurrentDirectory, "data");
        var rejectedDirectory = Path.Combine(Environment.CurrentDirectory, "evidence");
        var showHelp = false;

        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--help":
                case "-h":
                    showHelp = true;
                    break;
                case "--input":
                    inputDirectory = ReadValue(args, ref index, "--input");
                    break;
                case "--rejected":
                    rejectedDirectory = ReadValue(args, ref index, "--rejected");
                    break;
                default:
                    throw new ArgumentException($"Opción no reconocida: {args[index]}");
            }
        }

        return new EtlOptions(
            Path.GetFullPath(inputDirectory),
            Path.GetFullPath(rejectedDirectory),
            EtlRunner.DefaultConnectionString,
            showHelp);
    }

    public static void PrintHelp()
    {
        Console.WriteLine("OpinionEtl [--input <carpeta-csv>] [--rejected <carpeta-salida>]");
        Console.WriteLine("Conexión SQL Server: variable de entorno BDFP_SQLSERVER_CONNECTION.");
    }

    private static string ReadValue(string[] args, ref int index, string option)
    {
        if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException($"Falta el valor para {option}.");
        }

        return args[++index];
    }
}
