// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using System.Text.Json;
using System.Text;

namespace GoldEngine.Accounting;

/// <summary>Strict UTF-8 JSON Lines persistence for simulated closed trades.</summary>
public static class JsonlTradeStore
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.General);

    public static void WriteAll(string path, IEnumerable<SimulatedTrade> trades)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(trades);

        var validated = trades.ToArray();
        foreach (var trade in validated)
        {
            ArgumentNullException.ThrowIfNull(trade);
            trade.Validate();
        }

        File.WriteAllLines(path, validated.Select(SerializeLine), new System.Text.UTF8Encoding(false));
    }

    /// <summary>Appends one validated trade as a UTF-8 JSON Lines record.</summary>
    public static void Append(string path, SimulatedTrade trade)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var line = SerializeLine(trade);
        var bytes = Encoding.UTF8.GetBytes(line + "\n");

        using var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        var length = stream.Length;
        if (length > 0)
        {
            stream.Position = length - 1;
            if (stream.ReadByte() != '\n')
            {
                stream.Position = length;
                stream.WriteByte((byte)'\n');
            }
        }

        stream.Position = stream.Length;
        stream.Write(bytes);
        stream.Flush();
    }

    public static IReadOnlyList<SimulatedTrade> ReadAll(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var results = new List<SimulatedTrade>();
        var lineNumber = 0;
        foreach (var line in File.ReadLines(path))
        {
            lineNumber++;
            if (string.IsNullOrWhiteSpace(line))
                throw new FormatException($"Malformed JSONL at line {lineNumber}: blank lines are not allowed.");

            SimulatedTrade trade;
            try
            {
                trade = JsonSerializer.Deserialize<SimulatedTrade>(line, Options)
                    ?? throw new JsonException("JSON value was null.");
                trade.Validate();
            }
            catch (Exception exception) when (exception is JsonException or ArgumentException)
            {
                throw new FormatException($"Malformed trade JSONL at line {lineNumber}: {exception.Message}", exception);
            }

            results.Add(trade);
        }

        return results;
    }

    public static string SerializeLine(SimulatedTrade trade)
    {
        ArgumentNullException.ThrowIfNull(trade);
        trade.Validate();
        return JsonSerializer.Serialize(trade, Options);
    }
}
