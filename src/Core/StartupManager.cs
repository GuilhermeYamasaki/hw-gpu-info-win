using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HwGpuMonitor
{
    internal static class StartupManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppSettingsKeyPath = @"Software\HwGpuMonitor";
        private const string ValueName = "HwGpuMonitor";
        private const string InitializedValueName = "AutoStartInitialized";
        private const string ResetOnGameValueName = "ResetOnGame";

        public static bool GetResetOnGame()
        {
            try
            {
                using (RegistryKey appKey = Registry.CurrentUser.OpenSubKey(AppSettingsKeyPath, false))
                {
                    if (appKey == null) return true;
                    object val = appKey.GetValue(ResetOnGameValueName);
                    if (val == null) return true;
                    return Convert.ToInt32(val) != 0;
                }
            }
            catch
            {
                return true;
            }
        }

        public static void SetResetOnGame(bool enabled)
        {
            try
            {
                using (RegistryKey appKey = Registry.CurrentUser.CreateSubKey(AppSettingsKeyPath))
                {
                    if (appKey != null)
                        appKey.SetValue(ResetOnGameValueName, enabled ? 1 : 0, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        private static string ExpectedCommand()
        {
            return "\"" + Application.ExecutablePath + "\" --minimized";
        }

        public static bool EnsureDefaultAndGetState()
        {
            try
            {
                bool initialized = false;
                using (RegistryKey appKey = Registry.CurrentUser.CreateSubKey(AppSettingsKeyPath))
                {
                    if (appKey != null)
                    {
                        object val = appKey.GetValue(InitializedValueName);
                        initialized = val != null && Convert.ToInt32(val) == 1;
                        if (!initialized)
                            appKey.SetValue(InitializedValueName, 1, RegistryValueKind.DWord);
                    }
                }

                if (!initialized)
                {
                    SetEnabled(true);
                    return true;
                }

                bool enabled = IsEnabled();
                if (enabled)
                {
                    // Keep executable path up to date if the .exe was moved
                    SetEnabled(true);
                }
                return enabled;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    string val = key.GetValue(ValueName) as string;
                    return !string.IsNullOrWhiteSpace(val);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetEnabled(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return false;
                    if (enabled)
                        key.SetValue(ValueName, ExpectedCommand(), RegistryValueKind.String);
                    else if (key.GetValue(ValueName) != null)
                        key.DeleteValue(ValueName, false);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
