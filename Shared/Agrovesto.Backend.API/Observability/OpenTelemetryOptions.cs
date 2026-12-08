namespace Agrovesto.Backend.API.Observability;

public sealed class OpenTelemetryOptions
{
    public const string SectionName = "OpenTelemetry";

    public bool Enabled { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public bool ConsoleExporter { get; set; }
}
