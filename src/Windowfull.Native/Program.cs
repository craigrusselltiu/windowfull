using System.Windows;
using Windowfull.Native.Diagnostics;
using Windowfull.Native.Messaging;
using Windowfull.Native.Windowing;

namespace Windowfull.Native;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        var application = new Application
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown
        };
        var dispatcher = application.Dispatcher;
        using var manager = new WindowManager(dispatcher);
        var transport = new NativeMessageTransport(
            Console.OpenStandardInput(),
            Console.OpenStandardOutput());

        var pump = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    var request = await transport.ReadAsync();
                    if (request is null)
                    {
                        break;
                    }

                    var operation = dispatcher.InvokeAsync(() => manager.HandleAsync(request));
                    var response = await (await operation).ConfigureAwait(false);
                    await transport.WriteAsync(response).ConfigureAwait(false);
                }
            }
            catch (Exception error)
            {
                DiagnosticLog.Error("native message pump", error);
                Console.Error.WriteLine($"Windowfull native host stopped: {error}");
            }
            finally
            {
                await dispatcher.InvokeAsync(application.Shutdown);
            }
        });

        application.Run();
        pump.GetAwaiter().GetResult();
        return 0;
    }
}
