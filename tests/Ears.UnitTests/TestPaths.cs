namespace Ears.UnitTests;

internal static class TestPaths
{
    public static string Root { get; } = Find();
    public static string Invoices => Path.Combine(Root, "samples", "invoices");
    public static string GroundTruth => Path.Combine(Root, "samples", "ground-truth");
    public static string Companies => Path.Combine(Root, "config", "companies.json");
    public static string RecordedContentUnderstanding => Path.Combine(Root, "samples", "engine-output", "content-understanding");

    private static string Find()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "samples"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("samples folder not found");
    }
}
