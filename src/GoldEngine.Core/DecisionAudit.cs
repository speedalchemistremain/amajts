using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldEngine.Core;

/// <summary>
/// Immutable audit representation of a completed strategy decision.
/// InputsJson contains serialized decision inputs, not credentials or secrets.
/// </summary>
public sealed record DecisionAuditRecord(
    DateTimeOffset TimestampUtc,
    string Operation,
    string InputsJson,
    IReadOnlyList<string> RuleIds,
    string ReasonCode,
    DecisionStatus Status,
    string ConfigurationVersion);

public interface IDecisionAuditLog
{
    void Append(DecisionAuditRecord record);
}

internal static class DecisionAuditValidation
{
    public static void Validate(DecisionAuditRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        if (record.TimestampUtc.Offset != TimeSpan.Zero)
            throw new ArgumentException("Audit timestamps must be UTC.", nameof(record));
        if (string.IsNullOrWhiteSpace(record.Operation))
            throw new ArgumentException("Audit operation is required.", nameof(record));
        if (string.IsNullOrWhiteSpace(record.InputsJson))
            throw new ArgumentException("Serialized inputs are required.", nameof(record));
        if (record.RuleIds is null || record.RuleIds.Count == 0)
            throw new ArgumentException("At least one rule or gate identifier is required.", nameof(record));
        if (string.IsNullOrWhiteSpace(record.ReasonCode))
            throw new ArgumentException("Decision reason code is required.", nameof(record));
        if (string.IsNullOrWhiteSpace(record.ConfigurationVersion))
            throw new ArgumentException("Configuration version is required.", nameof(record));
    }
}

/// <summary>
/// Thread-safe in-memory audit sink for tests and short-lived research sessions.
/// </summary>
public sealed class InMemoryDecisionAuditLog : IDecisionAuditLog
{
    private readonly ConcurrentQueue<DecisionAuditRecord> _records = new();

    public IReadOnlyList<DecisionAuditRecord> Records => _records.ToArray();

    public void Append(DecisionAuditRecord record)
    {
        DecisionAuditValidation.Validate(record);
        _records.Enqueue(record with
        {
            RuleIds = Array.AsReadOnly(record.RuleIds.ToArray())
        });
    }
}

/// <summary>
/// Append-only JSON Lines audit sink. Each decision is serialized as one UTF-8
/// JSON record and flushed to disk before Append returns. A write failure throws,
/// so the strategy service cannot return an unaudited decision.
/// </summary>
public sealed class JsonLinesDecisionAuditLog : IDecisionAuditLog
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly ConcurrentDictionary<string, object> PathLocks = new(StringComparer.Ordinal);

    private readonly string _fullPath;
    private readonly object _pathLock;

    public JsonLinesDecisionAuditLog(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _fullPath = Path.GetFullPath(path);
        _pathLock = PathLocks.GetOrAdd(_fullPath, static _ => new object());
    }

    public void Append(DecisionAuditRecord record)
    {
        DecisionAuditValidation.Validate(record);

        var directory = Path.GetDirectoryName(_fullPath)
            ?? throw new InvalidOperationException("Audit file directory could not be resolved.");

        lock (_pathLock)
        {
            Directory.CreateDirectory(directory);

            using var stream = new FileStream(
                _fullPath, FileMode.Append, FileAccess.Write, FileShare.Read);
            using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            writer.WriteLine(JsonSerializer.Serialize(record, JsonOptions));
            writer.Flush();
            stream.Flush(flushToDisk: true);
        }
    }
}
