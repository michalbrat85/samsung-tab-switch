using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SamsungTabSwitch
{
    internal sealed class SwitcherView : Form
    {
        private readonly PreviewCache previews;
        private readonly UiText language;
        private readonly Font label = new Font("Segoe UI", 10);
        private readonly Dictionary<IntPtr, Icon> icons = new Dictionary<IntPtr, Icon>();
        private readonly List<IntPtr> thumbnails = new List<IntPtr>();
        private readonly HashSet<int> live = new HashSet<int>();
        private List<Choice> choices;
        private PickerLayout layout;
        private Choice originalTab;
        private int index, first = -1;
        private bool dark;
        internal event Action<int> ChoiceClicked;
        internal bool IsPresented { get; private set; }
        internal int Columns { get { return layout.Columns > 0 ? layout.Columns : 1; } }

        internal SwitcherView(PreviewCache previews, UiText language)
        {
            this.previews = previews;
            this.language = language;
            Text = "Samsung Tab Switch";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int length);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.ExStyle |= 0x80 | 0x08000000; // Tool window, no activation.
                return parameters;
            }
        }

        internal void Present(List<Choice> items, int selected, Choice originalTab)
        {
            if (!IsPresented || !object.ReferenceEquals(items, choices))
            {
                ReleasePreviews();
                choices = items;
                this.originalTab = originalTab;
                IntPtr foreground = Native.GetForegroundWindow();
                var area = foreground == IntPtr.Zero
                    ? Screen.FromPoint(Cursor.Position).WorkingArea : Screen.FromHandle(foreground).WorkingArea;
                uint dpi = foreground == IntPtr.Zero ? 96 : Native.GetDpiForWindow(foreground);
                layout = new PickerLayout(area, items.Count, Math.Max(1.0, dpi / 96.0));
                dark = !SystemInformation.HighContrast && UsesDarkTheme();
                BackColor = SystemInformation.HighContrast ? SystemColors.Window :
                    dark ? Color.FromArgb(27, 29, 35) : Color.FromArgb(246, 247, 249);
                int rounded = 2;
                DwmSetWindowAttribute(Handle, 33, ref rounded, sizeof(int));
                // A managed Form.Show can activate the picker even with WS_EX_NOACTIVATE.
                // Keep the browser in the foreground while DWM paints the picker above it.
                var bounds = layout.Bounds;
                IsPresented = SetWindowPos(Handle, new IntPtr(-1), bounds.X, bounds.Y, bounds.Width, bounds.Height,
                    0x0010 | 0x0040); // SWP_NOACTIVATE | SWP_SHOWWINDOW
                if (!IsPresented) return;
                if (foreground != IntPtr.Zero && foreground != Handle && Native.GetForegroundWindow() == Handle)
                    Native.SetForegroundWindow(foreground);
            }

            index = selected;
            int page = (index / layout.Capacity) * layout.Capacity;
            if (first != page)
            {
                ReleasePreviews();
                first = page;
                for (int offset = 0; offset < layout.Capacity && first + offset < items.Count; offset++)
                {
                    var item = items[first + offset];
                    if (!icons.ContainsKey(item.Window))
                        icons[item.Window] = WindowPreview.IconFor(item.Window);
                    if (item.Element != null && (!item.Selected || (originalTab != null && item.Window == originalTab.Window))) continue;
                    IntPtr thumbnail = WindowPreview.Show(Handle, item.Window, layout.Preview(offset));
                    if (thumbnail == IntPtr.Zero) continue;
                    thumbnails.Add(thumbnail);
                    live.Add(offset);
                }
            }
            Invalidate();
        }

        private static bool UsesDarkTheme()
        {
            try
            {
                return object.Equals(0, Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "SystemUsesLightTheme", 0));
            }
            catch (System.Security.SecurityException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (System.IO.IOException) { return false; }
        }

        internal List<Choice> VisibleChoices()
        {
            return choices.GetRange(first, Math.Min(layout.Capacity, choices.Count - first));
        }

        internal Bitmap CaptureTile(Choice tab)
        {
            if (IsDisposed || !IsHandleCreated) return null;
            if (InvokeRequired)
            {
                try { return (Bitmap)Invoke(new Func<Choice, Bitmap>(CaptureTile), tab); }
                catch (InvalidOperationException) { return null; }
            }
            if (!IsPresented || choices == null || first < 0 || !Native.SameWindow(tab)) return null;
            int position = choices.FindIndex(first, Math.Min(layout.Capacity, choices.Count - first), c => c.Key == tab.Key);
            if (position < 0) return null;
            Rectangle tile = layout.Preview(position - first);
            IntPtr preview = WindowPreview.Show(Handle, tab.Window, tile, true);
            if (preview == IntPtr.Zero) return null;
            try
            {
                if (WindowPreview.DwmFlush() != 0) return null;
                return WindowPreview.ReadScreen(Handle, RectangleToScreen(tile));
            }
            finally { WindowPreview.DwmUnregisterThumbnail(preview); Invalidate(tile); }
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            base.OnPaint(args);
            if (choices == null || first < 0) return;

            var graphics = args.Graphics;
            Color card = SystemInformation.HighContrast ? SystemColors.Window :
                dark ? Color.FromArgb(41, 44, 51) : Color.FromArgb(229, 232, 238);
            Color text = SystemInformation.HighContrast ? SystemColors.WindowText :
                dark ? Color.FromArgb(240, 242, 248) : Color.FromArgb(34, 38, 48);
            Color accent = SystemInformation.HighContrast ? SystemColors.Highlight :
                dark ? Color.FromArgb(139, 189, 255) : Color.FromArgb(26, 100, 181);

            using (var cardBrush = new SolidBrush(card))
            using (var outline = new Pen(accent, layout.Scale(2)))
            {
                for (int offset = 0; offset < layout.Capacity && first + offset < choices.Count; offset++)
                {
                    int position = first + offset;
                    var choice = choices[position];
                    Rectangle tile = layout.Tile(offset);
                    Rectangle preview = layout.Preview(offset);
                    graphics.FillRectangle(cardBrush, tile);
                    if (position == index)
                        graphics.DrawRectangle(outline, tile.X, tile.Y, tile.Width - 1, tile.Height - 1);

                    Icon icon;
                    icons.TryGetValue(choice.Window, out icon);
                    if (IsOpenTab(choice))
                    {
                        TextRenderer.DrawText(graphics, language.CurrentTab, label, preview, text,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                    }
                    else if (!live.Contains(offset) && !previews.Draw(graphics, choice, preview) && icon != null)
                    {
                        int size = Math.Min(preview.Height, layout.Scale(40));
                        graphics.DrawIcon(icon, new Rectangle(preview.X + (preview.Width - size) / 2,
                            preview.Y + (preview.Height - size) / 2, size, size));
                    }
                    int inset = layout.Scale(10);
                    int small = layout.Scale(16);
                    int labelY = preview.Bottom + (tile.Bottom - preview.Bottom - small) / 2;
                    if (icon != null)
                        graphics.DrawIcon(icon, new Rectangle(tile.X + inset, labelY, small, small));
                    var caption = new Rectangle(tile.X + inset * 2 + small, preview.Bottom,
                        tile.Width - inset * 3 - small, tile.Bottom - preview.Bottom);
                    string title = choice.Element != null && string.IsNullOrWhiteSpace(choice.Title)
                        ? language.UntitledTab : choice.Title;
                    TextRenderer.DrawText(graphics, title, label, caption, text,
                        TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }

            if (choices.Count > layout.Capacity)
            {
                string page = (first / layout.Capacity + 1) + "  /  " +
                    (1 + (choices.Count - 1) / layout.Capacity);
                TextRenderer.DrawText(graphics, page, label, layout.PageIndicator, text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }

        private bool IsOpenTab(Choice choice)
        {
            return originalTab != null && choice.Key == originalTab.Key;
        }

        protected override void OnMouseDown(MouseEventArgs args)
        {
            base.OnMouseDown(args);
            if (args.Button != MouseButtons.Left || ChoiceClicked == null || first < 0) return;
            for (int offset = 0; offset < layout.Capacity && first + offset < choices.Count; offset++)
            {
                if (layout.Tile(offset).Contains(args.Location))
                {
                    ChoiceClicked(first + offset);
                    return;
                }
            }
        }

        internal void Dismiss()
        {
            if (!IsPresented) return;
            IsPresented = false;
            ShowWindow(Handle, 0);
            ReleasePreviews();
            choices = null;
            originalTab = null;
        }

        private void ReleasePreviews()
        {
            foreach (IntPtr thumbnail in thumbnails) WindowPreview.DwmUnregisterThumbnail(thumbnail);
            thumbnails.Clear();
            live.Clear();
            foreach (var icon in icons.Values) icon.Dispose();
            icons.Clear();
            first = -1;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ReleasePreviews();
                label.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal struct PickerLayout
    {
        private readonly double dpi;
        private readonly int margin, gap, tileWidth, tileHeight, previewHeight;
        internal readonly Rectangle Bounds, PageIndicator;
        internal readonly int Columns, Capacity;

        internal PickerLayout(Rectangle area, int count, double dpi)
        {
            this.dpi = dpi;
            margin = Pixels(18, dpi);
            gap = Pixels(10, dpi);
            int available = Math.Max(100, area.Width - margin * 4);
            tileWidth = Math.Min(Pixels(238, dpi), available);
            previewHeight = Math.Min(tileWidth * 9 / 16, Math.Max(40, (area.Height - margin * 4) / 3));
            tileHeight = previewHeight + Pixels(41, dpi);
            Columns = Math.Max(1, Math.Min(count, (available + gap) / (tileWidth + gap)));
            int rows = count > Columns && area.Height >= (tileHeight + gap) * 2 + margin * 4 ? 2 : 1;
            Capacity = rows * Columns;
            int width = margin * 2 + Columns * tileWidth + (Columns - 1) * gap;
            int height = margin * 2 + rows * tileHeight + (rows - 1) * gap;
            int footer = count > Capacity ? Pixels(21, dpi) : 0;
            PageIndicator = new Rectangle(0, height - margin / 2, width, footer);
            height += footer;
            Bounds = new Rectangle(area.X + (area.Width - width) / 2,
                area.Y + (area.Height - height) / 2, width, height);
        }

        internal int Scale(int value) { return Pixels(value, dpi); }

        internal Rectangle Tile(int offset)
        {
            return new Rectangle(margin + offset % Columns * (tileWidth + gap),
                margin + offset / Columns * (tileHeight + gap), tileWidth, tileHeight);
        }

        internal Rectangle Preview(int offset)
        {
            Rectangle tile = Tile(offset);
            int inset = Scale(5);
            return new Rectangle(tile.X + inset, tile.Y + inset, tile.Width - inset * 2, previewHeight);
        }

        private static int Pixels(int value, double dpi) { return (int)Math.Round(value * dpi); }
    }

}
