using Hardcodet.Wpf.TaskbarNotification;
using NHotkey;
using NHotkey.Wpf;
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using TranSnowCasement.Services;

namespace TranSnowCasement
{
    public partial class App : Application
    {
        private TaskbarIcon? _notifyIcon;
        private ConfigService _configService = null!;
        private Icon? _trayIcon;
        private SingleInstanceCoordinator? _singleInstanceCoordinator;
        internal ConfigService ConfigService => _configService;

        protected override async void OnStartup(StartupEventArgs e)
        {
            _singleInstanceCoordinator = new SingleInstanceCoordinator();
            if (!_singleInstanceCoordinator.TryAcquirePrimaryInstance())
            {
                _singleInstanceCoordinator.RequestActivation();
                _singleInstanceCoordinator.Dispose();
                _singleInstanceCoordinator = null;
                Shutdown();
                return;
            }

            base.OnStartup(e);
            try
            {
                _configService = ConfigService.Default;
            }
            catch (InvalidDataException ex)
            {
                MessageBox.Show(ex.Message, "TranSnow Casement", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
                return;
            }

            while (!string.IsNullOrEmpty(_configService.EnvironmentReadError))
            {
                var result = MessageBox.Show(
                    $"{_configService.EnvironmentReadError}\n\n请修复或还原此文件。选择「确定」重新读取，或选择「取消」退出。",
                    "TranSnow Casement", MessageBoxButton.OKCancel, MessageBoxImage.Warning);
                if (result != MessageBoxResult.OK)
                {
                    Shutdown();
                    return;
                }

                _configService.LoadConfig();
            }

            await Task.Run(() => _configService.EnsureDatabaseReady(out _));
            if (_singleInstanceCoordinator == null) return;
            _singleInstanceCoordinator.StartActivationListener(() =>
                Dispatcher.BeginInvoke(ActivateMostRecentWindow));

            LocalizationService.Apply(_configService.CurrentConfig.AppLanguage);
            ThemeService.ApplyPrism(_configService.CurrentConfig);

            // Initialize Tray Icon
            _trayIcon = LoadTrayIcon();
            _notifyIcon = new TaskbarIcon
            {
                Icon = _trayIcon ?? SystemIcons.Application,
                ToolTipText = "TranSnow Casement"
            };
            
            // Context Menu
            var contextMenu = new System.Windows.Controls.ContextMenu();
            var openItem = new System.Windows.Controls.MenuItem { Header = _configService.CurrentConfig.AppLanguage == "en-US" ? "Open Translator" : "打开雪窗译" };
            openItem.Click += (s, args) => ShowMainWindow();
            contextMenu.Items.Add(openItem);

            var exitItem = new System.Windows.Controls.MenuItem { Header = _configService.CurrentConfig.AppLanguage == "en-US" ? "Exit" : "退出" };
            exitItem.Click += (s, args) => Shutdown();
            contextMenu.Items.Add(exitItem);

            _notifyIcon.ContextMenu = contextMenu;
            _notifyIcon.TrayMouseDoubleClick += (s, args) => ShowMainWindow();

            RegisterHotkeyFromConfig();
            _ = Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(ShowMainWindow));
        }

        private void OnShowHotkeyPressed(object? sender, HotkeyEventArgs e)
        {
            ToggleMainWindow();
        }

        private void ShowMainWindow()
        {
            if (MainWindow == null)
            {
                MainWindow = new MainWindow(_configService);
            }

            BringWindowToFront(MainWindow);
        }

        private void ToggleMainWindow()
        {
            if (MainWindow == null)
            {
                MainWindow = new MainWindow(_configService);
            }

            if (MainWindow.IsVisible && MainWindow.WindowState != WindowState.Minimized && MainWindow.IsActive)
            {
                MainWindow.Hide();
                return;
            }

            BringWindowToFront(MainWindow);
        }

        private void ActivateMostRecentWindow()
        {
            var window = GetMostRecentVisibleWindow();
            if (window == null)
            {
                ShowMainWindow();
                return;
            }

            BringWindowToFront(window);
        }

        private Window? GetMostRecentVisibleWindow()
        {
            foreach (Window window in Windows)
            {
                if (window.IsActive && window.IsVisible)
                {
                    return window;
                }
            }

            for (var i = Windows.Count - 1; i >= 0; i--)
            {
                var window = Windows[i];
                if (window.IsVisible)
                {
                    return window;
                }
            }

            return MainWindow;
        }

        private static void BringWindowToFront(Window window)
        {
            if (!window.IsVisible)
            {
                window.Show();
            }

            if (window.WindowState == WindowState.Minimized)
            {
                window.WindowState = WindowState.Normal;
            }

            window.Activate();
            window.Focus();

            var handle = new WindowInteropHelper(window).Handle;
            if (handle != IntPtr.Zero)
            {
                NativeMethods.ShowWindow(handle, NativeMethods.SwRestore);
                NativeMethods.SetForegroundWindow(handle);
            }

            window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (!window.IsVisible || window.Dispatcher.HasShutdownStarted)
                {
                    return;
                }

                window.Activate();
                var loadedHandle = new WindowInteropHelper(window).Handle;
                if (loadedHandle != IntPtr.Zero)
                {
                    NativeMethods.SetForegroundWindow(loadedHandle);
                }
            }));
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _notifyIcon?.Dispose();
            _trayIcon?.Dispose();
            try
            {
                HotkeyManager.Current.Remove("ShowTranslator");
            }
            catch
            {
            }
            _singleInstanceCoordinator?.Dispose();
            base.OnExit(e);
        }

        public bool TryUpdateHotkey(string keyText, ModifierKeys modifiers, bool enabled, out string error)
        {
            var key = ParseKey(keyText);
            return TryRegisterHotkey(key, modifiers, enabled, out error);
        }

        private void RegisterHotkeyFromConfig()
        {
            var config = _configService.CurrentConfig;
            var modifiers = ParseModifiers(config.HotkeyModifiers);
            var key = ParseKey(config.HotkeyKey);
            if (!TryRegisterHotkey(key, modifiers, config.HotkeyEnabled, out var error))
            {
                MessageBox.Show(error, "TranSnow Casement", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private bool TryRegisterHotkey(Key key, ModifierKeys modifiers, bool enabled, out string error)
        {
            error = string.Empty;
            try
            {
                try
                {
                    HotkeyManager.Current.Remove("ShowTranslator");
                }
                catch
                {
                }

                if (!enabled)
                {
                    return true;
                }

                HotkeyManager.Current.AddOrReplace("ShowTranslator", key, modifiers, OnShowHotkeyPressed);
                return true;
            }
            catch (Exception ex)
            {
                error = $"快捷键注册失败：{ex.Message}";
                return false;
            }
        }

        private static ModifierKeys ParseModifiers(string? value)
        {
            var modifiers = ModifierKeys.None;
            if (string.IsNullOrWhiteSpace(value))
            {
                return modifiers;
            }

            if (value.Contains("Ctrl", StringComparison.OrdinalIgnoreCase)) modifiers |= ModifierKeys.Control;
            if (value.Contains("Alt", StringComparison.OrdinalIgnoreCase)) modifiers |= ModifierKeys.Alt;
            if (value.Contains("Shift", StringComparison.OrdinalIgnoreCase)) modifiers |= ModifierKeys.Shift;
            if (value.Contains("Win", StringComparison.OrdinalIgnoreCase)) modifiers |= ModifierKeys.Windows;
            return modifiers;
        }

        private static Key ParseKey(string? keyText)
        {
            if (!string.IsNullOrWhiteSpace(keyText) && Enum.TryParse(keyText, true, out Key key))
            {
                return key;
            }
            return Key.S;
        }

        private Icon? LoadTrayIcon()
        {
            try
            {
                var resource = GetResourceStream(new Uri("pack://application:,,,/icon.ico"));
                if (resource?.Stream == null)
                {
                    return null;
                }

                using var memory = new MemoryStream();
                resource.Stream.CopyTo(memory);
                var bytes = memory.ToArray();
                if (bytes.Length == 0)
                {
                    return null;
                }

                var hash = ComputeHash(bytes);
                EnsurePngIcon(bytes, hash);
                UpdateIconHash(hash);

                using var iconStream = new MemoryStream(bytes);
                using var icon = new Icon(iconStream);
                return (Icon)icon.Clone();
            }
            catch
            {
                return null;
            }
        }

        private static string ComputeHash(byte[] bytes)
        {
            using var sha256 = SHA256.Create();
            var hashBytes = sha256.ComputeHash(bytes);
            return Convert.ToHexString(hashBytes);
        }

        private void UpdateIconHash(string hash)
        {
            var config = _configService.CurrentConfig;
            if (string.IsNullOrWhiteSpace(config.IconHash))
            {
                config.IconHash = hash;
                _configService.SaveConfig();
                return;
            }

            if (!string.Equals(config.IconHash, hash, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show("图标文件发生变化或可能已损坏，请确认 icon.ico 完整性。", "TranSnow Casement", MessageBoxButton.OK, MessageBoxImage.Warning);
                config.IconHash = hash;
                _configService.SaveConfig();
            }
        }

        private static void EnsurePngIcon(byte[] bytes, string hash)
        {
            try
            {
                var folder = Path.Combine(Path.GetTempPath(), "TranSnow Casement");
                Directory.CreateDirectory(folder);
                var pngPath = Path.Combine(folder, $"icon_{hash}.png");
                if (File.Exists(pngPath))
                {
                    return;
                }

                using var iconStream = new MemoryStream(bytes);
                using var icon = new Icon(iconStream);
                using var bitmap = icon.ToBitmap();
                bitmap.Save(pngPath, ImageFormat.Png);
            }
            catch
            {
            }
        }

        private static class NativeMethods
        {
            public const int SwRestore = 9;

            [System.Runtime.InteropServices.DllImport("user32.dll")]
            public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

            [System.Runtime.InteropServices.DllImport("user32.dll")]
            public static extern bool SetForegroundWindow(IntPtr hWnd);
        }
    }
}
