// 📡 free trading signals — daily picks: https://194-242-56-10.sslip.io/m/gh
using System.Globalization;
using GoldEngine.MarketData;

namespace GoldEngine.Tools.Backtest;

public enum BacktestStrategyKind
{
    /// <summary>Never trades: checks that the data runs through the whole pipeline.</summary>
    None,

    /// <summary>Mechanical entries that exercise fills, exits and accounting. Not a trading strategy.</summary>
    PlumbingTest,

    /// <summary>
    /// Experimental Heikin Ashi higher-timeframe flip with RSI/ATR/ADX filters,
    /// backtest only. Translation of a public video recipe; not the original EA.
    /// </summary>
    IquankHaExperimental,

    /// <summary>
    /// Experimental four-candle PCM translation for backtest measurement only.
    /// Not canonical Fimathe; never wired to order execution.
    /// </summary>
    PcmExperimental,

    /// <summary>Donchian breakout with EMA trend and ATR stop/target, backtest only.</summary>
    DonchianExperimental,

    /// <summary>
    /// Audited BAKOME rule reconstruction: H4 EMA200 side inside the 08-09h and
    /// 15-16h server-time windows, 2x ATR stop, 3x ATR target. Backtest only.
    /// </summary>
    Ema200KillzoneExperimental,

    /// <summary>
    /// Experimental H1M1-style 4-hour channel reconstruction, backtest only.
    /// Not the original robot; never wired to order execution.
    /// </summary>
    H1m1CaExperimental
}

public sealed record BacktestRunOptions(
    IquankHaExperimentalOptions? Iquank,
    string TicksPath,
    string SpecPath,
    string TimeframeName,
    TimeSpan Timeframe,
    BacktestStrategyKind Strategy,
    int StopTicks,
    int TargetTicks,
    decimal SlippageTicks,
    decimal CommissionPerLot,
    bool TickExits,
    string? TradesOutputPath,
    bool Overwrite = false,
    PcmExperimentalOptions? Pcm = null,
    DonchianExperimentalOptions? Donchian = null,
    Ema200KillzoneExperimentalOptions? Ema200Killzone = null,
    H1m1CaExperimentalOptions? H1m1 = null);

public sealed record TickQualityCommandOptions(string TicksPath, string Symbol, TickQualityOptions Thresholds);

/// <summary>Parses the two subcommands. There is no option for credentials, accounts or orders.</summary>
public static class BacktestArguments
{
    public const string Usage = """
        Usage:
          GoldEngine.Tools.Backtest run --ticks <ticks.csv> --spec <spec.json> --strategy <none|plumbing-test|pcm-experimental|donchian-experimental|h1m1-ca-experimental|ema200-killzone-experimental>
                 [--timeframe <M1|M2|M5|M15|M30|H1>] [--stop-ticks <n> --target-ticks <n>]
                 [--slippage-ticks <n>] [--commission-per-lot <x>] [--tick-exits] [--trades-out <trades.jsonl> [--overwrite]]
                 [--pcm-min-range <price>] [--pcm-max-range <price>] [--pcm-max-spread <price>]
                 [--pcm-target-percent <n>] [--pcm-stop <mid|opposite>] [--pcm-neutral-zone]
                 [--pcm-min-range-atr <multiple>] [--pcm-trend-ema-fast <n> --pcm-trend-ema-slow <n>] [--pcm-fade]
                 [--don-max-spread <price>]
                 [--ema200-max-spread <price>] [--ema200-max-trades-per-day <n>]
                 [--ema200-window1-hour <0-23>] [--ema200-window2-hour <0-23>]
                 [--h1m1-max-spread <price>] [--h1m1-max-recovery-levels <n>]
                 [--h1m1-max-volume <lots>] [--h1m1-max-cumulative-loss <amount>]
          GoldEngine.Tools.Backtest quality --ticks <ticks.csv> --symbol <name> --max-spread <price>
                 [--gap-seconds <n>] [--list <n>]
                 [--strategy iquank-ha-experimental]
                 [--iquank-htf-multiple <n>] [--iquank-rsi-period <n>] [--iquank-atr-period <n>]
                 [--iquank-adx-period <n>] [--iquank-adx-min <n>] [--iquank-rsi-min <n>] [--iquank-rsi-max <n>]
                 [--iquank-stop-atr <multiple>] [--iquank-target-atr <multiple>]
                 [--iquank-max-spread <price>] [--iquank-london-ny]

          run      Builds Bid candles from the tick file (default M5), quotes each candle with the
                   last tick before its close, and simulates one position at a time with explicit
                   Bid/Ask, slippage and commission. Prints accounting; --trades-out saves closed
                   trades as JSON Lines (an existing file is kept unless --overwrite).
                   --tick-exits checks stop/target on every tick. Entries are labelled with
                   the candle open time but fill at the last tick before the candle close.
                   Strategies: none (never trades), plumbing-test (enters whenever flat,
                   alternating buy/sell, stop and target in ticks; a pipeline check only, not a
                   trading strategy) and pcm-experimental (four-candle cycle breakout measured
                   in backtest only; an explicit experimental translation, not canonical
                   Fimathe, and never wired to order execution). Costurada is not available.
                   PCM options apply only to pcm-experimental: range and spread limits are in
                   price units, target defaults to 90% of the cycle range, stop defaults to
                   the cycle middle.
          quality  Reports gaps, spreads wider than --max-spread and same-millisecond ticks.
                   Data is never changed.
          Simulation only: no MT5 connection, no orders, no credentials.
        """;

    private const string DefaultTimeframe = "M5";
    private const int DefaultGapSeconds = 60;
    private const int DefaultListedItems = 20;
    private const string OptionPrefix = "--";

    private static readonly HashSet<string> RunValues = new(StringComparer.Ordinal)
    {
        "--iquank-htf-multiple", "--iquank-rsi-period", "--iquank-atr-period", "--iquank-adx-period",
        "--iquank-adx-min", "--iquank-rsi-min", "--iquank-rsi-max", "--iquank-stop-atr",
        "--iquank-target-atr", "--iquank-max-spread",
        "--ticks", "--spec", "--strategy", "--timeframe", "--stop-ticks", "--target-ticks",
        "--slippage-ticks", "--commission-per-lot", "--trades-out",
        "--pcm-min-range", "--pcm-max-range", "--pcm-max-spread", "--pcm-target-percent", "--pcm-stop",
        "--pcm-min-range-atr", "--pcm-trend-ema-fast", "--pcm-trend-ema-slow", "--don-max-spread",
        "--ema200-max-spread", "--ema200-max-trades-per-day", "--ema200-window1-hour", "--ema200-window2-hour",
        "--h1m1-max-spread", "--h1m1-max-recovery-levels", "--h1m1-max-volume",
        "--h1m1-max-cumulative-loss"
    };

    private static readonly HashSet<string> RunFlags = new(StringComparer.Ordinal) { "--tick-exits", "--overwrite", "--pcm-neutral-zone", "--pcm-fade", "--iquank-london-ny" };

    private static readonly HashSet<string> QualityValues = new(StringComparer.Ordinal)
    {
        "--ticks", "--symbol", "--max-spread", "--gap-seconds", "--list"
    };

    public static string? TryParseRun(string[] args, out BacktestRunOptions? options)
    {
        options = null;
        var error = Collect(args, RunValues, RunFlags, out var values, out var flags)
            ?? Require(values, "--ticks", "--spec", "--strategy");
        if (error is not null)
            return error;

        var timeframeName = values.GetValueOrDefault("--timeframe", DefaultTimeframe);
        if (!TickCandleAggregator.TryParseTimeframe(timeframeName, out var timeframe))
            return "--timeframe must be M1, M2, M5, M15, M30 or H1.";

        BacktestStrategyKind strategy;
        switch (values["--strategy"])
        {
            case "none": strategy = BacktestStrategyKind.None; break;
            case "plumbing-test": strategy = BacktestStrategyKind.PlumbingTest; break;
            case "iquank-ha-experimental": strategy = BacktestStrategyKind.IquankHaExperimental; break;
            case "pcm-experimental": strategy = BacktestStrategyKind.PcmExperimental; break;
            case "donchian-experimental": strategy = BacktestStrategyKind.DonchianExperimental; break;
            case "ema200-killzone-experimental": strategy = BacktestStrategyKind.Ema200KillzoneExperimental; break;
            case "h1m1-ca-experimental": strategy = BacktestStrategyKind.H1m1CaExperimental; break;
            default: return "--strategy must be none, plumbing-test, pcm-experimental, donchian-experimental, h1m1-ca-experimental or ema200-killzone-experimental. Costurada is not available.";
        }

        var stopTicks = 0;
        var targetTicks = 0;
        if (strategy == BacktestStrategyKind.PlumbingTest)
        {
            error = Require(values, "--stop-ticks", "--target-ticks")
                ?? ParsePositiveInt(values["--stop-ticks"], "--stop-ticks", out stopTicks)
                ?? ParsePositiveInt(values["--target-ticks"], "--target-ticks", out targetTicks);
            if (error is not null)
                return error;
        }
        else if (values.ContainsKey("--stop-ticks") || values.ContainsKey("--target-ticks"))
        {
            return "--stop-ticks and --target-ticks apply only to --strategy plumbing-test.";
        }

        IquankHaExperimentalOptions? iquank = null;
        var iquankOptionNames = new[]
        {
            "--iquank-htf-multiple", "--iquank-rsi-period", "--iquank-atr-period", "--iquank-adx-period",
            "--iquank-adx-min", "--iquank-rsi-min", "--iquank-rsi-max", "--iquank-stop-atr",
            "--iquank-target-atr", "--iquank-max-spread"
        };
        if (strategy == BacktestStrategyKind.IquankHaExperimental)
        {
            var defaults = new IquankHaExperimentalOptions();
            var htfMultiple = defaults.HtfMultiple;
            var rsiPeriod = defaults.RsiPeriod;
            var atrPeriod = defaults.AtrPeriod;
            var adxPeriod = defaults.AdxPeriod;
            decimal? adxMin = null;
            decimal? rsiMin = null;
            decimal? rsiMax = null;
            decimal? stopAtr = null;
            decimal? targetAtr = null;
            decimal? iquankMaxSpread = null;
            int? parsedHtf = null;
            int? parsedRsi = null;
            int? parsedAtr = null;
            int? parsedAdx = null;
            error = ParseOptionalPositiveInt(values, "--iquank-htf-multiple", out parsedHtf)
                ?? ParseOptionalPositiveInt(values, "--iquank-rsi-period", out parsedRsi)
                ?? ParseOptionalPositiveInt(values, "--iquank-atr-period", out parsedAtr)
                ?? ParseOptionalPositiveInt(values, "--iquank-adx-period", out parsedAdx)
                ?? ParseOptionalNonNegative(values, "--iquank-adx-min", out adxMin)
                ?? ParseOptionalNonNegative(values, "--iquank-rsi-min", out rsiMin)
                ?? ParseOptionalNonNegative(values, "--iquank-rsi-max", out rsiMax)
                ?? ParseOptionalPositive(values, "--iquank-stop-atr", out stopAtr)
                ?? ParseOptionalPositive(values, "--iquank-target-atr", out targetAtr)
                ?? ParseOptionalNonNegative(values, "--iquank-max-spread", out iquankMaxSpread);
            if (error is not null)
                return error;
            if (parsedHtf is { } htf) htfMultiple = htf;
            if (parsedRsi is { } rsi) rsiPeriod = rsi;
            if (parsedAtr is { } atr) atrPeriod = atr;
            if (parsedAdx is { } adx) adxPeriod = adx;
            iquank = new IquankHaExperimentalOptions(
                HtfMultiple: htfMultiple,
                RsiPeriod: rsiPeriod,
                AtrPeriod: atrPeriod,
                AdxPeriod: adxPeriod,
                AdxMinimum: adxMin ?? defaults.AdxMinimum,
                RsiMinimum: rsiMin ?? defaults.RsiMinimum,
                RsiMaximum: rsiMax ?? defaults.RsiMaximum,
                StopAtrMultiple: stopAtr ?? defaults.StopAtrMultiple,
                TargetAtrMultiple: targetAtr ?? defaults.TargetAtrMultiple,
                LondonNewYorkOnly: flags.Contains("--iquank-london-ny"),
                MaximumSpread: iquankMaxSpread);
            if (!iquank.IsValid)
                return "IQUANK options are inconsistent: periods above 1, ADX minimum 0-100, RSI minimum below 50 and maximum above 50.";
        }
        else if (iquankOptionNames.Any(values.ContainsKey) || flags.Contains("--iquank-london-ny"))
        {
            return "IQUANK options apply only to --strategy iquank-ha-experimental.";
        }

        PcmExperimentalOptions? pcm = null;
        var pcmOptionNames = new[]
            { "--pcm-min-range", "--pcm-max-range", "--pcm-max-spread", "--pcm-target-percent", "--pcm-stop", "--pcm-min-range-atr", "--pcm-trend-ema-fast", "--pcm-trend-ema-slow" };
        if (strategy == BacktestStrategyKind.PcmExperimental)
        {
            decimal? pcmMinRange = null;
            decimal? pcmMaxRange = null;
            decimal? pcmMaxSpread = null;
            decimal? pcmTargetPercent = null;
            decimal? pcmMinRangeAtr = null;
            error = ParseOptionalPositive(values, "--pcm-min-range", out pcmMinRange)
                ?? ParseOptionalPositive(values, "--pcm-max-range", out pcmMaxRange)
                ?? ParseOptionalNonNegative(values, "--pcm-max-spread", out pcmMaxSpread)
                ?? ParseOptionalPositive(values, "--pcm-target-percent", out pcmTargetPercent)
                ?? ParseOptionalPositive(values, "--pcm-min-range-atr", out pcmMinRangeAtr);
            if (error is not null)
                return error;

            var stopMode = PcmStopMode.Mid;
            if (values.TryGetValue("--pcm-stop", out var rawStop))
            {
                switch (rawStop)
                {
                    case "mid": stopMode = PcmStopMode.Mid; break;
                    case "opposite": stopMode = PcmStopMode.Opposite; break;
                    default: return "--pcm-stop must be mid or opposite.";
                }
            }

            var trendFast = 0;
            var trendSlow = 0;
            if (values.TryGetValue("--pcm-trend-ema-fast", out var rawFast))
            {
                error = ParsePositiveInt(rawFast, "--pcm-trend-ema-fast", out trendFast);
                if (error is not null)
                    return error;
            }
            if (values.TryGetValue("--pcm-trend-ema-slow", out var rawSlow))
            {
                error = ParsePositiveInt(rawSlow, "--pcm-trend-ema-slow", out trendSlow);
                if (error is not null)
                    return error;
            }

            pcm = new PcmExperimentalOptions(
                pcmMinRange, pcmMaxRange, pcmMaxSpread,
                pcmTargetPercent ?? 90m, stopMode,
                flags.Contains("--pcm-neutral-zone"), pcmMinRangeAtr, trendFast, trendSlow,
                flags.Contains("--pcm-fade"));
            if (!pcm.IsValid)
                return "PCM options are inconsistent: check range limits and --pcm-target-percent (above 0, at most 200).";
        }
        else if (pcmOptionNames.Any(values.ContainsKey) || flags.Contains("--pcm-neutral-zone") || flags.Contains("--pcm-fade"))
        {
            return "PCM options apply only to --strategy pcm-experimental.";
        }

        DonchianExperimentalOptions? donchian = null;
        if (strategy == BacktestStrategyKind.DonchianExperimental)
        {
            decimal? donMaxSpread = null;
            error = ParseOptionalNonNegative(values, "--don-max-spread", out donMaxSpread);
            if (error is not null)
                return error;
            donchian = new DonchianExperimentalOptions(MaximumSpread: donMaxSpread);
        }
        else if (values.ContainsKey("--don-max-spread"))
        {
            return "--don-max-spread applies only to --strategy donchian-experimental.";
        }

        Ema200KillzoneExperimentalOptions? ema200 = null;
        var ema200OptionNames = new[]
            { "--ema200-max-spread", "--ema200-max-trades-per-day", "--ema200-window1-hour", "--ema200-window2-hour" };
        if (strategy == BacktestStrategyKind.Ema200KillzoneExperimental)
        {
            decimal? ema200MaxSpread = null;
            error = ParseOptionalNonNegative(values, "--ema200-max-spread", out ema200MaxSpread);
            if (error is not null)
                return error;
            var maxTradesPerDay = 10;
            if (values.TryGetValue("--ema200-max-trades-per-day", out var rawMaxTrades))
            {
                error = ParsePositiveInt(rawMaxTrades, "--ema200-max-trades-per-day", out maxTradesPerDay);
                if (error is not null)
                    return error;
            }
            var window1Hour = 8;
            if (values.TryGetValue("--ema200-window1-hour", out var rawWindow1))
            {
                error = ParseNonNegativeInt(rawWindow1, "--ema200-window1-hour", out window1Hour);
                if (error is not null)
                    return error;
            }
            var window2Hour = 15;
            if (values.TryGetValue("--ema200-window2-hour", out var rawWindow2))
            {
                error = ParseNonNegativeInt(rawWindow2, "--ema200-window2-hour", out window2Hour);
                if (error is not null)
                    return error;
            }
            ema200 = new Ema200KillzoneExperimentalOptions(
                FirstWindowStartHour: window1Hour,
                SecondWindowStartHour: window2Hour,
                MaxTradesPerDay: maxTradesPerDay,
                MaximumSpread: ema200MaxSpread);
            if (!ema200.IsValid)
                return "EMA200 killzone options are inconsistent: window hours must be 0-23.";
        }
        else if (ema200OptionNames.Any(values.ContainsKey))
        {
            return "EMA200 killzone options apply only to --strategy ema200-killzone-experimental.";
        }

        H1m1CaExperimentalOptions? h1m1 = null;
        var h1m1OptionNames = new[]
            { "--h1m1-max-spread", "--h1m1-max-recovery-levels", "--h1m1-max-volume", "--h1m1-max-cumulative-loss" };
        if (strategy == BacktestStrategyKind.H1m1CaExperimental)
        {
            decimal? h1m1MaxSpread = null;
            decimal? h1m1MaxVolume = null;
            decimal? h1m1MaxLoss = null;
            var h1m1Levels = 3;
            error = ParseOptionalNonNegative(values, "--h1m1-max-spread", out h1m1MaxSpread)
                ?? ParseOptionalPositive(values, "--h1m1-max-volume", out h1m1MaxVolume)
                ?? ParseOptionalPositive(values, "--h1m1-max-cumulative-loss", out h1m1MaxLoss);
            if (error is null && values.TryGetValue("--h1m1-max-recovery-levels", out var rawLevels))
                error = ParseNonNegativeInt(rawLevels, "--h1m1-max-recovery-levels", out h1m1Levels);
            if (error is not null)
                return error;
            h1m1 = new H1m1CaExperimentalOptions(
                MaximumTakeProfitsPerDay: 3,
                MaximumRecoveryLevels: h1m1Levels,
                MaximumVolume: h1m1MaxVolume ?? 0.08m,
                MaximumCumulativeLoss: h1m1MaxLoss ?? 100m,
                MaximumSpread: h1m1MaxSpread);
            if (!h1m1.IsValid)
                return "H1M1 options are inconsistent: ceilings must be finite and positive (recovery levels 0-10); there is no unlimited setting.";
        }
        else if (h1m1OptionNames.Any(values.ContainsKey))
        {
            return "H1M1 options apply only to --strategy h1m1-ca-experimental.";
        }

        error = ParseNonNegative(values, "--slippage-ticks", out var slippage);
        if (error is not null)
            return error;
        error = ParseNonNegative(values, "--commission-per-lot", out var commission);
        if (error is not null)
            return error;

        var tradesOut = values.GetValueOrDefault("--trades-out");
        if (tradesOut is not null)
        {
            error = ValidateOutput(tradesOut, "--trades-out", values["--ticks"], values["--spec"]);
            if (error is not null)
                return error;
        }
        else if (flags.Contains("--overwrite"))
        {
            return "--overwrite applies only with --trades-out.";
        }

        options = new BacktestRunOptions(
            iquank, values["--ticks"], values["--spec"], timeframeName, timeframe, strategy,
            stopTicks, targetTicks, slippage, commission,
            flags.Contains("--tick-exits"), tradesOut, flags.Contains("--overwrite"), pcm, donchian, ema200, h1m1);
        return null;
    }

    public static string? TryParseQuality(string[] args, out TickQualityCommandOptions? options)
    {
        options = null;
        var error = Collect(args, QualityValues, [], out var values, out _)
            ?? Require(values, "--ticks", "--symbol", "--max-spread");
        if (error is not null)
            return error;

        var gapSeconds = DefaultGapSeconds;
        var listed = DefaultListedItems;
        error = ParsePositiveDecimal(values["--max-spread"], "--max-spread", out var maxSpread)
            ?? (values.TryGetValue("--gap-seconds", out var gap) ? ParsePositiveInt(gap, "--gap-seconds", out gapSeconds) : null)
            ?? (values.TryGetValue("--list", out var list) ? ParseNonNegativeInt(list, "--list", out listed) : null);
        if (error is not null)
            return error;

        options = new TickQualityCommandOptions(
            values["--ticks"], values["--symbol"],
            new TickQualityOptions(TimeSpan.FromSeconds(gapSeconds), maxSpread, listed));
        return null;
    }

    private static string? Collect(
        string[] args,
        HashSet<string> valueOptions,
        HashSet<string> flagOptions,
        out Dictionary<string, string> values,
        out HashSet<string> flags)
    {
        values = new Dictionary<string, string>(StringComparer.Ordinal);
        flags = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < args.Length; i++)
        {
            var name = args[i];
            if (flagOptions.Contains(name))
            {
                if (!flags.Add(name))
                    return $"Option {name} was given more than once.";
                continue;
            }

            if (!valueOptions.Contains(name))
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

    private static string? ValidateOutput(string output, string name, params string[] inputs)
    {
        try
        {
            var full = Path.GetFullPath(output);
            return inputs.Any(input => string.Equals(Path.GetFullPath(input), full, StringComparison.OrdinalIgnoreCase))
                ? $"{name} must not be one of the input files."
                : null;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return $"{name} is not a valid file path.";
        }
    }

    private static string? Require(Dictionary<string, string> values, params string[] names)
    {
        var missing = names.Where(name => !values.ContainsKey(name)).ToArray();
        return missing.Length == 0 ? null : $"Missing required option(s): {string.Join(", ", missing)}.";
    }

    private static string? ParseOptionalPositive(
        Dictionary<string, string> values, string name, out decimal? value)
    {
        value = null;
        if (!values.TryGetValue(name, out var raw))
            return null;
        var error = ParsePositiveDecimal(raw, name, out var parsed);
        if (error is null)
            value = parsed;
        return error;
    }

    private static string? ParseOptionalNonNegative(
        Dictionary<string, string> values, string name, out decimal? value)
    {
        value = null;
        if (!values.TryGetValue(name, out var raw))
            return null;
        if (!decimal.TryParse(raw, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed) || parsed < 0m)
            return $"{name} must be a non-negative number.";
        value = parsed;
        return null;
    }

    private static string? ParseOptionalPositiveInt(
        Dictionary<string, string> values, string name, out int? value)
    {
        value = null;
        if (!values.TryGetValue(name, out var raw))
            return null;
        var error = ParsePositiveInt(raw, name, out var parsed);
        if (error is null)
            value = parsed;
        return error;
    }

    private static string? ParsePositiveInt(string raw, string name, out int value) =>
        int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0
            ? null
            : $"{name} must be a positive whole number.";

    private static string? ParseNonNegativeInt(string raw, string name, out int value) =>
        int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out value)
            ? null
            : $"{name} must be a whole number of 0 or more.";

    private static string? ParsePositiveDecimal(string raw, string name, out decimal value) =>
        decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) && value > 0m
            ? null
            : $"{name} must be a positive number (use . as the decimal separator).";

    private static string? ParseNonNegative(Dictionary<string, string> values, string name, out decimal value)
    {
        value = 0m;
        if (!values.TryGetValue(name, out var raw))
            return null;
        return decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
            ? null
            : $"{name} must be a number of 0 or more (use . as the decimal separator).";
    }
}

