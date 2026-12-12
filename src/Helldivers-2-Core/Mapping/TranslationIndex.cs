namespace Helldivers.Core.Mapping;

/// <summary>
/// Groups per-language lists of items by their identifier in a single pass.
/// </summary>
internal static class TranslationIndex
{
    /// <summary>
    /// Groups the items of every language by <paramref name="keySelector" />.
    /// </summary>
    /// <remarks>
    /// Produces exactly what the (quadratic) "distinct ids, then FirstOrDefault per language" approach produced:
    /// groups appear in order of first occurrence (languages in dictionary order, items in list order), each group
    /// contains the first item per language with that key, and languages are added in dictionary order.
    /// </remarks>
    public static List<Dictionary<string, T>> Group<T, TKey>(
        Dictionary<string, List<T>> perLanguage,
        Func<T, TKey> keySelector
    ) where TKey : notnull
    {
        var groups = new List<Dictionary<string, T>>();
        var positions = new Dictionary<TKey, int>();

        foreach (var (language, items) in perLanguage)
        {
            foreach (var item in items)
            {
                var key = keySelector(item);
                if (positions.TryGetValue(key, out var position) is false)
                {
                    position = groups.Count;
                    positions.Add(key, position);
                    groups.Add(new Dictionary<string, T>(perLanguage.Count));
                }

                groups[position].TryAdd(language, item);
            }
        }

        return groups;
    }
}
