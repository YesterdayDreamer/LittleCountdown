using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace LittleCountdown
{
    internal static class NativeMethods
    {
        internal const int GWL_EXSTYLE = -20;
        internal const int GWL_STYLE = -16;
        internal const int WS_EX_TOOLWINDOW = 0x00000080;
        internal const long WS_CHILD = 0x40000000L;
        internal const long WS_POPUP = 0x80000000L;
        internal const uint SMTO_NORMAL = 0x0000;
        internal const uint SW_SHOWNOACTIVATE = 4;
        internal const uint SW_RESTORE = 9;
        internal const uint SWP_NOSIZE = 0x0001;
        internal const uint SWP_NOMOVE = 0x0002;
        internal const uint SWP_NOZORDER = 0x0004;
        internal const uint SWP_NOACTIVATE = 0x0010;
        internal const uint SWP_FRAMECHANGED = 0x0020;
        internal const uint SWP_SHOWWINDOW = 0x0040;

        internal delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        internal struct RECT
        {
            internal int Left;
            internal int Top;
            internal int Right;
            internal int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct POINT
        {
            internal int X;
            internal int Y;
        }

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern IntPtr FindWindow(string className, string windowName);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string className, string windowName);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern IntPtr SetParent(IntPtr child, IntPtr newParent);

        [DllImport("user32.dll")]
        internal static extern IntPtr GetParent(IntPtr hwnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindowVisible(IntPtr hwnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsIconic(IntPtr hwnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ShowWindow(IntPtr hwnd, uint command);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetForegroundWindow(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ScreenToClient(IntPtr hwnd, ref POINT point);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        internal static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam,
            uint flags, uint timeout, out IntPtr result);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        internal static extern int GetWindowLong32(IntPtr hwnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        internal static extern int SetWindowLong32(IntPtr hwnd, int index, int newStyle);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        internal static extern IntPtr GetWindowLongPtr64(IntPtr hwnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        internal static extern IntPtr SetWindowLongPtr64(IntPtr hwnd, int index, IntPtr newStyle);

        internal static IntPtr GetWindowLongPtr(IntPtr hwnd, int index)
        {
            return IntPtr.Size == 8 ? GetWindowLongPtr64(hwnd, index) : new IntPtr(GetWindowLong32(hwnd, index));
        }

        internal static void SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value)
        {
            if (IntPtr.Size == 8) SetWindowLongPtr64(hwnd, index, value);
            else SetWindowLong32(hwnd, index, value.ToInt32());
        }
    }

    public sealed class DesktopHost
    {
        private IntPtr _windowHandle;
        private IntPtr _desktopHandle;
        private int _screenLeft;
        private int _screenTop;
        private int _screenWidth;
        private int _screenHeight;
        private bool _hasScreenBounds;
        private DesktopVisibilityGuard _visibilityGuard;
        private DateTime? _nextAttach;
        internal bool AttachmentRetryDue { get { return _nextAttach.HasValue && DateTime.UtcNow >= _nextAttach.Value; } }

        public bool IsEmbedded { get; private set; }
        public bool HiddenToTray { get; set; }
        public bool IsShowing
        {
            get { return !HiddenToTray && HasLiveWindowHandle && NativeMethods.IsWindowVisible(_windowHandle) && !NativeMethods.IsIconic(_windowHandle); }
        }
        public bool HasLiveWindowHandle { get { return _windowHandle != IntPtr.Zero && NativeMethods.IsWindow(_windowHandle); } }
        public long WindowHandleValue { get { return _windowHandle.ToInt64(); } }

        public void PrepareWindow(Window window)
        {
            _windowHandle = new WindowInteropHelper(window).EnsureHandle();
            IntPtr style = NativeMethods.GetWindowLongPtr(_windowHandle, NativeMethods.GWL_EXSTYLE);
            long value = style.ToInt64() | NativeMethods.WS_EX_TOOLWINDOW;
            NativeMethods.SetWindowLongPtr(_windowHandle, NativeMethods.GWL_EXSTYLE, new IntPtr(value));
            if (_visibilityGuard == null) _visibilityGuard = new DesktopVisibilityGuard(window, this);
        }

        public void CopyDiagnostics()
        {
            string result = typeof(DesktopHost).Assembly.GetName().Name + " " +
                typeof(DesktopHost).Assembly.GetName().Version + Environment.NewLine +
                "embedded=" + IsEmbedded + " hiddenToTray=" + HiddenToTray +
                " desktopManager=" + DesktopEnvironment.IsThirdPartyDesktopActive() + Environment.NewLine +
                (_visibilityGuard == null ? "No window" : _visibilityGuard.Summary(_windowHandle));
            try
            {
                Clipboard.SetText(result);
                MessageBox.Show("已复制窗口状态与最近一次恢复结果。不含任务、订阅或文件路径。", "桌面诊断");
            }
            catch (ExternalException) { MessageBox.Show(result, "桌面诊断 · 剪贴板正忙"); }
        }

        public bool Embed(Window window)
        {
            _nextAttach = null;
            if (!HasLiveWindowHandle) PrepareWindow(window);
            RememberScreenBounds();
            _desktopHandle = FindDesktopHost();
            if (_desktopHandle == IntPtr.Zero || !NativeMethods.IsWindowVisible(_desktopHandle)) return false;
            ApplyParentStyle(true);
            NativeMethods.SetParent(_windowHandle, _desktopHandle);
            IsEmbedded = NativeMethods.GetParent(_windowHandle) == _desktopHandle;
            if (!IsEmbedded)
            {
                AppDiagnostics.Log("Desktop embedding failed. host=" + _desktopHandle.ToInt64() + " error=" + Marshal.GetLastWin32Error());
                ApplyParentStyle(false);
                RestoreScreenBounds();
            }
            else
            {
                PositionEmbeddedWindow();
                NativeMethods.ShowWindow(_windowHandle, NativeMethods.SW_SHOWNOACTIVATE);
                AppDiagnostics.Log("Embedded into desktop host " + _desktopHandle.ToInt64() + ". Coodesker=" + DesktopEnvironment.IsThirdPartyDesktopActive());
            }
            return IsEmbedded;
        }

        public void Detach()
        {
            _nextAttach = null;
            RememberScreenBounds();
            if (_windowHandle != IntPtr.Zero) NativeMethods.SetParent(_windowHandle, IntPtr.Zero);
            if (HasLiveWindowHandle)
            {
                ApplyParentStyle(false);
                RestoreScreenBounds();
            }
            IsEmbedded = false;
            _desktopHandle = IntPtr.Zero;
        }

        public void EnsureEmbedded(Window window)
        {
            if (!HasLiveWindowHandle) PrepareWindow(window);
            if (!IsEmbedded || _desktopHandle == IntPtr.Zero || !NativeMethods.IsWindowVisible(_desktopHandle) || NativeMethods.GetParent(_windowHandle) != _desktopHandle)
            {
                AppDiagnostics.Log("Desktop host changed; preserving screen position and reattaching once.");
                IsEmbedded = false;
                if (!Reembed(window))
                {
                    // Stay usable in floating mode until Explorer has a visible host.
                    _nextAttach = DateTime.UtcNow.AddSeconds(15);
                }
            }
            MakeVisible(window, false);
        }

        public void MakeVisible(Window window, bool activate)
        {
            if (!HasLiveWindowHandle) PrepareWindow(window);
            if (NativeMethods.IsIconic(_windowHandle))
                NativeMethods.ShowWindow(_windowHandle, activate ? NativeMethods.SW_RESTORE : NativeMethods.SW_SHOWNOACTIVATE);
            if (!NativeMethods.IsWindowVisible(_windowHandle) || activate)
                NativeMethods.SetWindowPos(_windowHandle, IntPtr.Zero, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE |
                    NativeMethods.SWP_SHOWWINDOW | (activate ? 0u : NativeMethods.SWP_NOZORDER));
            if (activate && !IsEmbedded) NativeMethods.SetForegroundWindow(_windowHandle);
        }

        private void ApplyParentStyle(bool embedded)
        {
            long style = NativeMethods.GetWindowLongPtr(_windowHandle, NativeMethods.GWL_STYLE).ToInt64();
            if (embedded) style = (style | NativeMethods.WS_CHILD) & ~NativeMethods.WS_POPUP;
            else style = (style | NativeMethods.WS_POPUP) & ~NativeMethods.WS_CHILD;
            NativeMethods.SetWindowLongPtr(_windowHandle, NativeMethods.GWL_STYLE, new IntPtr(style));
            NativeMethods.SetWindowPos(_windowHandle, IntPtr.Zero, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER |
                NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED);
        }

        private void RememberScreenBounds()
        {
            if (!HasLiveWindowHandle || NativeMethods.IsIconic(_windowHandle)) return;
            NativeMethods.RECT rect;
            if (!NativeMethods.GetWindowRect(_windowHandle, out rect)) return;
            _screenLeft = rect.Left;
            _screenTop = rect.Top;
            _screenWidth = Math.Max(1, rect.Right - rect.Left);
            _screenHeight = Math.Max(1, rect.Bottom - rect.Top);
            _hasScreenBounds = true;
        }

        private void PositionEmbeddedWindow()
        {
            if (!IsEmbedded || !_hasScreenBounds || !NativeMethods.IsWindow(_desktopHandle)) return;
            NativeMethods.POINT point = new NativeMethods.POINT { X = _screenLeft, Y = _screenTop };
            if (!NativeMethods.ScreenToClient(_desktopHandle, ref point))
            {
                point.X = 0;
                point.Y = 0;
            }
            NativeMethods.SetWindowPos(_windowHandle, IntPtr.Zero, point.X, point.Y,
                _screenWidth, _screenHeight,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE |
                NativeMethods.SWP_SHOWWINDOW | NativeMethods.SWP_FRAMECHANGED);
        }

        private void RestoreScreenBounds()
        {
            if (!_hasScreenBounds || !HasLiveWindowHandle) return;
            NativeMethods.SetWindowPos(_windowHandle, IntPtr.Zero, _screenLeft, _screenTop,
                _screenWidth, _screenHeight,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE |
                NativeMethods.SWP_SHOWWINDOW | NativeMethods.SWP_FRAMECHANGED);
        }

        public bool Reembed(Window window)
        {
            Detach();
            window.Show();
            return Embed(window);
        }

        private static IntPtr FindDesktopHost()
        {
            IntPtr progman = NativeMethods.FindWindow("Progman", null);
            if (progman == IntPtr.Zero) return IntPtr.Zero;

            IntPtr result;
            NativeMethods.SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero,
                NativeMethods.SMTO_NORMAL, 1000, out result);

            IntPtr worker = IntPtr.Zero;
            NativeMethods.EnumWindows(delegate(IntPtr topHandle, IntPtr lParam)
            {
                IntPtr shellView = NativeMethods.FindWindowEx(topHandle, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (shellView != IntPtr.Zero)
                {
                    worker = NativeMethods.FindWindowEx(IntPtr.Zero, topHandle, "WorkerW", null);
                }
                return worker == IntPtr.Zero;
            }, IntPtr.Zero);

            return worker != IntPtr.Zero ? worker : progman;
        }
    }

    public static class DesktopEnvironment
    {
        public static bool IsThirdPartyDesktopActive()
        {
            return IsRunning("coodesker-x64") || IsRunning("coodesker") || IsRunning("酷呆桌面");
        }

        private static bool IsRunning(string processName)
        {
            try
            {
                Process[] processes = Process.GetProcessesByName(processName);
                bool found = processes.Length > 0;
                foreach (Process process in processes) process.Dispose();
                return found;
            }
            catch { return false; }
        }
    }

    public static class AutoStartManager
    {
        private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        // The two applications have separate identities even when installed side by side.
        private static readonly string ValueName = typeof(AutoStartManager).Assembly.GetName().Name;

        public static bool IsEnabled()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(KeyPath, false))
            {
                return key != null && key.GetValue(ValueName) != null;
            }
        }

        public static void SetEnabled(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath))
            {
                if (enabled)
                {
                    string exe = Process.GetCurrentProcess().MainModule.FileName;
                    key.SetValue(ValueName, "\"" + exe + "\"");
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                }
            }
        }
    }
}
