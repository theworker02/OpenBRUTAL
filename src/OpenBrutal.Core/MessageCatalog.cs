using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OpenBrutal.Core;

public readonly record struct Translation(string Culture, string Key, string Template);

/// <summary>Immutable translations with parent-culture lookup and an invariant fallback.</summary>
public sealed class MessageCatalog
{
    private readonly Dictionary<(string, string), CompositeFormat> _templates = new();

    /// <summary>Read a UTF-8 object mapping culture names to message objects. The caller owns the stream.</summary>
    public static MessageCatalog ReadJson(Stream input)
    {
        ArgumentNullException.ThrowIfNull(input);
        using var document = JsonDocument.Parse(input, new JsonDocumentOptions { MaxDepth = 3 });
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("Expected a catalog object.");
        var entries = new List<Translation>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var culture in document.RootElement.EnumerateObject())
        {
            if (!names.Add(culture.Name) || culture.Value.ValueKind != JsonValueKind.Object)
                throw new JsonException($"Expected a unique culture object for '{culture.Name}'.");
            foreach (var item in culture.Value.EnumerateObject())
            {
                if (item.Value.ValueKind != JsonValueKind.String)
                    throw new JsonException($"Expected a string for '{item.Name}'.");
                entries.Add(new(culture.Name, item.Name, item.Value.GetString()!));
            }
        }
        return new MessageCatalog(entries);
    }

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
