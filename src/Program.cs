using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Samsung Tab Switch")]
[assembly: AssemblyProduct("Samsung Tab Switch")]
[assembly: AssemblyVersion("2.3.0.0")]
[assembly: AssemblyFileVersion("2.3.0.0")]

namespace SamsungTabSwitch
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--probe")
            {
                var report = new StringBuilder();
                using (var catalog = new Catalog())
                {
                    Thread.Sleep(1800);
                    var choices = catalog.Snapshot();
                    report.AppendLine("Windows: " + choices.Select(item => item.Window).Distinct().Count());
                    report.AppendLine("Samsung windows: " + choices.Where(item => item.Samsung)
                        .Select(item => item.Window).Distinct().Count());
                    report.AppendLine("Samsung tabs: " + choices.Count(item => item.Element != null));
                    report.AppendLine("Selected Samsung tabs: " + choices.Count(item => item.Selected));
                }
                File.WriteAllText(args[1], report.ToString());
                return;
            }

            bool primary;
            using (var mutex = new Mutex(true, @"Local\SamsungTabSwitch", out primary))
            {
                if (!primary)
                    return;

                Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var language = new UiText(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "SamsungTabSwitch", "language.txt"));
                try
                {
                    using (var app = new SwitcherContext(language))
                        Application.Run(app);
                }
                catch (Win32Exception error)
                {
                    MessageBox.Show(language.LaunchError(error.NativeErrorCode),
                        "Samsung Tab Switch", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }

    internal sealed class SwitcherContext : ApplicationContext
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValue = "SamsungTabSwitch";
        private const int KeyboardHook = 13;
        private const int AltDown = 0x20, Injected = 0x10;
        private readonly PreviewCache previews = new PreviewCache();
        private readonly Catalog catalog;
        private readonly SwitcherView view;
        private readonly NotifyIcon tray;
        private readonly Native.KeyboardCallback keyboardCallback;
        private readonly Native.ForegroundCallback foregroundCallback;
        private readonly IntPtr keyboard;
        private readonly List<IntPtr> events = new List<IntPtr>();
        private readonly System.Windows.Forms.Timer showTimer;
        private readonly ToolStripMenuItem startup;
        private readonly UiText language;
        private readonly Icon trayIcon;
        private Choice previewWindow;
        private bool enabled = true;
        private bool tabDown;
        private bool switching;
        private Choice previewOrigin;
        private int previewPage = -1;
        private bool sticky;
        private List<Choice> choices;
        private int index;

        internal SwitcherContext(UiText language)
        {
            this.language = language;
            catalog = new Catalog(previews);
            view = new SwitcherView(previews, language);
            catalog.PickerPreparationFinished += delegate
            {
                try { view.BeginInvoke(new Action(delegate { if (switching && view.IsPresented) Render(); })); }
                catch (InvalidOperationException) { }
            };
            previews.CaptureFromPicker = view.CaptureTile;
            previews.Updated += delegate
            {
                try { view.BeginInvoke(new Action(delegate { if (view.IsPresented) view.Invalidate(); })); }
                catch (InvalidOperationException) { }
            };
            var menu = new ContextMenuStrip();
            var toggle = new ToolStripMenuItem { Checked = true };
            toggle.Click += delegate
            {
                enabled = !enabled;
                toggle.Checked = enabled;
                if (!enabled)
                {
                    catalog.CancelPreviewPreparation();
                    Finish(false);
                }
            };
            startup = new ToolStripMenuItem();
            startup.Click += delegate { SetStartup(!startup.Checked); };
            var status = new ToolStripMenuItem { Enabled = false };
            var prepare = new ToolStripMenuItem();
            var languages = new ToolStripMenuItem();
            var slovak = new ToolStripMenuItem("Slovenčina (SK)", null, delegate { SetLanguage(true); });
            var english = new ToolStripMenuItem("English (EN)", null, delegate { SetLanguage(false); });
            languages.DropDownItems.AddRange(new ToolStripItem[] { slovak, english });
            var exit = new ToolStripMenuItem();
            exit.Click += delegate { ExitThread(); };
            menu.Opening += delegate
            {
                toggle.Text = language.Enabled;
                startup.Text = language.Startup;
                languages.Text = language.Language;
                slovak.Checked = language.IsSlovak;
                english.Checked = !language.IsSlovak;
                exit.Text = language.Exit;
                bool? startsAtSignIn = IsStartupEnabled();
                startup.Enabled = startsAtSignIn.HasValue;
                startup.Checked = startsAtSignIn.GetValueOrDefault();
                string current;
                var snapshot = catalog.Snapshot(out current);
                status.Text = language.DetectedTabs(snapshot.Count(item => item.Element != null));
                IntPtr foreground = Native.GetForegroundWindow();
                previewWindow = snapshot.FirstOrDefault(item => item.Element != null && item.Selected &&
                    item.Window == foreground) ??
                    snapshot.FirstOrDefault(item => item.Element != null && item.Selected && item.Key == current);
                bool preparing = catalog.PreparingPreviews;
                prepare.Enabled = enabled && (previewWindow != null || preparing);
                prepare.Text = preparing ? language.StopPreparing : language.Prepare;
            };
            prepare.Click += delegate
            {
                if (catalog.CancelPreviewPreparation() || previewWindow == null) return;
                Choice target = previewWindow;
                view.BeginInvoke(new Action(delegate
                {
                    if (WindowPreview.EnergySaverOn)
                    {
                        tray.ShowBalloonTip(2800, "Samsung Tab Switch",
                            language.EnergySaver, ToolTipIcon.None);
                        return;
                    }
                    Native.Activate(target);
                    catalog.PreparePreviews(target, delegate(int ready, int total)
                    {
                        try
                        {
                            view.BeginInvoke(new Action(delegate
                            {
                                tray.ShowBalloonTip(2000, "Samsung Tab Switch",
                                    language.PreviewsReady(ready, total), ToolTipIcon.None);
                            }));
                        }
                        catch (InvalidOperationException) { }
                    });
                }));
            };
            menu.Items.Add(toggle);
            menu.Items.Add(startup);
            menu.Items.Add(languages);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(prepare);
            menu.Items.Add(status);
            menu.Items.Add(exit);

            using (var stream = typeof(Program).Assembly.GetManifestResourceStream("SamsungTabSwitch.TrayIcon.ico"))
            using (var icon = new Icon(stream, SystemInformation.SmallIconSize))
                trayIcon = (Icon)icon.Clone();
            tray = new NotifyIcon { Icon = trayIcon, Text = "Samsung Tab Switch",
                ContextMenuStrip = menu };
            view.CreateControl();
            var handle = view.Handle;
            view.ChoiceClicked += delegate(int clicked)
            {
                if (switching && clicked >= 0 && clicked < choices.Count)
                {
                    index = clicked;
                    Finish(true);
                }
            };
            showTimer = new System.Windows.Forms.Timer { Interval = 150 };
            showTimer.Tick += delegate
            {
                showTimer.Stop();
                if (switching)
                {
                    if (sticky || IsDown(Native.Alt)) Render();
                    else Finish(true);
                }
            };
            keyboardCallback = OnKeyboard;
            foregroundCallback = OnWindowEvent;
            keyboard = Native.SetWindowsHookEx(KeyboardHook, keyboardCallback, Native.GetModuleHandle(null), 0);
            if (keyboard == IntPtr.Zero)
            {
                int error = Marshal.GetLastWin32Error();
                Dispose();
                throw new Win32Exception(error);
            }
            Watch(Native.EventForeground, Native.EventForeground);
            Watch(Native.EventDestroy, Native.EventHide);
            Watch(Native.EventName, Native.EventName);
            Watch(Native.EventDesktop, Native.EventDesktop);
            tray.Visible = true;
        }

        private void Watch(uint first, uint last)
        {
            IntPtr result = Native.SetWinEventHook(first, last, IntPtr.Zero, foregroundCallback, 0, 0, 2);
            if (result != IntPtr.Zero) events.Add(result);
        }

        private void OnWindowEvent(IntPtr hook, uint kind, IntPtr window, int objectId,
            int childId, uint thread, uint time)
        {
            if (kind == Native.EventDesktop) Finish(false);
            if (kind == Native.EventForeground || kind == Native.EventDesktop ||
                (objectId == 0 && childId == 0 && (kind == Native.EventDestroy
                    ? catalog.IsTrackedWindow(window) : Native.IsCandidateWindow(window))))
                catalog.WindowChanged(kind, window);
        }

        private static bool IsDown(int key) { return Native.GetAsyncKeyState(key) < 0; }

        private IntPtr OnKeyboard(int code, IntPtr message, IntPtr data)
        {
            if (code >= 0)
            {
                int key = Marshal.ReadInt32(data);
                int flags = Marshal.ReadInt32(data, 8);
                int type = message.ToInt32();
                bool down = type == Native.KeyDown || type == Native.SysKeyDown;
                bool up = type == Native.KeyUp || type == Native.SysKeyUp;

                if ((flags & Injected) == 0 ||
                    Marshal.ReadIntPtr(data, 16) != new IntPtr(Native.InjectedMarker))
                {
                    if (key == Native.Tab && up && tabDown)
                    {
                        tabDown = false;
                        return new IntPtr(1);
                    }
                    if (!switching && key == Native.Escape && down && catalog.CancelPreviewPreparation())
                        return new IntPtr(1);
                    if (enabled && key == Native.Tab && down && ((flags & AltDown) != 0 || sticky))
                    {
                        if (!switching && catalog.CancelPreviewPreparation(true))
                            return Native.CallNextHookEx(keyboard, code, message, data);
                        bool keepOpen = IsDown(Native.Control);
                        if (!switching && keepOpen && !IsDown(Native.LeftAlt))
                            return Native.CallNextHookEx(keyboard, code, message, data);
                        if (!switching && tabDown) return new IntPtr(1);
                        bool reverse = IsDown(Native.Shift);
                        if (switching)
                        {
                            if (tabDown) return new IntPtr(1);
                            Move(reverse ? -1 : 1);
                        }
                        else if (!Begin(reverse, keepOpen))
                            return Native.CallNextHookEx(keyboard, code, message, data);
                        tabDown = true;
                        return new IntPtr(1);
                    }
                    if (switching && !sticky && up &&
                        (key == Native.LeftAlt || key == Native.RightAlt || key == Native.Alt))
                        EndFromKeyboard(true);
                    if (switching && down)
                    {
                        if (key == Native.Escape || key == Native.Enter)
                        {
                            EndFromKeyboard(key == Native.Enter);
                            return new IntPtr(1);
                        }
                        if (key >= Native.Left && key <= Native.Down)
                        {
                            int step = key == Native.Up || key == Native.Down ? view.Columns : 1;
                            Move(key == Native.Left || key == Native.Up ? -step : step);
                            return new IntPtr(1);
                        }
                    }
                }
            }
            return Native.CallNextHookEx(keyboard, code, message, data);
        }

        private bool Begin(bool reverse, bool keepOpen)
        {
            string current;
            choices = catalog.Snapshot(out current, true).Where(Native.Matches).ToList();
            if (choices.Count < 2 || !choices.Where(item => item.Element != null)
                .GroupBy(item => item.Window).Any(group => group.Count() > 1))
                return false;

            IntPtr activeWindow = Native.GetForegroundWindow();
            int activeIndex = choices.FindIndex(item => item.Key == current);
            if (activeIndex < 0)
                activeIndex = choices.FindIndex(item => item.Window == activeWindow &&
                    (item.Element == null || item.Selected));
            index = activeIndex < 0 ? (reverse ? choices.Count - 1 : 0)
                : (activeIndex + (reverse ? -1 : 1) + choices.Count) % choices.Count;
            previewOrigin = activeIndex < 0 ? null : choices[activeIndex];
            if (previewOrigin != null && (previewOrigin.Element == null || previewOrigin.Window != activeWindow))
                previewOrigin = null;
            previewPage = -1;
            switching = true;
            sticky = keepOpen;
            if (keepOpen) view.BeginInvoke(new Action(Render));
            else showTimer.Start();
            return true;
        }

        private void Move(int step)
        {
            index = (index + step + choices.Count) % choices.Count;
            if (view.IsPresented) view.BeginInvoke(new Action(Render));
        }

        private void Render()
        {
            if (!switching)
                return;
            view.Present(choices, index, previewOrigin);
            if (view.IsPresented && previewOrigin != null && !WindowPreview.EnergySaverOn)
            {
                var visible = view.VisibleChoices();
                int page = choices.IndexOf(visible[0]);
                if (page != previewPage && !catalog.PreparingPreviews)
                {
                    previewPage = page;
                    var selected = choices[index];
                    if (visible.Remove(selected)) visible.Insert(0, selected);
                    catalog.PreparePreviews(previewOrigin, null, visible);
                }
            }
        }

        private Choice End(bool apply)
        {
            if (!switching)
                return null;
            catalog.CancelPreviewPreparation();
            var choice = choices[index];
            choices = null;
            switching = false;
            sticky = false;
            showTimer.Stop();
            if (apply && Native.Matches(choice))
            {
                catalog.Commit(choice);
                return choice;
            }
            return null;
        }

        private void EndFromKeyboard(bool apply)
        {
            Choice choice = End(apply);
            view.BeginInvoke(new Action(delegate { CloseView(choice); }));
        }

        private void Finish(bool apply)
        {
            CloseView(End(apply));
        }

        private void CloseView(Choice choice)
        {
            if (!switching) view.Dismiss();
            if (choice != null) Native.Activate(choice);
        }

        private void SetLanguage(bool slovak)
        {
            bool saved = language.SetLanguage(slovak);
            if (view.IsPresented) view.Invalidate();
            if (!saved)
                tray.ShowBalloonTip(3000, "Samsung Tab Switch", language.LanguageNotSaved, ToolTipIcon.Warning);
        }

        private bool? IsStartupEnabled()
        {
            try
            {
                using (var run = Registry.CurrentUser.OpenSubKey(RunKey))
                    return run != null && string.Equals(run.GetValue(RunValue) as string,
                        "\"" + Application.ExecutablePath + "\"", StringComparison.OrdinalIgnoreCase);
            }
            catch (System.Security.SecurityException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (IOException) { return null; }
        }

        private void SetStartup(bool start)
        {
            try
            {
                using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (start)
                        run.SetValue(RunValue, "\"" + Application.ExecutablePath + "\"");
                    else
                        run.DeleteValue(RunValue, false);
                }
                startup.Checked = start;
            }
            catch (UnauthorizedAccessException)
            {
                MessageBox.Show(language.StartupDenied, "Samsung Tab Switch");
            }
            catch (System.Security.SecurityException)
            {
                MessageBox.Show(language.StartupDenied, "Samsung Tab Switch");
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (keyboard != IntPtr.Zero) Native.UnhookWindowsHookEx(keyboard);
                foreach (var hook in events) Native.UnhookWinEvent(hook);
                showTimer.Dispose();
                catalog.Dispose();
                previews.Dispose();
                tray.Visible = false;
                tray.ContextMenuStrip.Dispose();
                tray.Dispose();
                trayIcon.Dispose();
                view.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
