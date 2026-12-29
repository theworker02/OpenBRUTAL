using System.Globalization;
using System.Text;

namespace OpenBrutal.Core;

public readonly record struct Translation(string Culture, string Key, string Template);

/// <summary>Immutable translations with parent-culture lookup and an invariant fallback.</summary>
public sealed class MessageCatalog
{
    private readonly Dictionary<(string, string), CompositeFormat> _templates = new();

    public MessageCatalog(IEnumerable<Translation> translations)
    {
        ArgumentNullException.ThrowIfNull(translations);
        foreach (var entry in translations)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(entry.Key);
            var culture = CultureInfo.GetCultureInfo(entry.Culture);
            _templates.Add((culture.Name, entry.Key), CompositeFormat.Parse(entry.Template));
        }
    }

    public string Format(CultureInfo culture, string key, params object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        for (var current = culture; ; current = current.Parent)
        {
            if (_templates.TryGetValue((current.Name, key), out var template))
                return string.Format(culture, template, arguments);
            if (current.Name.Length == 0) throw new KeyNotFoundException(key);
        }
    }
}
