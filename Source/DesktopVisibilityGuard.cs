using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace LittleCountdown
{
    // Visibility in WPF, visibility of the HWND and its position relative to
    // the shell are independent. Only a tray action suspends all three checks.
    internal sealed class DesktopVisibilityGuard
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeMethods.RECT Monitor, Work;
            public int Flags;
        }
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromRect(ref NativeMethods.RECT rect, uint flags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint relation);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(NativeMethods.POINT point);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

        private const uint KeepBounds = NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE;
        private const uint Previous = 3, Root = 2, NearestMonitor = 2;
        private readonly Window _window;
        private readonly DesktopHost _host;
        private readonly DispatcherTimer _timer;
        private DateTime _nextLog;
        private bool _checking;
        private DateTime _nextScan;
        private IntPtr _verifyHost;
        private DateTime _verifyAfter;
        private int _attempts;
        private string _lastRecovery = "none";

        internal string Summary(IntPtr hwnd)
        {
            NativeMethods.RECT rect;
            if (!NativeMethods.GetWindowRect(hwnd, out rect)) return "invalid handle";
            IntPtr hit = RootAt(rect, 2, 2);
            // Never include the foreground process name, window title or a path.
            return "visible=" + NativeMethods.IsWindowVisible(hwnd) + " minimized=" + NativeMethods.IsIconic(hwnd) +
                " size=" + (rect.Right-rect.Left) + "x" + (rect.Bottom-rect.Top) +
                " center=" + (hit==hwnd ? "tile" : IsDesktop(hit) ? "desktop" : "other") +
                Environment.NewLine + "shellRepairs=" + _attempts + " last=" + _lastRecovery;
        }

        internal DesktopVisibilityGuard(Window window, DesktopHost host)
        {
            _window = window;
            _host = host;
            _timer = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher);
            _timer.Interval = TimeSpan.FromMilliseconds(750);
            _timer.Tick += Check;
            window.Closed += delegate { _timer.Stop(); };
            _timer.Start();
        }

        private void Log(string reason, IntPtr hwnd)
        {
            if (DateTime.UtcNow < _nextLog) return;
            _nextLog = DateTime.UtcNow.AddSeconds(5);
            AppDiagnostics.Log("Desktop guard " + reason + "; " + Describe(hwnd));
        }

        internal static string Describe(IntPtr hwnd)
        {
            NativeMethods.RECT rect;
            if (!NativeMethods.GetWindowRect(hwnd, out rect)) return "invalid handle";
            return "visible=" + NativeMethods.IsWindowVisible(hwnd) + " iconic=" + NativeMethods.IsIconic(hwnd) +
                " rect=" + rect.Left + "," + rect.Top + "," + rect.Right + "," + rect.Bottom +
                " center=" + ClassName(RootAt(rect, 2, 2));
        }

        private static IntPtr RootAt(NativeMethods.RECT r, int x, int y)
        {
            var point = new NativeMethods.POINT {
                X = r.Left + (r.Right - r.Left) * x / 4,
                Y = r.Top + (r.Bottom - r.Top) * y / 4
            };
            return GetAncestor(WindowFromPoint(point), Root);
        }

        private static string ClassName(IntPtr hwnd)
        {
            var name = new StringBuilder(128);
            if (hwnd != IntPtr.Zero) GetClassName(hwnd, name, name.Capacity);
            return name.ToString();
        }

        private static bool IsDesktop(IntPtr hwnd)
        {
            string name = ClassName(hwnd);
            return name == "WorkerW" || name == "Progman" || name == "SHELLDLL_DefView";
        }

        // Transparent parts of a tile can hit-test through to the desktop.
        // Verify actual Z order before trying to insert just above that host.
        private static bool IsAbove(IntPtr candidate, IntPtr hwnd)
        {
            for (int i = 0; i < 1024; ++i)
            {
                hwnd = GetWindow(hwnd, Previous);
                if (hwnd == IntPtr.Zero) return false;
                if (hwnd == candidate) return true;
            }
            return false;
        }

        private static IntPtr SafePredecessor(IntPtr hwnd)
        {
            IntPtr previous = GetWindow(hwnd, Previous);
            // Never cross into the always-on-top band via an adjacent HWND.
            if (previous != IntPtr.Zero && (NativeMethods.GetWindowLongPtr(previous, NativeMethods.GWL_EXSTYLE).ToInt64() & 8) != 0)
                return IntPtr.Zero;
            return previous;
        }

        private void RaiseAboveShell(IntPtr hwnd, IntPtr shell)
        {
            IntPtr after = SafePredecessor(shell);
            if (after == hwnd) return;
            bool ok = NativeMethods.SetWindowPos(hwnd, after, 0, 0, 0, 0, KeepBounds);
            if (ok) _window.InvalidateVisual();
            _attempts++;
            _verifyHost = shell;
            _verifyAfter = DateTime.UtcNow.AddMilliseconds(650);
            _lastRecovery = DateTime.Now.ToString("MM-dd HH:mm:ss") + " " + ClassName(shell) +
                (ok ? " pending" : " failed");
            Log("behind " + ClassName(shell) + " raised=" + (ok && IsAbove(hwnd, shell)), hwnd);
        }

        private void CheckOrder(IntPtr hwnd, NativeMethods.RECT rect)
        {
            if (_verifyHost != IntPtr.Zero && DateTime.UtcNow >= _verifyAfter)
            {
                string result = !NativeMethods.IsWindow(_verifyHost) ? "host changed" :
                    IsAbove(hwnd, _verifyHost) ? "above shell" : "still behind shell";
                _lastRecovery = DateTime.Now.ToString("MM-dd HH:mm:ss") + " " + result;
                if (result != "above shell") Log("verify " + result, hwnd);
                _verifyHost = IntPtr.Zero;
            }
            InspectOrder(hwnd, rect);
        }

        private void InspectOrder(IntPtr hwnd, NativeMethods.RECT rect)
        {
            IntPtr last = IntPtr.Zero;
            for (int i = 0; i < 5; ++i)
            {
                IntPtr root = RootAt(rect, i == 0 ? 2 : i % 2 == 1 ? 1 : 3, i == 0 ? 2 : i <= 2 ? 1 : 3);
                if (root == hwnd) return;
                if (root == IntPtr.Zero || root == last) continue;
                last = root;
                if (!IsDesktop(root)) continue;
                if (!IsAbove(root, hwnd)) continue;
                RaiseAboveShell(hwnd, root);
                return;
            }

            // A full-size ordinary window can mask every probe while Explorer
            // rearranges the desktop. Stay below that app, even during repair.
            if (DateTime.UtcNow < _nextScan) return;
            _nextScan = DateTime.UtcNow.AddSeconds(5);
            IntPtr above = hwnd;
            for (int i = 0; i < 256; i++)
            {
                above = GetWindow(above, Previous);
                if (above == IntPtr.Zero) break;
                if (!NativeMethods.IsWindowVisible(above) || !IsDesktop(above)) continue;
                NativeMethods.RECT bounds;
                if (!NativeMethods.GetWindowRect(above, out bounds) ||
                    bounds.Left >= rect.Right || bounds.Top >= rect.Bottom ||
                    bounds.Right <= rect.Left || bounds.Bottom <= rect.Top) continue;
                int cloaked;
                if (DwmGetWindowAttribute(above, 14, out cloaked, 4) == 0 && cloaked != 0) continue;
                if (IsAbove(above, hwnd)) RaiseAboveShell(hwnd, above);
                return;
            }
        }

        // GetWindowRect and rcWork are in the same coordinate space, including
        // negative virtual-screen origins. Never mix WPF DIPs and screen pixels.
        internal static bool EnsureOnScreen(IntPtr hwnd, bool manual)
        {
            NativeMethods.RECT r;
            if (NativeMethods.IsIconic(hwnd) || !NativeMethods.GetWindowRect(hwnd, out r)) return false;
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetMonitorInfo(MonitorFromRect(ref r, NearestMonitor), ref info)) return false;
            var area = info.Work;
            int width = r.Right - r.Left, height = r.Bottom - r.Top;
            if (width <= 0 || height <= 0 || area.Right <= area.Left || area.Bottom <= area.Top) return false;
            if (!manual && Math.Min(area.Right, r.Right) - Math.Max(area.Left, r.Left) >= Math.Min(width, 100) &&
                Math.Min(area.Bottom, r.Bottom) - Math.Max(area.Top, r.Top) >= Math.Min(height, 80)) return false;
            int x = Math.Max(area.Left, Math.Min(r.Left, area.Right - width));
            int y = Math.Max(area.Top, Math.Min(r.Top, area.Bottom - height));
            if (x == r.Left && y == r.Top) return false;
            return NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }

        private void Check(object sender, EventArgs args)
        {
            if (_checking || _host.HiddenToTray || !_timer.IsEnabled || _window.Dispatcher.HasShutdownStarted) return;
            _checking = true;
            try
            {
                if (!_window.IsVisible || !_host.HasLiveWindowHandle)
                {
                    if (!_host.HasLiveWindowHandle) _window.Hide();
                    _window.Show();
                    if (!_host.HasLiveWindowHandle) _host.PrepareWindow(_window);
                }
                IntPtr hwnd = new IntPtr(_host.WindowHandleValue);
                if (_host.IsEmbedded || _host.AttachmentRetryDue)
                {
                    _host.EnsureEmbedded(_window);
                    if (_host.IsEmbedded) return;
                }
                int cloaked;
                // Respect windows on other virtual desktops.
                if (DwmGetWindowAttribute(hwnd, 14, out cloaked, 4) == 0 && cloaked != 0) return;
                if (NativeMethods.IsIconic(hwnd) || !NativeMethods.IsWindowVisible(hwnd))
                {
                    bool iconic = NativeMethods.IsIconic(hwnd);
                    // Minimization changes Z order before the guard runs. Restore
                    // below ordinary apps, then repair the shell boundary below.
                    _host.MakeVisible(_window, false);
                    if (iconic && !_window.Topmost)
                        NativeMethods.SetWindowPos(hwnd, new IntPtr(1), 0, 0, 0, 0, KeepBounds);
                    Log(iconic ? "minimized" : "native hidden", hwnd);
                }
                if (GetAsyncKeyState(1) < 0 || NativeMethods.IsIconic(hwnd)) return;
                if (EnsureOnScreen(hwnd, false)) Log("moved onto monitor", hwnd);
                NativeMethods.RECT rect;
                if (!_window.Topmost && NativeMethods.GetWindowRect(hwnd, out rect)) CheckOrder(hwnd, rect);
            }
            catch (InvalidOperationException ex)
            {
                Log("window transition: " + ex.Message, new IntPtr(_host.WindowHandleValue));
            }
            finally { _checking = false; }
        }
    }
}
