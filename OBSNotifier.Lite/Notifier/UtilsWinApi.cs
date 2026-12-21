using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace OBSNotifier.Lite
{
    internal static class UtilsWinApi
    {
        public static IntPtr GetHandle(this System.Windows.Window window)
        {
            return new WindowInteropHelper(window).Handle;
        }

        const int WS_EX_TRANSPARENT = 0x20;
        const int WS_EX_NOACTIVATE = 0x08000000;
        const int GWL_EXSTYLE = -20;

        enum DisplayAffinity
        {
            WDA_NONE = 0x00000000,
            WDA_EXCLUDEFROMCAPTURE = 0x00000011,
        }

        const uint SWP_NOMOVE = 0x0002;
        const uint SWP_NOSIZE = 0x0001;
        const uint SWP_NOACTIVATE = 0x0010;
        const uint SWP_NOREDRAW = 0x0008;
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        [DllImport("user32.dll", EntryPoint = "SetWindowPos")]
        static extern bool WA_SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        static extern int WA_SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        static extern int WA_GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowDisplayAffinity")]
        static extern bool WA_SetWindowDisplayAffinity(IntPtr hwnd, DisplayAffinity affinity);

        static void UpdateWindowLong(IntPtr hwnd, bool isEnabled, int updateWith)
        {
            if (isEnabled)
                WA_SetWindowLong(hwnd, GWL_EXSTYLE, WA_GetWindowLong(hwnd, GWL_EXSTYLE) | updateWith);
            else
                WA_SetWindowLong(hwnd, GWL_EXSTYLE, WA_GetWindowLong(hwnd, GWL_EXSTYLE) & ~updateWith);
        }

        public static void SetWindowIgnoreMouse(IntPtr hwnd, bool isEnabled)
        {
            UpdateWindowLong(hwnd, isEnabled, WS_EX_TRANSPARENT);
        }

        public static void SetWindowIgnoreFocus(IntPtr hwnd, bool isEnabled)
        {
            UpdateWindowLong(hwnd, isEnabled, WS_EX_NOACTIVATE);
        }

        public static void SetWindowTopmost(IntPtr hwnd, bool fAlwaysTop)
        {
            WA_SetWindowPos(hwnd, fAlwaysTop ? HWND_TOPMOST : IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOREDRAW);
        }

        public static bool HideWindowFromCapture(IntPtr hwnd, bool isHidden)
        {
            return WA_SetWindowDisplayAffinity(hwnd, isHidden ? DisplayAffinity.WDA_EXCLUDEFROMCAPTURE : DisplayAffinity.WDA_NONE);
        }
    }
}
