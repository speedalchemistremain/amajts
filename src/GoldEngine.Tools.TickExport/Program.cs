// free signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.MT5;
using GoldEngine.Tools.TickExport;

using var cancellation = new CancellationTokenSource();

// First Ctrl+C asks the download to stop cleanly; a second one terminates the process.
ConsoleCancelEventHandler onCancel = (_, e) =>
{
    e.Cancel = !cancellation.IsCancellationRequested;
    cancellation.Cancel();
};
Console.CancelKeyPress += onCancel;

try
{
    return await TickExportCommand.RunAsync(
        args, CreateReadOnlyAdapter, Console.Out, Console.Error, cancellation.Token);
}
finally
{
    Console.CancelKeyPress -= onCancel;
}

static IReadOnlyMt5Adapter CreateReadOnlyAdapter(TickExportOptions options)
{
    var worker = Path.GetFullPath(options.WorkerScriptPath);
    if (!File.Exists(worker))
        throw new FileNotFoundException(
            $"Worker script not found: {worker}. Run from the repository root or pass --worker.", worker);

    return new Mt5ReadOnlyAdapter(new Mt5PythonProcessTransport(new Mt5PythonTransportOptions(
        options.PythonExecutable,
        worker,
        options.TerminalPath,
        TickChunkMinutes: options.TickChunkMinutes)));
}
