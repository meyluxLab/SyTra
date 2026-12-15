using System;
using Microsoft.Win32;

namespace SyTra.Windows.Services
{
    public static class ContextMenuService
    {
        private const string RegistryKeyPath = @"Software\Classes\SystemFileAssociations\image\shell\SyTra";

        public static bool IsEnabled()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RegistryKeyPath, writable: false);
                return key != null;
            }
            catch
            {
                return false;
            }
        }

        public static bool Enable()
        {
            try
            {
                string? exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath))
                    return false;

                using var key = Registry.CurrentUser.CreateSubKey(RegistryKeyPath);
                key.SetValue(string.Empty, "Translate with SyTra");
                key.SetValue("Icon", $"\"{exePath}\",0");

                using var cmdKey = key.CreateSubKey("command");
                cmdKey.SetValue(string.Empty, $"\"{exePath}\" \"%1\"");

                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool Disable()
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(RegistryKeyPath, throwOnMissingSubKey: false);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}