using System.Text;

namespace Fuju.Maps;

/// <summary>
/// The words a map reads to assistive technology.
/// They follow the interface language. An application changes one string by adding <c>Fuju.Maps.</c> and its name to
/// its own <c>FujuStrings</c> table, or all of them by setting <see cref="Current"/>.
/// </summary>
public sealed class MapStrings
{
    private readonly CompositeFormat? _camera;
    private readonly CompositeFormat? _position;

    private static readonly ComponentStrings<MapStrings> s_strings = new(static locale => new MapStrings(locale));
    private readonly ComponentText.Snapshot _text;

    /// <summary>A table of the application's own. The strings its initializer leaves out keep their English wording.</summary>
    public MapStrings()
    {
    }

    private MapStrings(UiLocale locale) => _text = ComponentText.For(locale);

    /// <summary>
    /// The strings in use: the component's translation for the subtree that reads them, following a change of language.
    /// Setting a table replaces them for every language, in what is already open too.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static MapStrings Current
    {
        get => s_strings.Current;
        set => s_strings.Current = value;
    }

    /// <summary>Goes back to the component's translations after a table was set.</summary>
    public static void UseLocale() => s_strings.UseLocale();

    internal static MapStrings At(Node node) => s_strings.At(node);

    /// <summary>
    /// What the map announces when its camera settles, with the zoom level as <c>{0}</c> and the centre as <c>{1}</c>
    /// (<c>"Zoom {0}, {1}"</c>).
    /// </summary>
    public string Camera
    {
        get => _camera?.Format ?? _text.Camera("{0}", "{1}");
        init => _camera = CompositeFormat.Parse(value);
    }

    /// <summary>
    /// A position, with the latitude's degrees as <c>{0}</c>, its hemisphere as <c>{1}</c>, the longitude's degrees as
    /// <c>{2}</c> and its hemisphere as <c>{3}</c> (<c>"{0}° {1}, {2}° {3}"</c>).
    /// </summary>
    public string Position
    {
        get => _position?.Format ?? _text.Position("{0}", "{1}", "{2}", "{3}");
        init => _position = CompositeFormat.Parse(value);
    }

    /// <summary>North (<c>"N"</c>).</summary>
    public string North { get => field ?? _text.North; init; }

    /// <summary>South (<c>"S"</c>).</summary>
    public string South { get => field ?? _text.South; init; }

    /// <summary>East (<c>"E"</c>).</summary>
    public string East { get => field ?? _text.East; init; }

    /// <summary>West (<c>"W"</c>).</summary>
    public string West { get => field ?? _text.West; init; }

    /// <summary>The name of the action that zooms in (<c>"Zoom in"</c>).</summary>
    public string ZoomIn { get => field ?? _text.ZoomIn; init; }

    /// <summary>The name of the action that zooms out (<c>"Zoom out"</c>).</summary>
    public string ZoomOut { get => field ?? _text.ZoomOut; init; }

    /// <summary>The name of the action that turns north up again (<c>"Reset bearing"</c>).</summary>
    public string ResetBearing { get => field ?? _text.ResetBearing; init; }

    /// <summary>What a marker the application gives no name is called (<c>"Map marker"</c>).</summary>
    public string Marker { get => field ?? _text.Marker; init; }

    /// <summary>Writes a position, to two decimals, with the separators and digits of the region where this code runs.</summary>
    public string FormatPosition(LngLat position) => FormatPosition(position, UiLocale.Current);

    /// <summary>Writes a camera as it is announced, with the separators and digits of the region where this code runs.</summary>
    public string FormatCamera(MapCamera camera) => FormatCamera(camera, UiLocale.Current);

    private string FormatPosition(LngLat position, UiLocale locale)
    {
        double lat = position.Latitude, lng = position.Longitude;
        (string latitude, string longitude) = (locale.FormatNumber(Math.Abs(lat), "0.##"), locale.FormatNumber(Math.Abs(lng), "0.##"));
        (string northSouth, string eastWest) = (lat >= 0 ? North : South, lng >= 0 ? East : West);
        return _position is { } format
            ? string.Format(null, format, latitude, northSouth, longitude, eastWest)
            : _text.Position(latitude, northSouth, longitude, eastWest);
    }

    internal string FormatCamera(MapCamera camera, UiLocale locale)
    {
        (string zoom, string centre) = (locale.FormatNumber(camera.Zoom, "0.#"), FormatPosition(camera.Center, locale));
        return _camera is { } format ? string.Format(null, format, zoom, centre) : _text.Camera(zoom, centre);
    }
}
