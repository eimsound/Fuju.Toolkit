using System.Runtime.CompilerServices;

namespace Fuju;

/// <summary>
/// A component's strings: its own translation into the language of the subtree that reads them, until the application
/// sets a table of its own. Compiled into each component that has a Strings directory.
/// </summary>
internal sealed class ComponentStrings<T>(Func<UiLocale, T> translate)
    where T : class, new() // What ConditionalWeakTable's annotation asks of its values under trimming.
{
    private readonly Signal<T?> _custom = new(null);

    // One table per resolved locale, so that reading the strings again gives the same instance and allocates nothing.
    private readonly ConditionalWeakTable<UiLocale, T> _translated = [];

    /// <summary>The strings where this code runs; tracked in a binding or a semantic description.</summary>
    public T Current
    {
        get => _custom.Value ?? _translated.GetValue(UiLocale.Current, Translate);
        set => _custom.Value = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>The strings of a node, for code that runs outside a binding.</summary>
    public T At(Node node) => _custom.Value ?? _translated.GetValue(node.CurrentLocale, Translate);

    /// <summary>Goes back to the component's translations.</summary>
    public void UseLocale() => _custom.Value = null;

    private T Translate(UiLocale locale) => translate(locale);
}

/// <summary>A component's strings and the locale it writes numbers and dates for, which its text is made again from.</summary>
internal readonly struct Wording<T>(T strings, UiLocale locale)
    where T : class
{
    public readonly T Strings = strings;
    public readonly UiLocale Locale = locale;
}

/// <summary>The locale of a node, and numbers as its region writes them.</summary>
internal static class ComponentLocale
{
    extension(Node node)
    {
        /// <summary>The node's locale, or, before it is mounted, that of the scope that makes it.</summary>
        public UiLocale CurrentLocale => node.IsMounted ? UiLocale.At(node) : UiLocale.Current;
    }

    /// <summary>A number with the region's separators and digits.</summary>
    public static string Number(this UiLocale locale, double value, string format) =>
        locale.Dates.LocalizeDigits(value.ToString(format, locale.Numbers));
}
