using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Brutal.Localization;

public delegate bool LocalizedStringProvider(LString key,[NotNullWhen(true)] out string? text);

public static class LStrings
{
    private static LocalizedStringProvider? provider;
    public static LString Create(string id,string fallback) => new(id,fallback);
    public static void SetLocalizedStringProvider(LocalizedStringProvider? value) => Volatile.Write(ref provider,value);
    internal static string Resolve(LString key,string fallback)
    {
        var current=Volatile.Read(ref provider);
        return current!=null && current(key,out var text) ? text : fallback;
    }
}

public sealed class LString
{
    private static readonly Regex Slot=new(@"[{]([a-zA-Z_][a-zA-Z0-9_]*)[}]",RegexOptions.NonBacktracking);
    private readonly Dictionary<string,int> indices=new(StringComparer.Ordinal);
    private readonly string fallback;
    public string Id { get; }

    internal LString(string id,string fallback)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(fallback);
        Id=id;
        this.fallback=fallback;
        foreach (Match match in Slot.Matches(fallback))
            indices.TryAdd(match.Groups[1].Value,indices.Count);
    }

    public string Format(params object?[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Length!=indices.Count) throw new ArgumentException("Incorrect placeholder count.",nameof(values));
        return Slot.Replace(LStrings.Resolve(this,fallback),match=>
        {
            string name=match.Groups[1].Value;
            if (!indices.TryGetValue(name,out int i)) throw new FormatException($"Unknown placeholder '{name}'.");
            return values[i]?.ToString() ?? "";
        });
    }
}
