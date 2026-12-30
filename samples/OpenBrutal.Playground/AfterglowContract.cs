internal static class AfterglowContract
{
    public static bool HasOptics(string source)
    {
        string? first=new StringReader(source.TrimStart()).ReadLine()?.TrimEnd();
        // Recognize the original unversioned optical sample as well as the explicit contract.
        if (first=="# Velocity targets, ring target angle and indirect gain") return true;
        if (first?.StartsWith("# afterglow-v",StringComparison.Ordinal)!=true) return false;
        return first switch
        {
            "# afterglow-v1" => false,
            "# afterglow-v2" => true,
            _ => throw new FormatException($"Unsupported Afterglow contract '{first}'.")
        };
    }
}
