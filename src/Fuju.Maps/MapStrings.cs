using System.Globalization;
using System.Text;

namespace Fuju.Maps;

/// <summary>
/// The words a map reads to assistive technology. Replace <see cref="Current"/> with an instance that sets the strings to
/// translate; the others keep their English wording.
/// </summary>
public sealed class MapStrings
{
    private readonly CompositeFormat _camera = CompositeFormat.Parse("Zoom {0}, {1}");
    private readonly CompositeFormat _position = CompositeFormat.Parse("{0}° {1}, {2}° {3}");

    /// <summary>The strings in use.</summary>
    public static MapStrings Current { get; set; } = new();

    /// <summary>
    /// What the map announces when its camera settles, with the zoom level as <c>{0}</c> and the centre as <c>{1}</c>
    /// (<c>"Zoom {0}, {1}"</c>).
    /// </summary>
    public string Camera
    {
        get => _camera.Format;
        init => _camera = CompositeFormat.Parse(value);
    }

    /// <summary>
    /// A position, with the latitude's degrees as <c>{0}</c>, its hemisphere as <c>{1}</c>, the longitude's degrees as
    /// <c>{2}</c> and its hemisphere as <c>{3}</c> (<c>"{0}° {1}, {2}° {3}"</c>).
    /// </summary>
    public string Position
    {
        get => _position.Format;
        init => _position = CompositeFormat.Parse(value);
    }

    /// <summary>North (<c>"N"</c>).</summary>
    public string North { get; init; } = "N";

    /// <summary>South (<c>"S"</c>).</summary>
    public string South { get; init; } = "S";

    /// <summary>East (<c>"E"</c>).</summary>
    public string East { get; init; } = "E";

    /// <summary>West (<c>"W"</c>).</summary>
    public string West { get; init; } = "W";

    /// <summary>The name of the action that zooms in (<c>"Zoom in"</c>).</summary>
    public string ZoomIn { get; init; } = "Zoom in";

    /// <summary>The name of the action that zooms out (<c>"Zoom out"</c>).</summary>
    public string ZoomOut { get; init; } = "Zoom out";

    /// <summary>The name of the action that turns north up again (<c>"Reset bearing"</c>).</summary>
    public string ResetBearing { get; init; } = "Reset bearing";

    /// <summary>Writes a position, to two decimals.</summary>
    public string FormatPosition(LngLat position)
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        double lat = position.Latitude, lng = position.Longitude;
        return string.Format(culture, _position,
            Math.Abs(lat).ToString("0.##", culture), lat >= 0 ? North : South,
            Math.Abs(lng).ToString("0.##", culture), lng >= 0 ? East : West);
    }

    /// <summary>Writes a camera as it is announced.</summary>
    public string FormatCamera(MapCamera camera)
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        return string.Format(culture, _camera, camera.Zoom.ToString("0.#", culture), FormatPosition(camera.Center));
    }
}
