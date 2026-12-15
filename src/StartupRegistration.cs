using System;
using System.IO;
using Microsoft.Win32;

namespace BrightnessTray
{
    internal enum StartupState { Off, On, DifferentPath }

    // The checkbox represents this account's Run value. Never enable it on startup,
    // and never modify Windows' separate Task Manager approval / policy settings.
    internal sealed class StartupRegistration
    {
        public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Name = "BrightnessTray";
        private readonly string keyPath, executable;

        public StartupRegistration(string keyPath, string executable)
        {
            this.keyPath = keyPath;
            this.executable = executable;
        }

        public StartupState Read()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(keyPath, false))
            {
                return Inspect(key);
            }
        }

        private StartupState Inspect(RegistryKey key)
        {
            if (key == null) return StartupState.Off;
            object entry = key.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (entry == null) return StartupState.Off;
            string command = (entry as string ?? "").Trim();
            if (String.Equals(command, "\"" + executable + "\"", StringComparison.OrdinalIgnoreCase)
                || String.Equals(command, executable, StringComparison.OrdinalIgnoreCase))
                return StartupState.On;
            return StartupState.DifferentPath;
        }

        public void Set(bool enabled)
        {
            if (enabled)
            {
                string command = "\"" + executable + "\"";
                if (command.Length > 260)
                    throw new PathTooLongException("程序路径太长，请先将 EXE 移到路径较短的固定文件夹。");
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(keyPath))
                {
                    if (key == null) throw new IOException("无法打开当前账户的启动设置。");
                    key.SetValue(Name, command, RegistryValueKind.String);
                }
            }
            else
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(keyPath, true))
                {
                    if (Inspect(key) == StartupState.On) key.DeleteValue(Name, false);
                }
            }
            if (Read() != (enabled ? StartupState.On : StartupState.Off))
                throw new IOException("启动项已变更，请重新打开托盘菜单核对。");
        }
    }
}
