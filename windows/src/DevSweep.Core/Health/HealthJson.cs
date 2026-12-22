using System.Text.Json;
using System.Text.Json.Serialization;
using DevSweep.Core.Health.Ports;
using DevSweep.Core.Health.Runtimes;
using DevSweep.Core.Health.Security;

namespace DevSweep.Core.Health;

/// <summary>
/// The JSON the Health commands print (<c>devsweep runtimes</c>, <c>security</c>, <c>ports</c> with <c>--json</c>), kept in
/// Core so tests can check its shape.
/// </summary>
public static class HealthJson
{
    public static string Versions(VersionsResult result) => JsonSerializer.Serialize(result, HealthCommandJsonContext.Default.VersionsResult);

    /// <summary>The secrets (<c>findings</c>) and Windows' protections (<c>protections</c>).</summary>
    public static string Security(SecurityResult result) => JsonSerializer.Serialize(result, HealthCommandJsonContext.Default.SecurityResult);

    /// <summary>Listeners without their full command lines, which can hold passwords and tokens (as the Mac's <c>ports --json</c>).</summary>
    public static string Ports(PortsResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return JsonSerializer.Serialize(result with { Ports = [.. result.Ports.Select(p => p with { CommandLine = null })] }, HealthCommandJsonContext.Default.PortsResult);
    }

    public static string Stop(StopResult result) => JsonSerializer.Serialize(result, HealthCommandJsonContext.Default.StopResult);
}

/// <summary>Source-generated JSON for the Health commands (AOT and trim safe).</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(VersionsResult))]
[JsonSerializable(typeof(SecurityResult))]
[JsonSerializable(typeof(PortsResult))]
[JsonSerializable(typeof(StopResult))]
public sealed partial class HealthCommandJsonContext : JsonSerializerContext;
