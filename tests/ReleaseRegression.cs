using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using SamsungTabSwitch;

internal static class ReleaseRegression
{
    private static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 2) return ShortcutFixture.Run(args);
        try
        {
            Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
            using (var explorer1 = new Form { Text = "Folder one" })
            using (var explorer2 = new Form { Text = "Folder two" })
            using (var browser = new Form { Text = "First - Samsung Browser", ClientSize = new Size(480, 320) })
            {
                var element = AutomationElement.FromHandle(browser.Handle);
                uint pid = (uint)Process.GetCurrentProcess().Id;
                var folder1 = new Choice(explorer1.Handle, pid, explorer1.Text, false);
                var folder2 = new Choice(explorer2.Handle, pid, explorer2.Text, false);
                var first = new Choice(browser.Handle, pid, "First", true, element, "1", true);
                var second = new Choice(browser.Handle, pid, "Second", true, element, "2");
                var choices = new List<Choice> {folder1, folder2, first, second};
                var observe = typeof(Catalog).GetMethod("ObserveWindow", Flags);
                using (var catalog = new Catalog())
                {
                    catalog.Dispose();
                    var worker = (Thread)typeof(Catalog).GetField("worker", Flags).GetValue(catalog);
                    Check(worker.Join(5000), "Catalog did not stop");
                    typeof(Catalog).GetField("latest", Flags).SetValue(catalog, choices);
                    observe.Invoke(catalog, new object[] {folder1.Window});
                    observe.Invoke(catalog, new object[] {folder2.Window});
                    observe.Invoke(catalog, new object[] {first.Window});
                    Check(catalog.Snapshot().Take(2).SequenceEqual(new[]{first, folder2}), "Browser foreground after Explorer");
                    browser.Text = "Second - Samsung Browser";
                    observe.Invoke(catalog, new object[] {second.Window});
                    Check(catalog.Snapshot().Take(4).SequenceEqual(new[]{second, first, folder2, folder1}),
                        "Manual tab change while the previous accessibility snapshot still says First");
                    var history = (SwitchHistory)typeof(Catalog).GetField("history", Flags).GetValue(catalog);
                    history.Commit(first);
                    history.Observe(second);
                    Check(catalog.Snapshot().Take(2).SequenceEqual(new[]{first,second}), "Stale foreground after quick Alt+Tab");
                    history.Complete(first, true);
                }
                var duplicate = new Choice(browser.Handle, pid, "First", true, element, "3");
                Check(BrowserTabs.MatchTitle(new List<Choice>{first,duplicate}, "First - Samsung Browser") == null, "Ambiguous titles");
                Check(BrowserTabs.MatchTitle(choices,"Unrelated - Samsung Browser") == null, "Unmatched title");
                using (var page = new WebBrowser { Dock = DockStyle.Fill, ScriptErrorsSuppressed = true,
                    ScrollBarsEnabled = false, AllowWebBrowserDrop = false })
                {
                    browser.Controls.Add(page);
                    browser.Show();
                    var colors = new[] {"#2375bf", "#d84c32"};
                    foreach (var color in colors)
                    {
                        string marker = color.Substring(1);
                        page.DocumentText = "<html><head><title>" + marker + "</title></head><body style='margin:0;background:" + color + "'><h1>Local test page</h1></body></html>";
                        var clock = Stopwatch.StartNew();
                        bool matched = false;
                        while (!matched && clock.ElapsedMilliseconds < 6500)
                        {
                            Application.DoEvents();
                            if (page.ReadyState == WebBrowserReadyState.Complete && page.DocumentTitle == marker)
                            {
                                browser.Update();
                                using (var shot = WindowPreview.Capture(browser.Handle))
                                {
                                    if (shot != null)
                                    {
                                        var actual = shot.GetPixel(shot.Width/2,shot.Height/2);
                                        var expected = ColorTranslator.FromHtml(color);
                                        matched = Math.Abs(expected.R-actual.R) + Math.Abs(expected.G-actual.G) +
                                            Math.Abs(expected.B-actual.B) < 35;
                                    }
                                }
                            }
                            if (!matched) Thread.Sleep(30);
                        }
                        Check(matched, "Wrong or missing page pixels for " + color);
                    }
                }
            }
            Console.WriteLine("Passed Explorer / First / Second ordering, stale tab state, and two different local HTML screenshots.");
            if (TabPreviewTests.Run() != 0) return 1;
            return ShortcutFixture.RunFromTemporaryFolder();
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
