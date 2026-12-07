using System.Diagnostics;
using System.IO;
using System.Windows;
using OpinionEtl;

namespace OpinionEtl.Desktop;

public partial class MainWindow : Window
{
    private readonly EtlRunner _runner = new();
    private bool _isDarkMode;
    private bool _statusIsError;

    private static readonly IReadOnlyDictionary<string, string> LightTheme = new Dictionary<string, string>
    {
        ["AppBackgroundBrush"] = "#F4F7FB",
        ["SurfaceBrush"] = "#FFFFFF",
        ["SurfaceBorderBrush"] = "#E2E8F0",
        ["PrimaryTextBrush"] = "#0F172A",
        ["SecondaryTextBrush"] = "#334155",
        ["MutedBrush"] = "#64748B",
        ["InputBackgroundBrush"] = "#FFFFFF",
        ["InputForegroundBrush"] = "#0F172A",
        ["InputBorderBrush"] = "#CBD5E1",
        ["ButtonBackgroundBrush"] = "#FFFFFF",
        ["ButtonForegroundBrush"] = "#0F172A",
        ["AccentBrush"] = "#2563EB",
        ["AccentForegroundBrush"] = "#FFFFFF",
        ["StatusBrush"] = "#334155",
        ["StatusErrorBrush"] = "#B22222",
        ["KpiBlueBackgroundBrush"] = "#EFF6FF",
        ["KpiBlueForegroundBrush"] = "#1D4ED8",
        ["KpiGreenBackgroundBrush"] = "#F0FDF4",
        ["KpiGreenForegroundBrush"] = "#15803D",
        ["KpiAmberBackgroundBrush"] = "#FFFBEB",
        ["KpiAmberForegroundBrush"] = "#B45309",
        ["KpiRedBackgroundBrush"] = "#FEF2F2",
        ["KpiRedForegroundBrush"] = "#B91C1C"
    };

    private static readonly IReadOnlyDictionary<string, string> DarkTheme = new Dictionary<string, string>
    {
        ["AppBackgroundBrush"] = "#0B1220",
        ["SurfaceBrush"] = "#111827",
        ["SurfaceBorderBrush"] = "#334155",
        ["PrimaryTextBrush"] = "#F8FAFC",
        ["SecondaryTextBrush"] = "#CBD5E1",
        ["MutedBrush"] = "#94A3B8",
        ["InputBackgroundBrush"] = "#0F172A",
        ["InputForegroundBrush"] = "#E2E8F0",
        ["InputBorderBrush"] = "#475569",
        ["ButtonBackgroundBrush"] = "#1E293B",
        ["ButtonForegroundBrush"] = "#E2E8F0",
        ["AccentBrush"] = "#3B82F6",
        ["AccentForegroundBrush"] = "#FFFFFF",
        ["StatusBrush"] = "#CBD5E1",
        ["StatusErrorBrush"] = "#FCA5A5",
        ["KpiBlueBackgroundBrush"] = "#172554",
        ["KpiBlueForegroundBrush"] = "#93C5FD",
        ["KpiGreenBackgroundBrush"] = "#052E1B",
        ["KpiGreenForegroundBrush"] = "#86EFAC",
        ["KpiAmberBackgroundBrush"] = "#422006",
        ["KpiAmberForegroundBrush"] = "#FCD34D",
        ["KpiRedBackgroundBrush"] = "#450A0A",
        ["KpiRedForegroundBrush"] = "#FDA4AF"
    };

    public MainWindow()
        : this(null)
    {
    }

    public MainWindow(string? connectionString)
    {
        InitializeComponent();
        ApplyTheme();

        var workspace = FindWorkspaceRoot();
        InputPathTextBox.Text = Path.Combine(workspace, "data");
        RejectedPathTextBox.Text = Path.Combine(workspace, "evidence");
        ConnectionStringTextBox.Text = connectionString ?? EtlRunner.DefaultConnectionString;
    }

    private void ThemeButton_Click(object sender, RoutedEventArgs e)
    {
        _isDarkMode = !_isDarkMode;
        ApplyTheme();
        ThemeButton.Content = _isDarkMode ? "Modo claro" : "Modo oscuro";
    }

    private void DashboardButton_Click(object sender, RoutedEventArgs e)
    {
        var dashboard = new DashboardWindow(ConnectionStringTextBox.Text.Trim());
        System.Windows.Application.Current.MainWindow = dashboard;
        dashboard.Show();
        Close();
    }

    private void BrowseInputButton_Click(object sender, RoutedEventArgs e)
    {
        BrowseForFolder(InputPathTextBox, "Selecciona la carpeta que contiene los archivos CSV.");
    }

    private void BrowseRejectedButton_Click(object sender, RoutedEventArgs e)
    {
        BrowseForFolder(RejectedPathTextBox, "Selecciona dónde guardar el informe de filas rechazadas.");
    }

    private async void TestConnectionButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ConnectionStringTextBox.Text))
        {
            SetStatus("Escribe una cadena de conexión SQL Server.", isError: true);
            return;
        }

        SetBusy(true, "Probando conexión a SQL Server...");
        AppendLog("Probando conexión...");
        var connectionString = ConnectionStringTextBox.Text.Trim();
        try
        {
            var database = await Task.Run(
                () => EtlRunner.TestConnectionAsync(connectionString));
            SetStatus($"Conexión correcta. Base de datos: {database}", isError: false);
            AppendLog($"Conexión correcta: {database}");
        }
        catch (Exception exception)
        {
            SetStatus("No se pudo conectar a SQL Server.", isError: true);
            AppendLog($"Error de conexión: {exception.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void RunButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ConnectionStringTextBox.Text))
        {
            SetStatus("Escribe una cadena de conexión SQL Server.", isError: true);
            return;
        }

        if (!Directory.Exists(InputPathTextBox.Text.Trim()))
        {
            SetStatus("La carpeta de entrada no existe.", isError: true);
            return;
        }

        SetBusy(true, "Iniciando proceso ETL...");
        ResetSummary();
        AppendLog($"Inicio: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

        var progress = new Progress<EtlProgress>(update =>
        {
            SetStatus(update.Message, isError: false);
            if (update.CurrentFile is not null)
            {
                AppendLog($"{update.Message} ({update.Processed} registros)");
            }
        });

        try
        {
            var options = new EtlRunOptions(
                InputPathTextBox.Text.Trim(),
                RejectedPathTextBox.Text.Trim(),
                ConnectionStringTextBox.Text.Trim());
            var result = await Task.Run(() => _runner.RunAsync(options, progress));

            ProcessedCountTextBlock.Text = result.Processed.ToString();
            InsertedCountTextBlock.Text = result.Inserted.ToString();
            DuplicateCountTextBlock.Text = result.Duplicates.ToString();
            RejectedCountTextBlock.Text = result.Rejected.ToString();
            SetStatus("Proceso ETL finalizado correctamente.", isError: false);
            AppendLog($"Lote: {result.BatchId}");
            AppendLog($"Archivos: {result.FileCount} | Procesados: {result.Processed} | Insertados: {result.Inserted}");
            AppendLog($"Duplicados: {result.Duplicates} | Rechazados: {result.Rejected}");
            AppendLog($"Informe: {result.RejectedFile}");
        }
        catch (Exception exception)
        {
            SetStatus("El proceso ETL terminó con un error.", isError: true);
            AppendLog($"Error ETL: {exception.Message}");
            System.Windows.MessageBox.Show(
                this,
                exception.Message,
                "Error en el proceso ETL",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void OpenReportButton_Click(object sender, RoutedEventArgs e)
    {
        var path = RejectedPathTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(path))
        {
            SetStatus("Selecciona una carpeta para los informes.", isError: true);
            return;
        }

        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
        catch (Exception exception)
        {
            SetStatus("No se pudo abrir la carpeta de informes.", isError: true);
            AppendLog($"Error al abrir informes: {exception.Message}");
        }
    }

    private void BrowseForFolder(System.Windows.Controls.TextBox target, string description)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = description,
            ShowNewFolderButton = true,
            SelectedPath = Directory.Exists(target.Text) ? target.Text : string.Empty
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            target.Text = dialog.SelectedPath;
        }
    }

    private void SetBusy(bool isBusy, string? message = null)
    {
        RunButton.IsEnabled = !isBusy;
        TestConnectionButton.IsEnabled = !isBusy;
        BrowseInputButton.IsEnabled = !isBusy;
        BrowseRejectedButton.IsEnabled = !isBusy;
        ConnectionStringTextBox.IsEnabled = !isBusy;
        InputPathTextBox.IsEnabled = !isBusy;
        RejectedPathTextBox.IsEnabled = !isBusy;
        BusyProgressBar.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;

        if (message is not null)
        {
            SetStatus(message, isError: false);
        }
    }

    private void SetStatus(string message, bool isError)
    {
        _statusIsError = isError;
        StatusTextBlock.Text = message;
        StatusTextBlock.Foreground = (System.Windows.Media.Brush)Resources[
            isError ? "StatusErrorBrush" : "StatusBrush"];
    }

    private void ApplyTheme()
    {
        var converter = new System.Windows.Media.BrushConverter();
        var palette = _isDarkMode ? DarkTheme : LightTheme;
        foreach (var color in palette)
        {
            Resources[color.Key] = converter.ConvertFromString(color.Value)!;
        }

        SetStatus(StatusTextBlock.Text, _statusIsError);
    }

    private void AppendLog(string message)
    {
        LogTextBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        LogTextBox.ScrollToEnd();
    }

    private void ResetSummary()
    {
        ProcessedCountTextBlock.Text = "—";
        InsertedCountTextBlock.Text = "—";
        DuplicateCountTextBlock.Text = "—";
        RejectedCountTextBlock.Text = "—";
    }

    private static string FindWorkspaceRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "data"))
                && File.Exists(Path.Combine(directory.FullName, "sql", "01_create_dw.sql")))
            {
                return directory.FullName;
            }
        }

        return Environment.CurrentDirectory;
    }
}
