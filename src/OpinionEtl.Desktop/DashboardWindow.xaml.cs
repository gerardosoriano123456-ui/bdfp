using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Data.SqlClient;
using OpinionEtl;
using MediaBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfColorConverter = System.Windows.Media.ColorConverter;
using WpfPoint = System.Windows.Point;
using WpfProgressBar = System.Windows.Controls.ProgressBar;

namespace OpinionEtl.Desktop;

public partial class DashboardWindow : Window
{
    private static readonly CultureInfo SpanishCulture = CultureInfo.GetCultureInfo("es-DO");
    private readonly string _connectionString;
    private readonly CancellationTokenSource _windowLifetime = new();
    private IReadOnlyList<OpinionDashboardMonth> _monthlyOpinions = Array.Empty<OpinionDashboardMonth>();
    private bool _isLoading;

    public DashboardWindow(string connectionString)
    {
        InitializeComponent();
        _connectionString = connectionString;
    }

    private async void DashboardWindow_Loaded(object sender, RoutedEventArgs e)
    {
        await LoadDashboardAsync();
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        await LoadDashboardAsync();
    }

    private void ReturnButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void DashboardWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _windowLifetime.Cancel();
        var mainWindow = new MainWindow(_connectionString);
        System.Windows.Application.Current.MainWindow = mainWindow;
        mainWindow.Show();
    }

    private void DashboardWindow_Closed(object? sender, EventArgs e)
    {
        _windowLifetime.Dispose();
    }

    private void MonthlyChart_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        DrawMonthlyChart();
    }

    private async Task LoadDashboardAsync()
    {
        if (_isLoading)
        {
            return;
        }

        _isLoading = true;
        RefreshButton.IsEnabled = false;
        StatusTextBlock.Foreground = WpfBrushes.SlateGray;
        StatusTextBlock.Text = "Consultando indicadores en SQL Server...";
        UpdatedAtTextBlock.Text = string.Empty;
        ClearDashboard();

        try
        {
            var data = await new OpinionDashboardReader().LoadAsync(_connectionString, _windowLifetime.Token);
            DisplayDashboard(data);
            StatusTextBlock.Text = data.Summary.TotalOpinions == 0
                ? "Consulta completada. El Data Warehouse todavía no contiene opiniones."
                : "Datos consultados directamente de dbo.fact_opinion.";
            UpdatedAtTextBlock.Text = $"Actualizado {DateTime.Now.ToString("g", SpanishCulture)}";
        }
        catch (SqlException exception)
        {
            ShowLoadError(exception.Message);
        }
        catch (ArgumentException exception)
        {
            ShowLoadError(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            ShowLoadError(exception.Message);
        }
        catch (OperationCanceledException) when (_windowLifetime.IsCancellationRequested)
        {
        }
        finally
        {
            _isLoading = false;
            if (!_windowLifetime.IsCancellationRequested)
            {
                RefreshButton.IsEnabled = true;
            }
        }
    }

    private void DisplayDashboard(OpinionDashboardData data)
    {
        var summary = data.Summary;
        TotalOpinionsValue.Text = FormatCount(summary.TotalOpinions);
        PositiveOpinionsValue.Text = FormatCount(summary.PositiveOpinions);
        NegativeOpinionsValue.Text = FormatCount(summary.NegativeOpinions);
        NeutralOpinionsValue.Text = FormatCount(summary.NeutralOpinions);
        SatisfactionValue.Text = summary.SatisfactionPercent is decimal satisfaction
            ? $"{satisfaction.ToString("0.0", SpanishCulture)}%"
            : "—";
        AverageRatingValue.Text = summary.AverageRating is decimal average
            ? average.ToString("0.00", SpanishCulture)
            : "—";

        DisplaySources(data.Sources);
        DisplaySentiments(data.Sentiments);
        _monthlyOpinions = data.MonthlyOpinions;
        DrawMonthlyChart();
    }

    private void DisplaySources(IReadOnlyList<OpinionDashboardSource> sources)
    {
        SourcesChartPanel.Children.Clear();
        if (sources.Count == 0)
        {
            SourcesChartPanel.Children.Add(CreateEmptyChartMessage("No hay fuentes registradas."));
            return;
        }

        var maxCount = Math.Max(1L, sources.Max(source => source.OpinionCount));
        foreach (var source in sources)
        {
            var row = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            var labelRow = new Grid();
            labelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            labelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var label = new TextBlock
            {
                Text = $"{source.Name}  ·  {source.Channel}",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("#334155"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = $"{source.Name} ({source.SourceCode}) · {source.Channel}"
            };
            var count = new TextBlock
            {
                Text = FormatCount(source.OpinionCount),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("#0F172A"),
                Margin = new Thickness(12, 0, 0, 0)
            };
            Grid.SetColumn(count, 1);
            labelRow.Children.Add(label);
            labelRow.Children.Add(count);
            row.Children.Add(labelRow);
            row.Children.Add(new WpfProgressBar
            {
                Style = (Style)FindResource("ProgressStyle"),
                Value = 100d * source.OpinionCount / maxCount,
                Foreground = Brush("#3B82F6"),
                Margin = new Thickness(0, 5, 0, 0)
            });
            SourcesChartPanel.Children.Add(row);
        }
    }

    private void DisplaySentiments(IReadOnlyList<OpinionDashboardSentiment> sentiments)
    {
        SentimentsChartPanel.Children.Clear();
        if (sentiments.Count == 0)
        {
            SentimentsChartPanel.Children.Add(CreateEmptyChartMessage("No hay sentimientos registrados."));
            return;
        }

        foreach (var sentiment in sentiments)
        {
            var row = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            var labelRow = new Grid();
            labelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            labelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var label = new TextBlock
            {
                Text = sentiment.Name.Replace('_', ' '),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("#334155")
            };
            var percentage = new TextBlock
            {
                Text = sentiment.Percent is decimal value
                    ? $"{FormatCount(sentiment.OpinionCount)}  ·  {value.ToString("0.0", SpanishCulture)}%"
                    : $"{FormatCount(sentiment.OpinionCount)}  ·  —",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("#0F172A"),
                Margin = new Thickness(12, 0, 0, 0)
            };
            Grid.SetColumn(percentage, 1);
            labelRow.Children.Add(label);
            labelRow.Children.Add(percentage);
            row.Children.Add(labelRow);
            row.Children.Add(new WpfProgressBar
            {
                Style = (Style)FindResource("ProgressStyle"),
                Value = Math.Clamp((double)(sentiment.Percent ?? 0m), 0d, 100d),
                Foreground = SentimentBrush(sentiment.Name),
                Margin = new Thickness(0, 5, 0, 0)
            });
            SentimentsChartPanel.Children.Add(row);
        }
    }

    private void DrawMonthlyChart()
    {
        MonthlyChart.Children.Clear();
        if (!IsLoaded || MonthlyChart.ActualWidth <= 0 || _monthlyOpinions.Count == 0)
        {
            if (IsLoaded && _monthlyOpinions.Count == 0)
            {
                AddCanvasText("No hay datos temporales disponibles.", 16, 18, Brush("#64748B"));
            }

            return;
        }

        const double left = 44;
        const double right = 18;
        const double top = 14;
        const double bottom = 36;
        var plotWidth = Math.Max(1, MonthlyChart.ActualWidth - left - right);
        var plotHeight = Math.Max(1, MonthlyChart.ActualHeight - top - bottom);
        var maxCount = Math.Max(1L, _monthlyOpinions.Max(item => item.OpinionCount));

        for (var index = 0; index <= 4; index++)
        {
            var fraction = index / 4d;
            var y = top + plotHeight * fraction;
            MonthlyChart.Children.Add(new Line
            {
                X1 = left,
                X2 = MonthlyChart.ActualWidth - right,
                Y1 = y,
                Y2 = y,
                Stroke = Brush("#E2E8F0"),
                StrokeThickness = 1
            });
            AddCanvasText(
                FormatCount((long)Math.Round(maxCount * (1 - fraction))),
                0,
                y - 8,
                Brush("#64748B"),
                38);
        }

        var points = new PointCollection();
        for (var index = 0; index < _monthlyOpinions.Count; index++)
        {
            var x = _monthlyOpinions.Count == 1
                ? left + plotWidth / 2
                : left + plotWidth * index / (_monthlyOpinions.Count - 1);
            var y = top + plotHeight * (1 - (double)_monthlyOpinions[index].OpinionCount / maxCount);
            points.Add(new WpfPoint(x, y));
        }

        if (points.Count > 1)
        {
            MonthlyChart.Children.Add(new Polyline
            {
                Points = points,
                Stroke = Brush("#2563EB"),
                StrokeThickness = 3,
                StrokeLineJoin = PenLineJoin.Round
            });
        }

        for (var index = 0; index < points.Count; index++)
        {
            var point = points[index];
            var dot = new Ellipse
            {
                Width = 9,
                Height = 9,
                Fill = Brush("#2563EB"),
                Stroke = WpfBrushes.White,
                StrokeThickness = 2,
                ToolTip = $"{_monthlyOpinions[index].Month.ToString("MMMM yyyy", SpanishCulture)}: {FormatCount(_monthlyOpinions[index].OpinionCount)} opiniones"
            };
            Canvas.SetLeft(dot, point.X - dot.Width / 2);
            Canvas.SetTop(dot, point.Y - dot.Height / 2);
            MonthlyChart.Children.Add(dot);
        }

        foreach (var index in GetLabelIndexes(points.Count))
        {
            var month = _monthlyOpinions[index].Month.ToString("MMM yy", SpanishCulture);
            var label = new TextBlock
            {
                Text = month,
                FontSize = 10,
                Foreground = Brush("#64748B"),
                TextAlignment = TextAlignment.Center,
                Width = 52
            };
            Canvas.SetLeft(label, Math.Clamp(points[index].X - label.Width / 2, left - 12, MonthlyChart.ActualWidth - right - label.Width / 2));
            Canvas.SetTop(label, top + plotHeight + 10);
            MonthlyChart.Children.Add(label);
        }
    }

    private IEnumerable<int> GetLabelIndexes(int pointCount)
    {
        if (pointCount <= 6)
        {
            return Enumerable.Range(0, pointCount);
        }

        var indexes = new SortedSet<int> { 0, pointCount - 1 };
        for (var index = 1; index < 5; index++)
        {
            indexes.Add((int)Math.Round((pointCount - 1) * index / 5d));
        }

        return indexes;
    }

    private void AddCanvasText(string text, double x, double y, MediaBrush foreground, double? width = null)
    {
        var label = new TextBlock
        {
            Text = text,
            FontSize = 10,
            Foreground = foreground,
            TextAlignment = TextAlignment.Right,
            Width = width ?? 42,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Canvas.SetLeft(label, x);
        Canvas.SetTop(label, y);
        MonthlyChart.Children.Add(label);
    }

    private static TextBlock CreateEmptyChartMessage(string message)
    {
        return new TextBlock
        {
            Text = message,
            FontSize = 12,
            Foreground = Brush("#64748B"),
            Margin = new Thickness(0, 4, 0, 0)
        };
    }

    private void ClearDashboard()
    {
        TotalOpinionsValue.Text = "—";
        PositiveOpinionsValue.Text = "—";
        NegativeOpinionsValue.Text = "—";
        NeutralOpinionsValue.Text = "—";
        SatisfactionValue.Text = "—";
        AverageRatingValue.Text = "—";
        SourcesChartPanel.Children.Clear();
        SentimentsChartPanel.Children.Clear();
        _monthlyOpinions = Array.Empty<OpinionDashboardMonth>();
        DrawMonthlyChart();
    }

    private void ShowLoadError(string message)
    {
        StatusTextBlock.Foreground = Brush("#B91C1C");
        StatusTextBlock.Text = $"No se pudo cargar el dashboard: {message}";
        UpdatedAtTextBlock.Text = string.Empty;
    }

    private static string FormatCount(long count) => count.ToString("N0", SpanishCulture);

    private static MediaBrush SentimentBrush(string sentiment) => sentiment switch
    {
        "POSITIVO" => Brush("#16A34A"),
        "NEGATIVO" => Brush("#DC2626"),
        "NEUTRO" => Brush("#D97706"),
        _ => Brush("#64748B")
    };

    private static SolidColorBrush Brush(string color) =>
        new((WpfColor)WpfColorConverter.ConvertFromString(color));
}
