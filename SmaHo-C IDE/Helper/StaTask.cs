using System.Windows.Threading;

namespace SmaHo_C_IDE.Helper
{
    /// <summary>
    /// Führt Arbeit mit WPF-Objekten oder Druckern in einem eigenen STA-Thread aus, damit die Oberfläche frei bleibt.
    /// Zurückgegebene WPF-Objekte müssen eingefroren sein.
    /// </summary>
    public static class StaTask
    {
        public static Task<T> Run<T>(Func<T> work)
        {
            var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                Action complete;
                try
                {
                    T result = work();
                    complete = () => completion.SetResult(result);
                }
                catch (OperationCanceledException ex)
                {
                    complete = () => completion.SetCanceled(ex.CancellationToken);
                }
                catch (Exception ex)
                {
                    complete = () => completion.SetException(ex);
                }

                // Sonst bliebe der Dispatcher dieses Threads samt seinem Nachrichtenfenster bestehen
                Dispatcher.CurrentDispatcher.InvokeShutdown();
                complete();
            })
            {
                IsBackground = true,
                Name = "Druckausgabe"
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return completion.Task;
        }

        public static Task Run(Action work) => Run(() =>
        {
            work();
            return true;
        });
    }
}
