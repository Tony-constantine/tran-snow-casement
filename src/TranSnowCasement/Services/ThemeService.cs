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
        private static int _pair;
        private static int _opacity = 68;
        private static int _size = 17;
        private static bool _mountains = true;
        private static bool _still;
        private static ShadowOptions _shadows = new();
        public static void PreviewShadows(ShadowOptions options)
        {
            _shadows = options.Normalized();
            if (Application.Current is { } app)
                SetShadows(app.Resources, UseDarkPalette(_appThemeMode));
        }

        private static void SetShadows(ResourceDictionary resources, bool dark)
        {
            var p = Schemes[2 * _pair + (dark ? 1 : 0)];
            Color C(string value) => (Color)ColorConverter.ConvertFromString(value);
            resources["AppShadows"] = new ShadowPalette(_shadows, dark, C(p.Text), C(p.Accent), C(p.Fill), C(p.Deep));
            // Strength changes only invalidate shadow drawings, never rebuild the window layout.
            if (resources["LayeredShadowsActive"] is bool active && active == _shadows.Layered) return;
            resources["LayeredShadowsActive"] = _shadows.Layered;
            // Restore the original effects only when switching back to the classic presentation.
            resources["ClassicSwap"] = Classic("#26366B",7,2,.13,270);
            resources["ClassicAction"] = Classic("#5147CB",13,4,.22,270);
            resources["ClassicLayout"] = Classic("#000000",22,0,.18,315);
            resources["ClassicCalendar"] = Classic("#000000",18,2,.25,315);
            resources["ShellInset"] = _shadows.Layered ? new Thickness(10,5,10,14) : new Thickness(0);

            System.Windows.Media.Effects.Effect? Classic(string color, double blur, double depth, double opacity, double direction)
            {
                if (_shadows.Layered) return null;
                var effect = new System.Windows.Media.Effects.DropShadowEffect {
                    Color=C(color), BlurRadius=blur, ShadowDepth=depth, Opacity=opacity, Direction=direction };
                effect.Freeze();
                return effect;
            }
        }

        public static bool FollowLight { get; private set; }
        public static bool Motion => !_still && SystemParameters.ClientAreaAnimation;
        private record Prism(string Bg, string Rail, string Card, string Hover, string Selected, string Text,
            string Muted, string Line, string Accent, string Fill, string Sky, string Air, string Haze, string Peak, string Deep);
        private static readonly Prism[] Schemes =
        {
            new("#f1f4fc", "#e6ebfa", "#fcfdff", "#eff2ff", "#e2e8ff", "#1b243c", "#54617d", "#dce2f1", "#5253cd", "#605bda", "#779bea", "#c1cafa", "#ffe5db", "#657bc5", "#283e89"),
            new("#161b2b", "#1a2036", "#20263b", "#2a314c", "#343c62", "#f1f3ff", "#b4bfda", "#343c56", "#bcbaff", "#b4b1ff", "#11173f", "#464797", "#dc99ad", "#333a79", "#090e2b"),
            new("#f7f1e4", "#eee4d0", "#fffbf2", "#f8ecd6", "#f6e0c2", "#38291f", "#71604e", "#e6dac4", "#934516", "#97421a", "#d09b6b", "#f5cb8f", "#fff0c9", "#b47b56", "#613b2d"),
            new("#1c1918", "#241e1c", "#2c2522", "#3b2e28", "#543326", "#fff2df", "#d2bbaa", "#493a31", "#ffa678", "#ff985e", "#24191d", "#89352b", "#ff9b4b", "#873634", "#230f15"),
            new("#edf5ef", "#d9eae2", "#f9fffb", "#e4f3e9", "#cbeadf", "#143932", "#4c685d", "#cce2d8", "#086857", "#096353", "#639f97", "#b5d9c2", "#fff5d0", "#468480", "#123e40"),
            new("#081c21", "#0b252b", "#102e32", "#163d41", "#144d4d", "#e0fff6", "#a4cac6", "#25464a", "#70ebce", "#68dfbb", "#041b29", "#086267", "#6bf8ae", "#125161", "#031720"),
            new("#faf0f1", "#f6e1e5", "#fffafb", "#fae7ec", "#f9d7e1", "#41232e", "#805766", "#eed7df", "#a42e57", "#a93058", "#c87d99", "#f6baba", "#ffe6c9", "#ae6683", "#552844"),
            new("#211420", "#301a2b", "#392233", "#482e41", "#5d3047", "#ffeff5", "#dbb8cd", "#56354a", "#ffa6cb", "#f899b8", "#30142d", "#77345c", "#ea8794", "#652945", "#220f24"),
        };

        public static void ApplyPrism(AppConfig config)
        {
            _shadows = config.Shadows.Normalized();
            Preview(config.ThemeMode, config.PrismPair, config.GlassOpacity, config.ShowMountains, config.ReduceMotion, config.ReadingSize, config.FollowLight);
        }

        public static void Preview(string mode, int pair, int opacity, bool mountains, bool still, int size, bool followLight = false)
        {
            _pair = Math.Clamp(pair, 0, 3);
            _opacity = Math.Clamp(opacity, 35, 100);
            _size = Math.Clamp(size, 14, 24);
            _mountains = mountains;
            _still = still;
            FollowLight = followLight;
            Apply(mode);
        }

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
            if (ReferenceEquals(resources, Application.Current?.Resources)) SetShadows(resources, isDark);
            foreach (var (name, light, dark) in Palette)
            {
                SetBrush(resources, name, isDark ? dark : light);
            }

            var p = Schemes[2 * _pair + (isDark ? 1 : 0)];
            foreach (var (name, color) in new (string, string)[]
            {
                ("Surface",p.Bg), ("Card",p.Card), ("Control",p.Card), ("Popup",p.Card), ("SoftCard",p.Rail),
                ("Stroke",p.Line), ("Text",p.Text), ("MutedText",p.Muted), ("FaintText",p.Muted),
                ("Hover",p.Hover), ("Pressed",p.Selected), ("AccentSoft",p.Selected), ("Accent",p.Accent),
                ("AccentSolid",p.Fill), ("AccentSolidHover",p.Accent), ("AccentSolidPressed",p.Accent),
                ("OnAccent",isDark ? p.Bg : "#FFFFFF"), ("SelectedStroke",p.Accent),
                ("Peak",p.Peak), ("Deep",p.Deep), ("WindowStroke",isDark ? "#48FFFFFF" : "#DEFFFFFF")
            }) SetBrush(resources, "App" + name + "Brush", color);
            Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
            resources["AppSkyBrush"] = new LinearGradientBrush(new GradientStopCollection {
                new(C(p.Sky),0), new(C(p.Air),.52), new(C(p.Haze),1)
            }, 90);
            resources["AppGlassBrush"] = new SolidColorBrush(C(p.Rail)) { Opacity = _mountains ? _opacity / 100d : 1 };
            resources["AppTintBrush"] = new SolidColorBrush(C(p.Card)) { Opacity = isDark ? .78 : .68 };
            resources["AppResultStrokeBrush"] = new SolidColorBrush(C(p.Accent)) { Opacity = .46 };
            resources["AppArtOpacity"] = _mountains ? (isDark ? .16 : .085) : 0d;
            resources["ReadingSize"] = (double)_size;
            resources["ReadingLine"] = _size * 1.72;
            resources["AppActionBrush"] = new LinearGradientBrush(C(p.Fill), Color.Add(
                Color.Multiply(C(p.Fill), .83f), Color.Multiply(C(p.Haze), .17f)), 20);
            // Native WPF surfaces such as Calendar use system brush keys for selection and focus.
            resources[SystemColors.WindowBrushKey] = resources["AppPopupBrush"];
            resources[SystemColors.WindowTextBrushKey] = resources["AppTextBrush"];
            resources[SystemColors.ControlBrushKey] = resources["AppControlBrush"];
            resources[SystemColors.ControlTextBrushKey] = resources["AppTextBrush"];
            resources[SystemColors.HighlightBrushKey] = resources["AppAccentSolidBrush"];
            resources[SystemColors.HighlightTextBrushKey] = resources["AppOnAccentBrush"];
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
