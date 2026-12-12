using GoldEngine.Tools.DemoTrade;

using var cancellation = new CancellationTokenSource();

// First Ctrl+C asks the command to stop cleanly; a second one terminates the process.
ConsoleCancelEventHandler onCancel = (_, e) =>
{
    e.Cancel = !cancellation.IsCancellationRequested;
    cancellation.Cancel();
};
Console.CancelKeyPress += onCancel;

try
{
    return await DemoTradeCommand.RunAsync(args, Console.Out, Console.Error, cancellation.Token);
}
finally
{
    Console.CancelKeyPress -= onCancel;
}
