using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace SamsungTabSwitch
{
    internal static class Native
    {
        internal const int KeyDown = 0x100, KeyUp = 0x101, SysKeyDown = 0x104, SysKeyUp = 0x105;
        internal const int Tab = 0x09, Enter = 0x0D, Escape = 0x1B, Shift = 0x10, Control = 0x11;
        internal const int Alt = 0x12, LeftAlt = 0xA4, RightAlt = 0xA5;
        internal const int Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28;
        internal const int InjectedMarker = 0x53425453;
        internal const uint EventForeground = 3, EventDesktop = 0x20;
        internal const uint EventDestroy = 0x8001, EventShow = 0x8002, EventHide = 0x8003, EventName = 0x800C;
        private const int WindowOwner = 4, ExtendedStyle = -20, AppWindow = 0x40000;
        private const int ToolWindow = 0x80, NoActivate = 0x08000000, Cloaked = 14;
        private const int Restore = 9;

        internal delegate IntPtr KeyboardCallback(int code, IntPtr message, IntPtr data);
        internal delegate void ForegroundCallback(IntPtr hook, uint eventId, IntPtr window,
            int objectId, int childId, uint thread, uint time);
        private delegate bool EnumerateCallback(IntPtr window, IntPtr state);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern IntPtr SetWindowsHookEx(int type, KeyboardCallback callback, IntPtr module, uint thread);
        [DllImport("user32.dll")]
        internal static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")]
        internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")]
        internal static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module,
            ForegroundCallback callback, uint process, uint thread, uint flags);
        [DllImport("user32.dll")]
        internal static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")]
        internal static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        internal static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")]
        internal static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr window, uint flags);
        [DllImport("user32.dll")]
        internal static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")]
        internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")]
        private static extern bool ShowWindowAsync(IntPtr window, int command);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumerateCallback callback, IntPtr state);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr window, uint command);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")]
        internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder text, int capacity);
        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int length);
        [DllImport("user32.dll")]
        private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

        internal static bool IsCandidateWindow(IntPtr window)
        {
            if (window == IntPtr.Zero || GetAncestor(window, 2) != window) return false;
            int style = GetWindowLong(window, ExtendedStyle);
            return (style & (ToolWindow | NoActivate)) == 0 &&
                ((style & AppWindow) != 0 || GetWindow(window, WindowOwner) == IntPtr.Zero);
        }

        internal static List<Choice> Windows()
        {
            var windows = new List<Choice>();
            uint ownProcess = (uint)Process.GetCurrentProcess().Id;
            var processes = new Dictionary<uint, string>();
            EnumWindows(delegate(IntPtr window, IntPtr unused)
            {
                if (!IsWindowVisible(window))
                    return true;

                if (!IsCandidateWindow(window))
                    return true;

                int cloaked;
                if (DwmGetWindowAttribute(window, Cloaked, out cloaked, sizeof(int)) == 0 && cloaked != 0)
                    return true;

                var title = new StringBuilder(512);
                if (GetWindowText(window, title, title.Capacity) == 0)
                    return true;

                var className = new StringBuilder(128);
                GetClassName(window, className, className.Capacity);
                if (className.ToString() == "Progman" || className.ToString() == "WorkerW")
                    return true;

                uint process;
                GetWindowThreadProcessId(window, out process);
                if (process == ownProcess || process == 0)
                    return true;

                string name;
                if (!processes.TryGetValue(process, out name))
                {
                    try { using (var app = Process.GetProcessById((int)process)) name = app.ProcessName; }
                    catch (ArgumentException) { name = ""; }
                    catch (InvalidOperationException) { name = ""; }
                    catch (System.ComponentModel.Win32Exception) { name = ""; }
                    processes.Add(process, name);
                }
                string windowTitle = title.ToString();
                bool samsung = name.Equals("samsunginternet", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("samsungbrowser", StringComparison.OrdinalIgnoreCase)
                    || (className.ToString() == "Chrome_WidgetWin_1" &&
                        (windowTitle.EndsWith("Samsung Browser", StringComparison.OrdinalIgnoreCase) ||
                         windowTitle.EndsWith("Samsung Internet", StringComparison.OrdinalIgnoreCase)));
                windows.Add(new Choice(window, process, windowTitle, samsung));
                return true;
            }, IntPtr.Zero);
            return windows;
        }

        internal static bool Matches(Choice choice)
        {
            uint process;
            int cloaked;
            return GetWindowThreadProcessId(choice.Window, out process) != 0 && process == choice.Process
                && IsWindowVisible(choice.Window)
                && (DwmGetWindowAttribute(choice.Window, Cloaked, out cloaked, sizeof(int)) != 0 || cloaked == 0);
        }

        internal static bool SameWindow(Choice choice)
        {
            return GetForegroundWindow() == choice.Window && Matches(choice);
        }

        internal static void Activate(Choice choice)
        {
            if (!Matches(choice) || SameWindow(choice)) return;
            if (IsIconic(choice.Window))
                ShowWindowAsync(choice.Window, Restore);
            if (!SetForegroundWindow(choice.Window) && GetAsyncKeyState(Alt) >= 0)
            {
                // A user-requested switch may happen just after Windows processes the Alt release.
                Key(Alt, false);
                Key(Alt, true);
                SetForegroundWindow(choice.Window);
            }
        }

        internal static string WindowTitle(IntPtr window)
        {
            var title = new StringBuilder(1024);
            GetWindowText(window, title, title.Capacity);
            return title.ToString();
        }

        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr window, ref Point point);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr window, uint msg, UIntPtr w, IntPtr l,
            uint flags, uint timeout, out IntPtr result);

        internal static bool PressTabHeader(Choice tab, Point point)
        {
            IntPtr target = WindowFromPoint(point);
            if (!SameWindow(tab) || target == IntPtr.Zero || GetAncestor(target, 2) != tab.Window
                || !ScreenToClient(target, ref point)) return false;
            IntPtr result;
            var position = new IntPtr((point.Y << 16) | (point.X & 0xffff));
            if (SendMessageTimeout(target, 0x201, new UIntPtr(1), position, 2, 80, out result) == IntPtr.Zero) return false;
            bool released = SendMessageTimeout(target, 0x202, UIntPtr.Zero, position, 2, 80, out result) != IntPtr.Zero;
            PostMessage(target, 0x02A3, IntPtr.Zero, IntPtr.Zero); // Clear hover from the synthetic header press.
            return released;
        }

        internal static void DismissTabHover(IntPtr window)
        {
            Point pointer;
            if (!GetCursorPos(out pointer)) return;
            IntPtr underPointer = WindowFromPoint(pointer);
            if (GetAncestor(underPointer, 2) != window) return;
            PostMessage(underPointer, 0x02A3, IntPtr.Zero, IntPtr.Zero); // WM_MOUSELEAVE
            if (underPointer != window) PostMessage(window, 0x02A3, IntPtr.Zero, IntPtr.Zero);
        }

        internal static void BrowserShortcut(int key)
        {
            Key(Control, false);
            Key(key, false);
            Key(key, true);
            Key(Control, true);
        }

        private static void Key(int key, bool up)
        {
            keybd_event((byte)key, 0, up ? 2U : 0U, new UIntPtr(InjectedMarker));
        }
    }
}
