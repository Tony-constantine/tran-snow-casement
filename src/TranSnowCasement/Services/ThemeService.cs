using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using TranSnowCasement.Models;

namespace TranSnowCasement.Services
{
    public static class ThemeService
    {
        private const string ThemeModeResourceKey = "TranSnowCasementThemeMode";
        private static AppThemeMode _appThemeMode;
        private static Application? _subscribedApp;

        private static readonly (string Name, string Light, string Dark)[] Palette =
        {
            ("AppSurfaceBrush", "#F7F8FA", "#191E29"),
            ("AppCardBrush", "#FFFFFF", "#202633"),
            ("AppSoftCardBrush", "#EFF2F6", "#171C27"),
            ("AppControlBrush", "#FFFFFF", "#171D28"),
            ("AppPopupBrush", "#FFFFFF", "#252D3D"),
            ("AppStrokeBrush", "#DBE2EB", "#343D50"),
            ("AppStrokeStrongBrush", "#C1CCDA", "#556179"),
            ("AppWindowStrokeBrush", "#D0D9E4", "#384355"),
            ("AppSelectedStrokeBrush", "#7B9BE2", "#7595D9"),
            ("AppTextBrush", "#182235", "#EDF1FA"),
            ("AppMutedTextBrush", "#4D5B70", "#B3BFD3"),
            ("AppFaintTextBrush", "#59687C", "#9EACC3"),
            ("AppAccentBrush", "#214FBD", "#ADC9FF"),
            ("AppAccentSolidBrush", "#2457CF", "#3962CC"),
            ("AppAccentSolidHoverBrush", "#1C48B2", "#3257BB"),
            ("AppAccentSolidPressedBrush", "#153E9F", "#2C4A9F"),
            ("AppAccentSoftBrush", "#E8EFFF", "#2A3B60"),
            ("AppHoverBrush", "#EDF2FA", "#2A3346"),
            ("AppPressedBrush", "#E1EAFA", "#32405A"),
            ("AppSuccessBrush", "#15803D", "#56D789"),
            ("AppSuccessSoftBrush", "#ECFDF3", "#10281D"),
            ("AppSuccessStrokeBrush", "#BBF7D0", "#2B5A40"),
            ("AppDangerBrush", "#BE123C", "#FF8FA3"),
            ("AppDangerSoftBrush", "#FFF1F2", "#2B1520"),
            ("AppDangerStrokeBrush", "#FFCCD5", "#66303F"),
            ("AppDangerHoverBrush", "#FFE4E6", "#3A1C29"),
            ("AppWarningBrush", "#92400E", "#FCD34D"),
            ("AppWarningSoftBrush", "#FFFBEB", "#292110"),
            ("AppWarningStrokeBrush", "#FDE68A", "#66521E"),
            ("AppSwitchOffBrush", "#CBD5E1", "#33455F"),
            ("AppSelectionBrush", "#C2D7FF", "#665E97F5"),
            ("AppScrollThumbBrush", "#C7D2E0", "#31435F"),
            ("AppThumbTrackBrush", "#93A3B8", "#55688C"),
            ("AppPreviewFillBrush", "#F7F9FC", "#0E1728"),
            ("AppPreviewStrokeBrush", "#C3CEDD", "#33476A"),
            ("AppPreviewBarBrush", "#CBD5E1", "#3D5378"),
            ("AppPreviewBarStrongBrush", "#94A3B8", "#64789C")
        };

        public static AppThemeMode Parse(string? value)
        {
            return Enum.TryParse(value, true, out AppThemeMode mode) ? mode : AppThemeMode.System;
        }

        public static void Apply(string? themeMode)
        {
            Apply(Parse(themeMode));
        }

        public static void Apply(AppThemeMode mode)
        {
            if (Application.Current is not { } app)
            {
                return;
            }

            _appThemeMode = mode;
            if (!ReferenceEquals(_subscribedApp, app))
            {
                _subscribedApp = app;
                SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
                app.Exit += OnApplicationExit;
            }

            ApplyToResources(app.Resources, UseDarkPalette(mode));

            foreach (Window window in app.Windows)
            {
                ApplyToWindow(window, mode);
            }
        }

        public static void ApplyTo(Window window, string? themeMode)
        {
            ApplyToWindow(window, Parse(themeMode));
        }

        private static void OnApplicationExit(object? sender, ExitEventArgs e)
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            _subscribedApp = null;
        }

        private static void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
        {
            if (_subscribedApp is not { Dispatcher.HasShutdownStarted: false } app ||
                e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle))
            {
                return;
            }

            app.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_appThemeMode == AppThemeMode.System)
                {
                    ApplyToResources(app.Resources, IsSystemDark());
                }

                foreach (Window window in app.Windows)
                {
                    if (window.Resources[ThemeModeResourceKey] is AppThemeMode.System)
                    {
                        ApplyToWindow(window, AppThemeMode.System);
                    }
                }
            }));
        }

        private static bool UseDarkPalette(AppThemeMode mode) =>
            mode == AppThemeMode.Dark || (mode == AppThemeMode.System && IsSystemDark());

        private static void ApplyToWindow(Window window, AppThemeMode mode)
        {
            var isDark = UseDarkPalette(mode);
            window.Resources[ThemeModeResourceKey] = mode;
            ApplyToResources(window.Resources, isDark);
            if (window.WindowStyle != WindowStyle.None && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            {
                window.SourceInitialized -= WindowSourceInitialized;
                var handle = new WindowInteropHelper(window).Handle;
                if (handle != IntPtr.Zero)
                {
                    SetCaptionPalette(handle, window, isDark);
                }
                else
                {
                    window.SourceInitialized += WindowSourceInitialized;
                }
            }
        }

        private static void ApplyToResources(ResourceDictionary resources, bool isDark)
        {
            resources["TranSnowUsesDarkPalette"] = isDark;
            foreach (var (name, light, dark) in Palette)
            {
                SetBrush(resources, name, isDark ? dark : light);
            }

            // Native WPF surfaces such as Calendar use system brush keys for selection and focus.
            resources[SystemColors.WindowBrushKey] = resources["AppPopupBrush"];
            resources[SystemColors.WindowTextBrushKey] = resources["AppTextBrush"];
            resources[SystemColors.ControlBrushKey] = resources["AppControlBrush"];
            resources[SystemColors.ControlTextBrushKey] = resources["AppTextBrush"];
            resources[SystemColors.HighlightBrushKey] = resources["AppAccentSolidBrush"];
            resources[SystemColors.HighlightTextBrushKey] = Brushes.White;
        }

        private static void WindowSourceInitialized(object? sender, EventArgs e)
        {
            if (sender is Window window)
            {
                window.SourceInitialized -= WindowSourceInitialized;
                SetCaptionPalette(new WindowInteropHelper(window).Handle, window,
                    window.Resources["TranSnowUsesDarkPalette"] is true);
            }
        }

        private static void SetCaptionPalette(IntPtr handle, Window window, bool isDark)
        {
            const int immersiveDarkMode = 20;
            const int borderColor = 34;
            const int captionColor = 35;
            const int captionText = 36;
            const uint systemDefault = 0xFFFFFFFF;
            SetAttribute(immersiveDarkMode, isDark ? 1u : 0u);
            SetAttribute(borderColor, isDark ? ToColorRef("AppWindowStrokeBrush") : systemDefault);
            SetAttribute(captionColor, isDark ? ToColorRef("AppSurfaceBrush") : systemDefault);
            SetAttribute(captionText, isDark ? ToColorRef("AppTextBrush") : systemDefault);

            uint ToColorRef(string key)
            {
                var color = ((SolidColorBrush)window.Resources[key]).Color;
                return (uint)(color.R | (color.G << 8) | (color.B << 16));
            }

            void SetAttribute(int attribute, uint value) =>
                DwmSetWindowAttribute(handle, attribute, in value, sizeof(uint));
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, in uint value, int size);

        private static void SetBrush(ResourceDictionary resources, string key, string colorText)
        {
            var color = (Color)ColorConverter.ConvertFromString(colorText);
            if (resources.Contains(key) && resources[key] is SolidColorBrush brush && !brush.IsFrozen)
            {
                brush.Color = color;
                return;
            }

            resources[key] = new SolidColorBrush(color);
        }

        private static bool IsSystemDark()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
            }
            catch
            {
                return false;
            }
        }
    }
}
