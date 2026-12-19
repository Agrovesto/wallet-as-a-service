namespace Agrovesto.Backend.API.Observability;

public sealed class OpenTelemetryOptions
{
    public const string SectionName = "OpenTelemetry";

    public bool Enabled { get; set; } = true; = true;
    public string Endpoint { get; set; } = string.Empty;
    public bool ConsoleExporter { get; set; }
}
