// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using System.Globalization;

namespace GoldEngine.Tools.TickExport;

/// <summary>Validated command-line settings. There is deliberately no credential option.</summary>
public sealed record TickExportOptions(
    string Symbol,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    string OutputPath,
    string PythonExecutable,
    string WorkerScriptPath,
    string? TerminalPath,
    int TickChunkMinutes,
    bool Overwrite,
    string? SpecOutputPath = null);

public static class TickExportArguments
{
    public const string Usage = """
        Usage: GoldEngine.Tools.TickExport --symbol <name> --from <utc> --to <utc> --out <file.csv>
                 [--python <exe>] [--worker <mt5_readonly_worker.py>] [--terminal <terminal64.exe>]
                 [--chunk-minutes <1-1440>] [--spec-out <spec.json>] [--overwrite]

          Downloads recorded Bid/Ask ticks in [from, to) from an MT5 terminal that is
          already running and logged in, and writes them as time,bid,ask CSV.
          Times are ISO-8601 with an explicit offset, e.g. 2026-01-05T00:00:00Z.
          --spec-out also saves the symbol metadata the terminal reports (contract size,
          tick size/value, volume grid, stops level, account currency) as JSON for the
          backtest console; it holds no account data.
          No file is written when the terminal returns no ticks (exit code 3).
          Read-only: no orders, no credentials.
        """;

    public const int MaxChunkMinutes = 1440;

    private const string DefaultPython = "python";
    private const int DefaultChunkMinutes = 60;
    private const string OptionPrefix = "--";
    private const string OverwriteFlag = "--overwrite";
    private static readonly string DefaultWorker = Path.Combine("tools", "mt5-readonly", "mt5_readonly_worker.py");

    private static readonly string[] IsoFormats =
    [
        "yyyy-MM-dd'T'HH:mmK",
        "yyyy-MM-dd'T'HH:mm:ssK",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"
    ];

    private static readonly HashSet<string> ValueOptions = new(StringComparer.Ordinal)
    {
        "--symbol", "--from", "--to", "--out", "--python", "--worker", "--terminal", "--chunk-minutes", "--spec-out"
    };

    public static bool TryParse(string[] args, out TickExportOptions? options, out string? error)
    {
        ArgumentNullException.ThrowIfNull(args);
        options = null;

        error = Collect(args, out var values, out var overwrite)
            ?? Require(values, "--symbol", "--from", "--to", "--out");
        if (error is not null)
            return false;

        var fromError = ParseUtc(values["--from"], "--from", out var fromUtc);
        var toError = ParseUtc(values["--to"], "--to", out var toUtc);
        var chunkError = ParseChunkMinutes(values, out var chunkMinutes);
        error = ValidateSymbol(values["--symbol"])
            ?? fromError
            ?? toError
            ?? (fromUtc < toUtc ? null : "--from must be earlier than --to.")
            ?? chunkError
            ?? ValidatePath(values["--out"], "--out")
            ?? (values.TryGetValue("--spec-out", out var specOut) ? ValidatePath(specOut, "--spec-out") : null)
            ?? (values.TryGetValue("--spec-out", out var specPath) &&
                string.Equals(Path.GetFullPath(specPath), Path.GetFullPath(values["--out"]), StringComparison.OrdinalIgnoreCase)
                ? "--spec-out must be a different file from --out."
                : null);
        if (error is not null)
            return false;

        options = new TickExportOptions(
            values["--symbol"],
            fromUtc,
            toUtc,
            values["--out"],
            values.GetValueOrDefault("--python", DefaultPython),
            values.GetValueOrDefault("--worker", DefaultWorker),
            values.GetValueOrDefault("--terminal"),
            chunkMinutes,
            overwrite,
            values.GetValueOrDefault("--spec-out"));
        return true;
    }

    private static string? Collect(string[] args, out Dictionary<string, string> values, out bool overwrite)
    {
        values = new Dictionary<string, string>(StringComparer.Ordinal);
        overwrite = false;

        for (var i = 0; i < args.Length; i++)
        {
            var name = args[i];
            if (name == OverwriteFlag)
            {
                if (overwrite)
                    return $"Option {name} was given more than once.";
                overwrite = true;
                continue;
            }

            if (!ValueOptions.Contains(name))
                return $"Unknown option '{name}'.";
            if (values.ContainsKey(name))
                return $"Option {name} was given more than once.";
            if (i + 1 >= args.Length || args[i + 1].StartsWith(OptionPrefix, StringComparison.Ordinal))
                return $"Option {name} requires a value.";

            var value = args[++i];
            if (string.IsNullOrWhiteSpace(value))
                return $"Option {name} requires a non-empty value.";
            values[name] = value;
        }

        return null;
    }

    private static string? Require(Dictionary<string, string> values, params string[] names)
    {
        var missing = names.Where(name => !values.ContainsKey(name)).ToArray();
        return missing.Length == 0 ? null : $"Missing required option(s): {string.Join(", ", missing)}.";
    }

    private static string? ValidateSymbol(string symbol) =>
        symbol == symbol.Trim() ? null : "--symbol must not have leading or trailing spaces.";

    private static string? ParseUtc(string value, string name, out DateTimeOffset utc)
    {
        utc = default;
        if (!DateTimeOffset.TryParseExact(
                value, IsoFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ||
            !HasExplicitOffset(value))
            return $"{name} must be an ISO-8601 date and time with an explicit offset, e.g. 2026-01-05T00:00:00Z.";

        utc = parsed.ToUniversalTime();
        return null;
    }

    // "K" also accepts a value without any offset; require Z or +hh:mm / -hh:mm.
    private static bool HasExplicitOffset(string value) =>
        value.EndsWith('Z') ||
        (value.Length > 6 && value[^6] is '+' or '-' && value[^3] == ':');

    private static string? ParseChunkMinutes(Dictionary<string, string> values, out int chunkMinutes)
    {
        chunkMinutes = DefaultChunkMinutes;
        if (!values.TryGetValue("--chunk-minutes", out var raw))
            return null;

        return int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out chunkMinutes) &&
               chunkMinutes is > 0 and <= MaxChunkMinutes
            ? null
            : $"--chunk-minutes must be a whole number from 1 to {MaxChunkMinutes}.";
    }

    private static string? ValidatePath(string path, string name)
    {
        try
        {
            _ = Path.GetFullPath(path);
            return null;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return $"{name} is not a valid file path.";
        }
    }
}
