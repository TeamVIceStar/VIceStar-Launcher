using System.Windows;
using System.Windows.Threading;
using System.Diagnostics;
using System.IO;
using System.Threading;
using RockstarGamesLauncher.Services;

namespace RockstarGamesLauncher
{
    public partial class App : System.Windows.Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            using var startupGate = new Mutex(false, @"Local\ViceStarLauncherStartup");
            bool ownsStartupGate = false;
            try
            {
                try { startupGate.WaitOne(); }
                catch (AbandonedMutexException) { }
                ownsStartupGate = true;

                DevLogService.Initialize(e.Args);
                StopPreviousLauncherInstances();
                DevLogService.Info($"Launcher process started. Args='{string.Join(" ", e.Args)}'; devMode={DevLogService.IsEnabled}.");
                DispatcherUnhandledException += (_, args) =>
                {
                    DevLogService.Error("Unhandled WPF dispatcher exception.", args.Exception);
                };
                AppDomain.CurrentDomain.UnhandledException += (_, args) =>
                    DevLogService.Error($"Unhandled application exception (terminating={args.IsTerminating}).", args.ExceptionObject as Exception);
                TaskScheduler.UnobservedTaskException += (_, args) =>
                {
                    DevLogService.Error("Unobserved task exception.", args.Exception);
                    args.SetObserved();
                };
                base.OnStartup(e);
                DiscordRichPresenceService.RefreshConfiguration();
                SecuroServHost.Start();
            }
            finally
            {
                if (ownsStartupGate)
                    startupGate.ReleaseMutex();
            }
        }

        private static void StopPreviousLauncherInstances()
        {
            int currentPid = Environment.ProcessId;
            foreach (Process process in Process.GetProcessesByName("RockstarGamesLauncher"))
            {
                using (process)
                {
                    if (process.Id == currentPid)
                        continue;

                    string processPath = "unknown path";
                    try { processPath = process.MainModule?.FileName ?? processPath; }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
                    {
                        DevLogService.Warning($"Could not read path for prior launcher PID {process.Id}; requesting shutdown by executable name.");
                    }

                    try
                    {
                        DevLogService.Info($"Replacing prior launcher instance PID {process.Id} at '{processPath}'.");
                        process.CloseMainWindow();
                        if (!process.WaitForExit(2000))
                        {
                            DevLogService.Warning($"Prior launcher PID {process.Id} did not exit cleanly; terminating its process tree.");
                            process.Kill(entireProcessTree: true);
                            process.WaitForExit(2000);
                        }
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
                    {
                        DevLogService.Warning($"Could not stop prior launcher PID {process.Id}: {ex.Message}");
                    }
                }
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            SecuroServHost.Stop();
            DiscordRichPresenceService.Shutdown();
            LauncherAssetCache.Clear();
            base.OnExit(e);
        }
    }
}
