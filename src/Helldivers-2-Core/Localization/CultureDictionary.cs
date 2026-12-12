using System.Globalization;

namespace Helldivers.Core.Localization;

/// <summary>
/// Specialized version of <see cref="Dictionary{TKey,TValue}" /> that intelligently maps <see cref="CultureInfo" /> as
/// keys (eg, if "en-UK" does not exist but "en-US" it'll match).
/// </summary>
public class CultureDictionary<T>
{
    private readonly Dictionary<CultureInfo, T> _items;

    /// <summary>Creates a new instance of <see cref="CultureDictionary{T}" />,</summary>
    public CultureDictionary(IEnumerable<KeyValuePair<string, T>> items)
    {
        _items = new Dictionary<CultureInfo, T>();
        foreach (var (language, value) in items)
        {
            // Cached instances, so we don't construct (relatively expensive) CultureInfos on every sync.
            var culture = CultureInfo.GetCultureInfo(language);

            _items.TryAdd(culture, value);
            _items.TryAdd(culture.Parent, value);
        }
    }

    /// <summary>
    /// Attempts to resolve a <typeparamref name="T" /> by it's closest common value or parent.
    /// </summary>
    public T? Get(CultureInfo? cultureInfo = default)
    {
        cultureInfo ??= CultureInfo.CurrentCulture;

        return _items.GetValueOrDefault(cultureInfo)
            ?? _items.GetValueOrDefault(cultureInfo.Parent);
    }
}
