using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Text;
using System.Windows.Forms;

namespace SamsungTabSwitch
{
    internal sealed class PreviewCache : IDisposable
    {
        private const int MaximumImages = 64;
        private readonly object gate = new object();
        private readonly object captureGate = new object();
        private readonly Dictionary<string, byte[]> images = new Dictionary<string, byte[]>();
        private readonly Dictionary<string, string> titles = new Dictionary<string, string>();
        private readonly Queue<string> insertionOrder = new Queue<string>();
        private Choice next;
        internal event Action Updated;
        internal Func<Choice, Bitmap> CaptureFromPicker;
        private bool capturing, disposed;

        internal void Remember(Choice tab)
        {
            lock (gate)
            {
                if (disposed || HasImage(tab)) return;
                next = tab;
                if (capturing) return;
                capturing = true;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                while (true)
                {
                    lock (gate)
                    {
                        if (disposed || next == null) { capturing = false; return; }
                        tab = next;
                        next = null;
                    }
                    // Allow the compositor to present the newly selected page.
                    for (int attempt = 0; attempt < 3; attempt++)
                    {
                        Thread.Sleep(attempt == 0 ? 90 : 140);
                        lock (gate) if (disposed || next != null) break;
                        if (!Native.SameWindow(tab) || WindowPreview.EnergySaverOn || CaptureSelected(tab)) break;
                    }
                }
            });
        }

        internal bool HasImage(Choice tab)
        {
            string title;
            lock (gate) return titles.TryGetValue(tab.Key, out title) && title == tab.Title;
        }

        internal bool CaptureSelected(Choice tab)
        {
            lock (captureGate)
            {
                if (HasImage(tab)) return true;
                if (WindowPreview.EnergySaverOn || !Native.SameWindow(tab) || !BrowserTabs.IsSelected(tab))
                    return false;

                try
                {
                    byte[] jpeg;
                    var picker = CaptureFromPicker;
                    using (var image = (picker == null ? null : picker(tab)) ?? WindowPreview.Capture(tab.Window))
                    using (var stream = new MemoryStream())
                    {
                        if (image == null || !Native.SameWindow(tab) || !BrowserTabs.IsSelected(tab))
                            return false;
                        image.Save(stream, ImageFormat.Jpeg);
                        jpeg = stream.ToArray();
                    }
                    lock (gate)
                    {
                        if (disposed) return false;
                        if (!images.ContainsKey(tab.Key))
                        {
                            if (images.Count == MaximumImages)
                            {
                                string oldest = insertionOrder.Dequeue();
                                images.Remove(oldest);
                                titles.Remove(oldest);
                            }
                            insertionOrder.Enqueue(tab.Key);
                        }
                        images[tab.Key] = jpeg;
                        titles[tab.Key] = tab.Title;
                    }
                    var changed = Updated;
                    if (changed != null) changed();
                    return true;
                }
                catch (ExternalException) { return false; }
                catch (ArgumentException) { return false; }
            }
        }

        internal bool Draw(Graphics graphics, Choice tab, Rectangle area)
        {
            byte[] jpeg;
            lock (gate)
                if (!HasImage(tab) || !images.TryGetValue(tab.Key, out jpeg)) return false;

            using (var stream = new MemoryStream(jpeg, false))
            using (var image = Image.FromStream(stream))
                graphics.DrawImage(image, WindowPreview.Fit(area, image.Size));
            return true;
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                images.Clear();
                titles.Clear();
                next = null;
                insertionOrder.Clear();
            }
        }
    }

    internal static class WindowPreview
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct PowerStatus
        {
            public byte Ac, Battery, Charge, EnergySaver;
            public uint Remaining, FullLifetime;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left, Top, Right, Bottom;
            public Rect(Rectangle value)
            {
                Left = value.Left; Right = value.Right; Top = value.Top; Bottom = value.Bottom;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ThumbnailProperties
        {
            public uint Flags;
            public Rect Destination;
            public Rect Source;
            public byte Opacity;
            [MarshalAs(UnmanagedType.Bool)] public bool Visible;
            [MarshalAs(UnmanagedType.Bool)] public bool ClientOnly;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmRegisterThumbnail(IntPtr destination, IntPtr source, out IntPtr thumbnail);
        [DllImport("kernel32.dll")]
        private static extern bool GetSystemPowerStatus(out PowerStatus status);
        [DllImport("dwmapi.dll")]
        private static extern int DwmQueryThumbnailSourceSize(IntPtr thumbnail, out Size size);
        [DllImport("dwmapi.dll")]
        private static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail, ref ThumbnailProperties properties);
        [DllImport("dwmapi.dll")]
        internal static extern int DwmUnregisterThumbnail(IntPtr thumbnail);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref Point point);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
        [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(IntPtr window, out uint affinity);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attr, out int val, int size);
        [DllImport("dwmapi.dll")] internal static extern int DwmFlush();
        private delegate bool ChildCallback(IntPtr child, IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr window, ChildCallback callback, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder buffer, int capacity);
        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr window, IntPtr context, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, UIntPtr param, IntPtr data,
            uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")]
        private static extern IntPtr GetClassLongPtr(IntPtr window, int index);
        [DllImport("user32.dll", EntryPoint = "GetClassLongW")]
        private static extern uint GetClassLong(IntPtr window, int index);

        internal static bool EnergySaverOn
        {
            get
            {
                PowerStatus status;
                return GetSystemPowerStatus(out status) && status.EnergySaver != 0;
            }
        }

        internal static IntPtr Show(IntPtr host, IntPtr window, Rectangle area, bool pageOnly = false)
        {
            IntPtr thumbnail;
            if (DwmRegisterThumbnail(host, window, out thumbnail) != 0 || thumbnail == IntPtr.Zero)
                return IntPtr.Zero;
            Size source;
            if (DwmQueryThumbnailSourceSize(thumbnail, out source) == 0 && source.Width > 0 && source.Height > 0)
            {
                var properties = new ThumbnailProperties
                {
                    Flags = 1 | 4 | 8,
                    Destination = new Rect(Fit(area, source)),
                    Opacity = 255,
                    Visible = true
                };
                if (pageOnly)
                {
                    Rectangle crop = ContentBounds(window);
                    Rect outer;
                    if (!crop.IsEmpty && GetWindowRect(window, out outer))
                    {
                        crop.Offset(-outer.Left, -outer.Top);
                        crop.Intersect(new Rectangle(Point.Empty, source));
                        if (!crop.IsEmpty)
                        {
                            properties.Flags |= 2;
                            properties.Source = new Rect(crop);
                            properties.Destination = new Rect(Fit(area, crop.Size));
                        }
                    }
                }
                if (DwmUpdateThumbnailProperties(thumbnail, ref properties) == 0) return thumbnail;
            }
            DwmUnregisterThumbnail(thumbnail);
            return IntPtr.Zero;
        }

        internal static Rectangle Fit(Rectangle area, Size source)
        {
            double scale = Math.Min((double)area.Width / source.Width, (double)area.Height / source.Height);
            int width = Math.Max(1, (int)(source.Width * scale));
            int height = Math.Max(1, (int)(source.Height * scale));
            return new Rectangle(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2,
                width, height);
        }

        internal static Bitmap Capture(IntPtr window)
        {
            Rect rect;
            uint affinity;
            if (IsIconic(window) || (GetWindowDisplayAffinity(window, out affinity) && affinity != 0)
                || !GetWindowRect(window, out rect)) return null;
            Rectangle content = ContentBounds(window);
            if (content.IsEmpty) return null;
            var screen = ReadScreen(window, content);
            if (screen != null) return screen;
            int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
            if (width <= 0 || height <= 0 || (long)width * height > 36000000) return null;

            using (var full = new Bitmap(width, height, PixelFormat.Format32bppRgb))
            {
                using (var graphics = Graphics.FromImage(full))
                {
                    IntPtr dc = graphics.GetHdc();
                    bool ok;
                    try { ok = PrintWindow(window, dc, 2); }
                    finally { graphics.ReleaseHdc(dc); }
                    if (!ok) return null;
                }
                content.Offset(-rect.Left, -rect.Top);
                content.Intersect(new Rectangle(Point.Empty, full.Size));
                if (content.Width < 2 || content.Height < 2) return null;
                Size size = Fit(new Rectangle(0, 0, 320, 180), content.Size).Size;
                var small = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);
                using (var graphics = Graphics.FromImage(small))
                {
                    graphics.InterpolationMode = InterpolationMode.Bilinear;
                    graphics.DrawImage(full, new Rectangle(Point.Empty, size), content, GraphicsUnit.Pixel);
                }
                if (IsBlank(small)) { small.Dispose(); return null; }
                return small;
            }
        }

        private static Rectangle ContentBounds(IntPtr window)
        {
            Rect client;
            Point origin = Point.Empty;
            if (!GetClientRect(window, out client) || !ClientToScreen(window, ref origin))
                return Rectangle.Empty;
            var bounds = new Rectangle(origin.X, origin.Y, client.Right, client.Bottom);
            Rectangle best = Rectangle.Empty;
            var name = new StringBuilder(96);
            EnumChildWindows(window, delegate(IntPtr child, IntPtr unused)
            {
                Rect rect;
                if (IsWindowVisible(child) && GetClassName(child, name, name.Capacity) != 0
                    && name.ToString() == "Chrome_RenderWidgetHostHWND" && GetWindowRect(child, out rect))
                {
                    var area = Rectangle.Intersect(bounds, Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom));
                    if (area.Width >= 64 && area.Height >= 64 &&
                        (long)area.Width * area.Height > (long)best.Width * best.Height) best = area;
                }
                return true;
            }, IntPtr.Zero);
            return best.IsEmpty ? bounds : best;
        }

        private static bool IsBlank(Bitmap image)
        {
            for (int y = 1; y < 8; y++)
                for (int x = 1; x < 8; x++)
                    if ((image.GetPixel(image.Width * x / 8, image.Height * y / 8).ToArgb() & 0xffffff) != 0)
                        return false;
            return true;
        }

        // Only read a rectangle fully owned by the intended top-level window.
        private static bool Uncovered(IntPtr owner, Rectangle area)
        {
            Rect ownerBounds;
            if (!IsWindowVisible(owner) || !GetWindowRect(owner, out ownerBounds)
                || !Rectangle.FromLTRB(ownerBounds.Left, ownerBounds.Top, ownerBounds.Right, ownerBounds.Bottom).Contains(area)
                || !Screen.FromRectangle(area).Bounds.Contains(area)) return false;
            int limit = 512;
            for (IntPtr w = GetWindow(owner, 3); w != IntPtr.Zero; w = GetWindow(w, 3))
            {
                if (--limit == 0) return false;
                int cloaked;
                Rect rect;
                if (IsWindowVisible(w) && !IsIconic(w) && GetWindowRect(w, out rect)
                    && area.IntersectsWith(Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom))
                    && (DwmGetWindowAttribute(w, 14, out cloaked, sizeof(int)) != 0 || cloaked == 0)) return false;
            }
            return true;
        }

        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] private static extern bool StretchBlt(IntPtr dest, int x, int y, int w, int h,
            IntPtr src, int sx, int sy, int sw, int sh, uint operation);

        internal static Bitmap ReadScreen(IntPtr owner, Rectangle area)
        {
            if (area.Width < 2 || area.Height < 2 || !Uncovered(owner, area)) return null;
            var size = Fit(new Rectangle(0, 0, 320, 180), area.Size).Size;
            var image = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);
            bool copied = false;
            using (var g = Graphics.FromImage(image))
            {
                IntPtr target = g.GetHdc(), screen = GetDC(IntPtr.Zero);
                try
                {
                    SetStretchBltMode(target, 4);
                    copied = screen != IntPtr.Zero && StretchBlt(target, 0, 0, size.Width, size.Height, screen,
                        area.X, area.Y, area.Width, area.Height, 0x00CC0020);
                }
                finally { if (screen != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screen); g.ReleaseHdc(target); }
            }
            if (copied && Uncovered(owner, area) && !IsBlank(image)) return image;
            image.Dispose();
            return null;
        }

        internal static Icon IconFor(IntPtr window)
        {
            IntPtr icon;
            SendMessageTimeout(window, 0x7F, new UIntPtr(2), IntPtr.Zero, 2, 8, out icon);
            if (icon == IntPtr.Zero)
                icon = IntPtr.Size == 8 ? GetClassLongPtr(window, -14) : new IntPtr(unchecked((int)GetClassLong(window, -14)));
            if (icon != IntPtr.Zero)
            {
                using (var borrowed = Icon.FromHandle(icon)) return (Icon)borrowed.Clone();
            }
            return (Icon)SystemIcons.Application.Clone();
        }
    }
}
