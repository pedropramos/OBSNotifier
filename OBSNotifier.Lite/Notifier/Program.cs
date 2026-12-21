using System;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Windows;
using OBSNotifier.Lite.UserControls;

namespace OBSNotifier.Lite
{
    public static class Program
    {
        const string PipeNamePrefix = "OBSNotifier.Lite.";
        const string MutexNamePrefix = @"Local\OBSNotifier.Lite.";
        static readonly TimeSpan ConnectTimeout = TimeSpan.FromMilliseconds(1500);

        [STAThread]
        public static int Main(string[] args)
        {
            var payload = NotificationPayload.Parse(args);
            if (payload == null)
                return 2;

            string suffix = System.Diagnostics.Process.GetCurrentProcess().SessionId.ToString();
            string pipeName = PipeNamePrefix + suffix;
            string mutexName = MutexNamePrefix + suffix;

            using (var mutex = new Mutex(false, mutexName))
            {
                bool isPrimary;
                try
                {
                    isPrimary = mutex.WaitOne(0);
                }
                catch (AbandonedMutexException)
                {
                    isPrimary = true;
                }

                if (!isPrimary)
                {
                    return TrySendToPrimary(pipeName, payload) ? 0 : 3;
                }

                try
                {
                    return RunPrimary(pipeName, payload);
                }
                finally
                {
                    mutex.ReleaseMutex();
                }
            }
        }

        static bool TrySendToPrimary(string pipeName, NotificationPayload payload)
        {
            var deadline = DateTime.UtcNow + ConnectTimeout;
            while (true)
            {
                try
                {
                    using (var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out))
                    {
                        int remaining = (int)Math.Max(1, (deadline - DateTime.UtcNow).TotalMilliseconds);
                        client.Connect(Math.Min(remaining, 200));
                        payload.WriteTo(client);
                        client.Flush();
                        return true;
                    }
                }
                catch (TimeoutException)
                {
                    if (DateTime.UtcNow >= deadline)
                        return false;
                }
                catch (IOException)
                {
                    if (DateTime.UtcNow >= deadline)
                        return false;
                    Thread.Sleep(20);
                }
            }
        }

        static int RunPrimary(string pipeName, NotificationPayload initial)
        {
            var app = new Application
            {
                ShutdownMode = ShutdownMode.OnMainWindowClose,
            };
            app.Resources["BrushToColorConverter"] = new BrushToColorConverter();
            app.Resources["InverseAlignmentConverter"] = new InverseAlignmentConverter();

            var window = new NvidiaNotificationWindow();
            app.MainWindow = window;

            var serverThread = new Thread(() => PipeLoop(pipeName, window))
            {
                IsBackground = true,
                Name = "OBSNotifier.Lite pipe listener",
            };
            serverThread.Start();

            window.ShowNotification(initial);
            app.Run(window);
            return 0;
        }

        static void PipeLoop(string pipeName, NvidiaNotificationWindow window)
        {
            while (true)
            {
                try
                {
                    using (var server = new NamedPipeServerStream(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.None))
                    {
                        server.WaitForConnection();
                        var payload = NotificationPayload.ReadFrom(server);
                        if (payload != null)
                        {
                            window.Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (!window.Dispatcher.HasShutdownStarted && !window.Dispatcher.HasShutdownFinished)
                                    window.ShowNotification(payload);
                            }));
                        }
                    }
                }
                catch
                {
                    Thread.Sleep(50);
                }
            }
        }
    }
}
