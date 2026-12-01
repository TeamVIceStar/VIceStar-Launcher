using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace RockstarGamesLauncher.Services
{
    public static class StartupRegistration
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "RockstarGamesLauncher";

        public static void SetEnabled(bool enabled)
        {
            using var runKey = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true)
                ?? throw new InvalidOperationException("The current-user startup registry key could not be opened.");

            if (!enabled)
            {
                runKey.DeleteValue(ValueName, throwOnMissingValue: false);
                return;
            }

            var executablePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executablePath))
                executablePath = Process.GetCurrentProcess().MainModule?.FileName;

            if (string.IsNullOrWhiteSpace(executablePath))
                throw new InvalidOperationException("The launcher executable path could not be determined.");

            runKey.SetValue(ValueName, $"\"{executablePath}\"", RegistryValueKind.String);
        }
    }
}
