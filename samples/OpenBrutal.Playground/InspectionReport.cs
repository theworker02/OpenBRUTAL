using System.Text.Json;
using OpenBrutal.Scripting;

internal sealed class InspectionReport
{
    private readonly List<ScriptPause> _hits = [];
    private int _remaining = 100000;
    public int Count => _hits.Count;

    public void Add(ScriptPause pause)
    {
        _remaining -= pause.Variables.Values.Sum(values => values.Length);
        if (Count >= 2000 || _remaining < 0)
            throw new InvalidOperationException("Report exceeds 2,000 hits or 100,000 values. Reduce the step count.");
        _hits.Add(pause);
    }

    public void Write(string path, string name, string source)
    {
        if (Count == 0) throw new InvalidOperationException("No breakpoint hits. Choose a line reached by the script.");
        using var template = new StreamReader(typeof(InspectionReport).Assembly.GetManifestResourceStream("inspect.html")!);
        // Default JSON escaping keeps source text and filenames inside the inert data element.
        string json = JsonSerializer.Serialize(new { name, source, hits = _hits });
        string html = template.ReadToEnd().Replace("<!--DATA-->", json, StringComparison.Ordinal);
        using var file = File.Open(path, FileMode.CreateNew, FileAccess.Write);
        using var writer = new StreamWriter(file);
        writer.Write(html);
    }
}
