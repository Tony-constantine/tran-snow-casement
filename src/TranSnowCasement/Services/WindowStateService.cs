using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace TranSnowCasement.Services
{
    public static class WindowStateService
    {
        private const uint DefaultToPrimary = 1;

        public static void Restore(Window window, AppConfig config)
        {
            if (!config.HasWindowPlacement)
            {
                return;
            }

            FitToWorkArea(window, config.WindowLeft, config.WindowTop, config.WindowWidth, config.WindowHeight);

            if (config.WindowIsMaximized)
            {
                window.WindowState = WindowState.Maximized;
            }
        }

        internal static void ApplyLayoutSize(Window window, double width, double height)
        {
            FitToWorkArea(window, window.Left, window.Top, width, height);
        }

        internal static void FitDialogToWorkArea(Window dialog)
        {
            var anchor = dialog.WindowStartupLocation == WindowStartupLocation.CenterOwner
                ? dialog.Owner ?? dialog
                : dialog;
            var source = PresentationSource.FromVisual(anchor) as HwndSource;
            var monitor = source == null ? IntPtr.Zero : MonitorFromWindow(source.Handle, DefaultToPrimary);
            FitToWorkArea(dialog, dialog.Left, dialog.Top, dialog.Width, dialog.Height,
                GetMonitorWorkArea(source?.CompositionTarget, monitor));
        }

        private static void FitToWorkArea(Window window, double left, double top, double width, double height, Rect? monitorWorkArea = null)
        {
            var workArea = monitorWorkArea ?? GetWorkArea(window, left, top);
            if (workArea.Width <= 0 || workArea.Height <= 0)
            {
                return;
            }

            // On a small, scaled display the working area can be smaller than the normal minimum.
            window.MinWidth = Math.Min(window.MinWidth, workArea.Width);
            window.MinHeight = Math.Min(window.MinHeight, workArea.Height);
            window.Width = FitDimension(width, window.Width, window.MinWidth, Math.Min(window.MaxWidth, workArea.Width));
            window.Height = FitDimension(height, window.Height, window.MinHeight, Math.Min(window.MaxHeight, workArea.Height));
            if (window.WindowState == WindowState.Normal)
            {
                var maxLeft = Math.Max(workArea.Left, workArea.Right - window.Width);
                var maxTop = Math.Max(workArea.Top, workArea.Bottom - window.Height);
                window.Left = Math.Clamp(double.IsFinite(left) ? left : workArea.Left, workArea.Left, maxLeft);
                window.Top = Math.Clamp(double.IsFinite(top) ? top : workArea.Top, workArea.Top, maxTop);
            }
        }

        private static double FitDimension(double saved, double current, double min, double max)
        {
            var requested = double.IsFinite(saved) && saved >= min ? saved : current;
            return Math.Clamp(double.IsFinite(requested) ? requested : min, min, Math.Max(min, max));
        }

        private static Rect GetWorkArea(Window window, double left, double top)
        {
            var target = PresentationSource.FromVisual(window)?.CompositionTarget;
            if (target == null || !double.IsFinite(left) || !double.IsFinite(top))
            {
                return SystemParameters.WorkArea;
            }

            var point = target.TransformToDevice.Transform(new Point(left, top));
            if (point.X < int.MinValue || point.X > int.MaxValue || point.Y < int.MinValue || point.Y > int.MaxValue)
            {
                return SystemParameters.WorkArea;
            }

            var monitor = MonitorFromPoint(new NativePoint { X = (int)Math.Floor(point.X), Y = (int)Math.Floor(point.Y) }, DefaultToPrimary);
            return GetMonitorWorkArea(target, monitor);
        }

        private static Rect GetMonitorWorkArea(CompositionTarget? target, IntPtr monitor)
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (target == null || monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
            {
                return SystemParameters.WorkArea;
            }

            var transform = target.TransformFromDevice;
            return new Rect(
                transform.Transform(new Point(info.WorkArea.Left, info.WorkArea.Top)),
                transform.Transform(new Point(info.WorkArea.Right, info.WorkArea.Bottom)));
        }

        public static void Capture(Window window, AppConfig config)
        {
            if (!window.IsLoaded)
            {
                return;
            }

            config.HasWindowPlacement = true;
            config.WindowIsMaximized = window.WindowState == WindowState.Maximized;

            if (window.WindowState == WindowState.Normal)
            {
                config.WindowLeft = Math.Round(window.Left, 2);
                config.WindowTop = Math.Round(window.Top, 2);
                config.WindowWidth = Math.Round(window.Width, 2);
                config.WindowHeight = Math.Round(window.Height, 2);
            }
        }

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRect MonitorArea;
            public NativeRect WorkArea;
            public uint Flags;
        }
    }
}
