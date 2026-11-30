using SamsungTabSwitch;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

internal static class TabPreviewTests
{
    internal static int Run()
    {
        int result = 1;
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        using (var host = new Form { ClientSize = new Size(645, 416), Text = "One - Samsung Browser" })
        using (var tabs = new TabControl { Dock = DockStyle.Fill })
        using (var cache = new PreviewCache())
        {
            foreach (string name in new[] { "One", "Two" })
            {
                var panel = new TabPage(name);
                var html = new WebBrowser { Dock = DockStyle.Fill, ScriptErrorsSuppressed = true };
                panel.Controls.Add(html);
                tabs.TabPages.Add(panel);
                html.DocumentText = "<html><body style='background:" + (name == "One" ? "#2375bf" : "#d84c32") + "'>Local " + name + "</body></html>";
            }
            tabs.SelectedIndexChanged += delegate { host.Text = tabs.SelectedTab.Text + " - Samsung Browser"; };
            host.Controls.Add(tabs);
            host.Shown += delegate
            {
                host.Activate();
                var w = new Choice(host.Handle, (uint)Process.GetCurrentProcess().Id, host.Text, true);
                var worker = new Thread(new ThreadStart(delegate
                {
                    try
                    {
                        Thread.Sleep(350);
                        var found = BrowserTabs.Read(w);
                        Console.WriteLine("UIA tabs {0}, selected {1}, foreground {2}", found.Count, found.Count(t=>t.Selected), Native.SameWindow(w));
                        if (found.Count != 2 || !Native.SameWindow(w))
                            throw new InvalidOperationException("Run this test on an interactive Windows desktop.");
                        var start = found.Single(c=>c.Selected);
                        var other = found.Single(c=>!c.Selected);
                        var samples = new Dictionary<string,Color>();
                        var picker = (SwitcherView)host.Invoke(new Func<SwitcherView>(delegate {
                            var view = new SwitcherView(cache, new UiText(System.IO.Path.Combine(
                                System.IO.Path.GetTempPath(), "SamsungTabSwitch-regression-language.txt")));
                            view.Present(found, found.IndexOf(other), start);
                            return view;
                        }));
                        cache.CaptureFromPicker = picker.CaptureTile;
                        if (!Native.SameWindow(w)) throw new Exception("The picker stole foreground from the browser.");
                        new TabPreviewBatch(start, found, null).Run(cache);
                        foreach (var c in found)
                        using (var b = new Bitmap(240,140))
                        using (var g = Graphics.FromImage(b))
                        {
                            if (!cache.Draw(g,c,new Rectangle(0,0,b.Width,b.Height))) throw new Exception("Missing cached pixels: "+c.Title);
                            samples[c.Title] = b.GetPixel(b.Width/2,b.Height/2);
                            Console.WriteLine("{0} {1}", c.Title, samples[c.Title]);
                        }
                        if (!BrowserTabs.IsSelected(start) || samples["One"].B <= samples["One"].R+75 || samples["Two"].R <= samples["Two"].B+75)
                            throw new Exception("Unexpected rendered content or restored tab.");
                        host.Invoke(new Action(delegate {
                            using (picker)
                            using (var surface = new Bitmap(picker.Width, picker.Height))
                            {
                                picker.DrawToBitmap(surface, new Rectangle(Point.Empty, surface.Size));
                                var field = typeof(SwitcherView).GetField("layout",
                                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                                var area = ((PickerLayout)field.GetValue(picker)).Preview(found.IndexOf(other));
                                Color pixel = surface.GetPixel(area.Left + area.Width/2, area.Top + area.Height/2);
                                if (pixel.R <= pixel.B + 75) throw new Exception("Second page missing from the actual switcher tile.");
                                picker.Refresh();
                                WindowPreview.DwmFlush();
                                using (var visible = WindowPreview.ReadScreen(picker.Handle, picker.RectangleToScreen(area)))
                                {
                                    if (visible == null) throw new Exception("The switcher was not visible on the desktop.");
                                    pixel = visible.GetPixel(visible.Width/2, visible.Height/2);
                                    if (pixel.R <= pixel.B + 75) throw new Exception("The displayed thumbnail has the wrong page.");
                                }
                                picker.Dismiss();
                                picker.Present(found, found.IndexOf(other), start);
                                if (!Native.SameWindow(w)) throw new Exception("Reopening the picker changed foreground.");
                                picker.Dismiss();
                            }
                        }));
                        cache.CaptureFromPicker = null;
                        if (!BrowserTabs.Select(other) || !BrowserTabs.IsSelected(other)) throw new Exception("Direct selection failed.");
                        result=0;
                    }
                    catch (Exception e) { Console.Error.WriteLine(e); }
                    finally { host.BeginInvoke(new Action(host.Close)); }
                }));
                worker.IsBackground = true;
                worker.SetApartmentState(ApartmentState.MTA);
                worker.Start();
            };
            Application.Run(host);
        }
        return result;
    }
}
