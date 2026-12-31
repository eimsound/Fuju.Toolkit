# Fuju.Charts

Charts for [Fuju](https://github.com/eimsound/Fuju) applications, in the Fluent style: line, column, bar and scatter
charts, segmented bars and sparklines. They are drawn with design tokens in light, dark and high contrast, mirror for
right-to-left languages, and are Native AOT and trim safe.

The charts follow a data-visualisation method by construction:

- **Colour follows the series.** Each series keeps its colour slot (eight, validated for colour-vision deficiency on
  the Fluent surfaces) when others are hidden, added or reordered. There is no ninth colour and no second y-axis.
- **Quiet axes.** Ticks fall on round steps; an axis reads in full under 10,000 and compact (`10K`, `2.5M`) once it
  reaches it. Gridlines and the baseline are hairlines, and category labels thin out rather than collide.
- **Thin marks.** Lines are 2 px with round joins, bars at most 24 px with a 4 px rounded data end, 2 px of surface
  between touching marks, markers ringed by the surface.
- **Reference lines** are dashed, and named with their value at their end.
- **A legend for two or more series**, whose keys mirror the marks; clicking an entry hides or shows its series.
  Lines are also named at their ends where the ends sit apart.
- **Reading values.** A line chart's crosshair snaps to the nearest position and lists every series; bars, blocks and
  points are read one at a time, with targets larger than the marks. With focus, the arrow keys move between positions
  and series, Home and End go to the ends, Escape clears.
- **Accessible.** The chart is a figure that reads as its kind with a summary, and the point under the pointer or
  keyboard as "Series, Category: value". Each point is an element of its own with a name and a value, under its series
  where there are several, and the arrow keys move the reader's focus among them. A series of more than a hundred
  points is read as ranges, which list their points when opened or reached. Every chart offers its values as a table, which its toggle controls and which is the
  chart's details while it shows. Numbers that stand in a column (the axis, the readout, the table) are set in tabular
  figures. In high contrast the series take the system's
  colours, and from the fifth on, where these repeat, bars, blocks and areas have a pattern each, as their legend keys
  do; lines and points are also told apart by a marker shape per series and the names at line ends.

## Installing

```sh
dotnet add package Fuju.Charts --prerelease
```

## Using it

```csharp
using Fuju.Charts;
using static Fuju.Charts.ChartsUI;
using static Fuju.UI;

string[] months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun"];

Node Content() => Column(
    LineChart(() => ChartData.Categories(months,
            new ChartSeries("Revenue", [12000, 15000, 14000, 18000, 21000, 19000]),
            new ChartSeries("Costs", [9000, 9500, 11000, 10500, 12000, 13000])))
        .Area()
        .ReferenceLine("Target", 20000)
        .AccessibleName("Revenue and costs"),

    ColumnChart(ChartData.Categories(["Q1", "Q2", "Q3", "Q4"],
            new ChartSeries("Hardware", [40, 45, 50, 60]),
            new ChartSeries("Software", [30, 35, 32, 40])))
        .Stacked()
        .ValueLabels()
        .AccessibleName("Revenue by product line"),

    SegmentedBar(ChartData.Parts(["Desktop", "Mobile", "Tablet"], [413, 300, 120]), tall: true)
        .AccessibleName("Sessions by device"));
```

The data is read from a function, so a chart follows the state it reads: when the data changes, the marks move to
their new values (at once where the system asks for reduced motion). Give each chart an accessible name.

| Factory | Shows |
| --- | --- |
| `LineChart` | Series over categories, numbers (`ChartData.Numeric`) or time (`ChartData.Time`); `.Area()`, `.Markers()`. |
| `ColumnChart` | Series over categories, grouped or `.Stacked()`. |
| `BarChart` | Series over categories as horizontal bars, for long category names; one series reads its values at the tips. |
| `ScatterChart` | Up to three series of points (`ChartData.Points`). |
| `SegmentedBar` | Up to six parts of a whole (`ChartData.Parts`), thin or tall. |
| `Sparkline` | A trend at the size of text. |
| `DataTable` | A chart's data as a table, standing on its own. |

Modifiers: `.Stacked()`, `.Area()`, `.Markers()`, `.ValueLabels()`, `.EndLabels()`, `.Legend()`, `.TableToggle()`,
`.Format(...)`, `.AxisTitles(x, value)`, `.ReferenceLine(name, value)`. The colours are `ChartTokens`.

## Localisation

The words charts show and read out come in 40 languages and follow the interface language, in charts already on
screen too. The numbers and dates they write follow the region: 12,900 is `12.9K` on an American axis and `1.3万` on a
Chinese one, and a table in Germany reads `2.500,5`. A chart with a format of its own can take the locale to do the same:

```csharp
ColumnChart(sales).Format((value, locale) => value.ToString("N1", locale.Numbers) + " t")
```

To change one of the words, name it `Fuju.Charts.` and its `ChartStrings` property in the application's string table:

```json
{ "Fuju.Charts.Table": "Figures" }
```

To replace all of them, in every language, set `ChartStrings.Current`; `ChartStrings.UseLocale()` goes back to the
translations. `FujuControlLanguages` in the application's project says which languages a trimmed publication keeps. See
[Fuju's localisation guide](https://github.com/eimsound/Fuju/blob/main/docs/guide/localisation.md).

The source, and the other components for Fuju, are in
[eimsound/Fuju.Toolkit](https://github.com/eimsound/Fuju.Toolkit).
