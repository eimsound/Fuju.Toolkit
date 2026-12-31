namespace Fuju.Charts;

/// <summary>
/// The table view of a chart's data: the same values as the chart, in Fuju's table, so that no value is reachable only
/// through a tooltip. One row per category or x position with a column per series (and per reference line), one row per
/// point of a scatter chart, one row per part of a segmented bar.
/// </summary>
internal static class ChartTable
{
    /// <summary>The table, rebuilt when the data or the language changes.</summary>
    public static Node Build(Func<ChartData?> data, Func<TableOptions> options) =>
        UI.Dynamic(() => data() is { } d ? Table(d, options(), ChartStrings.Current, UiLocale.Current) : null);

    /// <summary>How the table writes its values and names its columns.</summary>
    internal readonly struct TableOptions(Func<double, UiLocale, string> format, IReadOnlyList<ChartReferenceLine> references, string? xTitle, string? yTitle)
    {
        public Func<double, UiLocale, string> Format { get; } = format;

        public IReadOnlyList<ChartReferenceLine> References { get; } = references;

        public string? XTitle { get; } = xTitle;

        public string? YTitle { get; } = yTitle;
    }

    private static Node Table(ChartData data, TableOptions options, ChartStrings strings, UiLocale locale)
    {
        Func<double, string> format = value => options.Format(value, locale);
        List<TableViewColumn<int>> columns = [];
        int rows;
        switch (data.Kind)
        {
            case ChartXKind.Points:
            {
                List<string> names = [], xs = [], ys = [];
                foreach (ChartSeries series in data.Series)
                {
                    for (int i = 0; i < series.Values.Count; i++)
                    {
                        names.Add(series.Name);
                        xs.Add(format(series.X![i]));
                        ys.Add(double.IsNaN(series.Values[i]) ? strings.Missing : format(series.Values[i]));
                    }
                }

                rows = names.Count;
                columns.Add(Column(strings.SeriesHeader, names, numeric: false));
                columns.Add(Column(options.XTitle ?? strings.XHeader, xs, numeric: true));
                columns.Add(Column(options.YTitle ?? strings.YHeader, ys, numeric: true));
                break;
            }

            case ChartXKind.Parts:
            {
                double total = 0;
                foreach (ChartSeries series in data.Series)
                    total += series.Values[0];
                rows = data.Series.Count;
                string[] names = new string[rows], amounts = new string[rows], shares = new string[rows];
                for (int r = 0; r < rows; r++)
                {
                    double v = data.Series[r].Values[0];
                    names[r] = data.Series[r].Name;
                    amounts[r] = format(v);
                    shares[r] = ChartScale.Share(total > 0 ? v / total : 0, strings, locale);
                }

                columns.Add(Column(options.XTitle ?? strings.CategoryHeader, names, numeric: false));
                columns.Add(Column(strings.AmountHeader, amounts, numeric: true));
                columns.Add(Column(strings.ShareHeader, shares, numeric: true));
                break;
            }

            default:
            {
                rows = data.Count;
                string[] positions = new string[rows];
                for (int r = 0; r < rows; r++)
                {
                    positions[r] = data.Kind switch
                    {
                        ChartXKind.Category => data.CategoryNames[r],
                        ChartXKind.Time => ChartScale.TimeLabel(data.X[r], locale),
                        _ => format(data.X[r]),
                    };
                }

                string first = options.XTitle ?? (data.Kind == ChartXKind.Category ? strings.CategoryHeader : strings.XHeader);
                columns.Add(Column(first, positions, numeric: data.Kind == ChartXKind.Numeric));
                foreach (ChartSeries series in data.Series)
                {
                    string[] values = new string[rows];
                    for (int r = 0; r < rows; r++)
                        values[r] = double.IsNaN(series.Values[r]) ? strings.Missing : format(series.Values[r]);
                    columns.Add(Column(series.Name, values, numeric: true));
                }

                foreach (ChartReferenceLine line in options.References)
                {
                    string value = format(line.Value);
                    string[] values = new string[rows];
                    Array.Fill(values, value);
                    columns.Add(Column(line.Name, values, numeric: true));
                }

                break;
            }
        }

        return UI.TableView(() => Enumerable.Range(0, rows), static r => r, [.. columns]);
    }

    private static TableViewColumn<int> Column(string header, IReadOnlyList<string> cells, bool numeric)
    {
        // Numbers in tabular figures, at the end, so that a column of them lines up by place.
        TableViewColumn<int> column = numeric
            ? UI.TableViewColumn(header, (int r) => UI.Text(cells[r]).FontFeatures(Typography.FontFeatures.TabularFigures), UI.Star)
            : UI.TableViewColumn(header, (int r) => UI.Text(cells[r]), UI.Star);
        return numeric ? column.AlignCells(Align.End) : column;
    }
}
