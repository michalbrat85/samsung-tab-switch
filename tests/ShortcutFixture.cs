using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using SamsungTabSwitch;

internal static class ShortcutFixture
{
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr w, IntPtr l);
    private const uint PickSecond = 0x8001;
    private static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
    private sealed class Browser : Form
    {
        private readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
        internal Browser()
        {
            tabs.TabPages.Add("Fixture A"); tabs.TabPages.Add("Fixture B");
            tabs.SelectedIndexChanged += delegate { Text=tabs.SelectedTab.Text+" - Samsung Browser"; };
            Text = "Fixture A - Samsung Browser";
            Controls.Add(tabs);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg==PickSecond) { tabs.SelectedIndex=1; return; }
            base.WndProc(ref m);
        }
    }
    static void Check(bool ok,string message) { if(!ok) throw new InvalidOperationException(message); }
    static void Until(Func<bool> f,string message)
    {
        var clock=Stopwatch.StartNew();
        while(clock.ElapsedMilliseconds<7000) {
            Application.DoEvents(); if(f())return; Thread.Sleep(10);
        }
        throw new TimeoutException(message);
    }
    static void Tap(SwitcherContext host)
    {
        var keyboard=typeof(SwitcherContext).GetMethod("OnKeyboard",Flags);
        var data=Marshal.AllocHGlobal(32);
        try
        {
            Marshal.Copy(new byte[32],0,data,32);
            Marshal.WriteInt32(data,Native.Tab);
            Marshal.WriteInt32(data,8,0x20);
            var handled=(IntPtr)keyboard.Invoke(host,new object[]{0,new IntPtr(Native.SysKeyDown),data});
            Check(handled!=IntPtr.Zero,"Switch fell through to Windows");
            keyboard.Invoke(host,new object[]{0,new IntPtr(Native.SysKeyUp),data});
            Marshal.WriteInt32(data,Native.LeftAlt);
            Marshal.WriteInt32(data,8,0);
            keyboard.Invoke(host,new object[]{0,new IntPtr(Native.SysKeyUp),data});
        }
        finally { Marshal.FreeHGlobal(data); }
    }
    internal static int RunFromTemporaryFolder()
    {
        var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"SamsungTabSwitch-test-" + Guid.NewGuid().ToString("N"))).FullName;
        string current=Assembly.GetExecutingAssembly().Location;
        try {
            File.Copy(current,Path.Combine(dir,"samsunginternet.exe"));
            File.Copy(current,Path.Combine(dir,"folderhost.exe"));
            return Run(new[]{"controller",dir});
        }
        finally {
            foreach (string name in new[]{"samsunginternet.exe","folderhost.exe","folders.txt","browser.txt"})
                File.Delete(Path.Combine(dir,name));
            Directory.Delete(dir);
        }
    }

    internal static int Run(string[] args)
    {
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        if (args[0]=="browser" || args[0]=="folders") {
            using (var main=args[0]=="browser"?(Form)new Browser():new Form{Text="Fixture folder 1"})
            using (var other=new Form{Text="Fixture folder 2"})
            {
                main.Shown += delegate {
                    if(args[0]=="folders")other.Show();
                    File.WriteAllLines(args[1],new[]{main.Handle.ToInt64().ToString(),other.Handle.ToInt64().ToString()});
                };
                Application.Run(main);
            }
            return 0;
        }
        IntPtr browser=IntPtr.Zero,folder=IntPtr.Zero;
        Process bp=null,fp=null;
        try {
            var dir=args[1];
            Func<string,string,Process> launch=(exe,mode)=>Process.Start(new ProcessStartInfo(
                Path.Combine(dir,exe),mode+" \""+Path.Combine(dir,mode+".txt")+"\""){UseShellExecute=false,CreateNoWindow=true});
            bp=launch("samsunginternet.exe","browser");fp=launch("folderhost.exe","folders");
            Until(()=>File.Exists(Path.Combine(dir,"browser.txt"))&&File.Exists(Path.Combine(dir,"folders.txt")),"Fixture windows");
            browser=new IntPtr(long.Parse(File.ReadAllLines(Path.Combine(dir,"browser.txt"))[0]));
            var folders=File.ReadAllLines(Path.Combine(dir,"folders.txt"));
            folder=new IntPtr(long.Parse(folders[0]));
            var f2=new IntPtr(long.Parse(folders[1]));
            using (var host=new SwitcherContext(new UiText(Path.Combine(dir,"language.txt")))) {
                var catalog=(Catalog)typeof(SwitcherContext).GetField("catalog",Flags).GetValue(host);
                Until(()=>catalog.Snapshot().Count(c=>c.Window==browser && c.Element!=null)==2,"Enumerating two external UIA tabs");
                foreach(IntPtr handle in new[]{folder,f2,browser}){
                    var choice=catalog.Snapshot().First(c=>c.Window==handle);
                    Native.Activate(choice);
                    Until(()=>Native.GetForegroundWindow()==handle && catalog.Snapshot().First().Window==handle,"Tracking window foreground");
                }
                PostMessage(browser,PickSecond,IntPtr.Zero,IntPtr.Zero);
                Until(()=>Native.WindowTitle(browser)=="Fixture B - Samsung Browser","Manual selection");
                for (int cycle = 0; cycle < 3; cycle++) {
                    Tap(host);
                    Until(()=>Native.WindowTitle(browser)=="Fixture A - Samsung Browser" && Native.GetForegroundWindow()==browser,
                        "Quick Alt+Tab should restore A, not Explorer");
                    Tap(host);
                    Until(()=>Native.WindowTitle(browser)=="Fixture B - Samsung Browser" && Native.GetForegroundWindow()==browser,
                        "Second quick Alt+Tab should restore B");
                }
            }
            Console.WriteLine("Passed two application windows -> tab A -> manual tab B -> quick Alt+Tab A -> quick Alt+Tab B through the keyboard handler and real cross-process window events.");
            return 0;
        } catch(Exception e) {Console.Error.WriteLine(e);return 1;}
        finally {
            foreach(var p in new[]{bp,fp}) if(p!=null) {
                if(!p.HasExited) {p.CloseMainWindow(); if(!p.WaitForExit(1200)) {p.Kill();p.WaitForExit();}}
                p.Dispose();
            }
        }
    }
}
