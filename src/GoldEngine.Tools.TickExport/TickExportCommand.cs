// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.MarketData;
using GoldEngine.MT5;

namespace GoldEngine.Tools.TickExport;

/// <summary>
/// The command behind the executable, with the adapter injected so the exit-code
/// contract can be tested: 0 saved, 1 failed or cancelled, 2 invalid arguments,
/// 3 no ticks returned.
/// </summary>
public static class TickExportCommand
{
    public const int ExitOk = 0;
    public const int ExitFailure = 1;
    public const int ExitUsage = 2;
    public const int ExitNoTicks = 3;

    public static async Task<int> RunAsync(
        string[] args,
        Func<TickExportOptions, IReadOnlyMt5Adapter> adapterFactory,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(adapterFactory);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        if (!TickExportArguments.TryParse(args, out var options, out var parseError))
        {
            await error.WriteLineAsync(parseError).ConfigureAwait(false);
            await error.WriteLineAsync(TickExportArguments.Usage).ConfigureAwait(false);
            return ExitUsage;
        }

        try
        {
            return await ExportAsync(options!, adapterFactory, output, error, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await error.WriteLineAsync("Cancelled; no file was written.").ConfigureAwait(false);
            return ExitFailure;
        }
        catch (Exception exception)
        {
            // A command-line tool reports every failure as a message and exit code 1, never a stack trace.
            await error.WriteLineAsync($"Tick export failed: {exception.Message}").ConfigureAwait(false);
            return ExitFailure;
        }
    }

    private static async Task<int> ExportAsync(
        TickExportOptions options,
        Func<TickExportOptions, IReadOnlyMt5Adapter> adapterFactory,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        // Refuse before downloading anything if the spec file would be clobbered.
        if (options.SpecOutputPath is { } specPath && File.Exists(specPath) && !options.Overwrite)
            throw new IOException($"Output file already exists: {Path.GetFullPath(specPath)}. Use --overwrite to replace it.");

        await using var adapter = adapterFactory(options);
        await adapter.ConnectAsync(cancellationToken).ConfigureAwait(false);

        var specification = options.SpecOutputPath is null
            ? null
            : await adapter.GetInstrumentSpecificationAsync(options.Symbol, cancellationToken).ConfigureAwait(false);

        var summary = await TickExporter.ExportToFileAsync(
            adapter,
            new TickExportRequest(options.Symbol, options.FromUtc, options.ToUtc),
            options.OutputPath,
            options.Overwrite,
            cancellationToken).ConfigureAwait(false);

        await output.WriteLineAsync(summary.Describe(options.Symbol)).ConfigureAwait(false);
        if (summary.Count == 0)
        {
            await error.WriteLineAsync("The terminal returned no ticks for this range; no file was written.")
                .ConfigureAwait(false);
            return ExitNoTicks;
        }

        await output.WriteLineAsync($"Saved {Path.GetFullPath(options.OutputPath)}").ConfigureAwait(false);
        if (specification is not null)
        {
            await InstrumentSpecificationJson.WriteFileAsync(options.SpecOutputPath!, specification, cancellationToken)
                .ConfigureAwait(false);
            await output.WriteLineAsync($"Saved {Path.GetFullPath(options.SpecOutputPath!)}").ConfigureAwait(false);
        }

        return ExitOk;
    }
}
