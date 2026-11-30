using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Automation;

namespace SamsungTabSwitch
{
    internal sealed class Choice
    {
        internal readonly IntPtr Window;
        internal readonly uint Process;
        internal readonly string Title;
        internal readonly bool Samsung;
        internal readonly string Key;
        internal readonly string TabId;
        internal readonly bool Selected;
        internal readonly AutomationElement Element;

        internal Choice(IntPtr window, uint process, string title, bool samsung,
            AutomationElement element = null, string tabId = null, bool selected = false)
        {
            Window = window;
            Process = process;
            Title = title;
            Samsung = samsung;
            Element = element;
            TabId = tabId;
            Selected = selected;
            Key = process + "/" + window.ToInt64() + "/" + tabId;
        }
    }

    internal sealed class Catalog : IDisposable
    {
        private readonly object gate = new object();
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private readonly SwitchHistory history = new SwitchHistory();
        private readonly HashSet<IntPtr> dirtyTabs = new HashSet<IntPtr>();
        private readonly Dictionary<IntPtr, List<Choice>> tabCache = new Dictionary<IntPtr, List<Choice>>();
        private readonly Dictionary<IntPtr, TabEvents> subscriptions = new Dictionary<IntPtr, TabEvents>();
        private readonly PreviewCache previews;
        private readonly Thread worker;
        private List<Choice> windows = new List<Choice>();
        private List<Choice> latest = new List<Choice>();
        private bool windowListDirty = true, stopped;
        private Choice selection;
        private long selectionVersion;
        private TabPreviewBatch preparing;
        private string lastObservedPreview;
        internal event Action PickerPreparationFinished;

        internal Catalog(PreviewCache previews = null)
        {
            this.previews = previews;
            worker = new Thread(Run) { IsBackground = true, Name = "Samsung tab accessibility" };
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
        }

        internal List<Choice> Snapshot()
        {
            lock (gate) return history.Order(latest);
        }

        internal bool PreparingPreviews
        {
            get { lock (gate) return preparing != null; }
        }

        internal void PreparePreviews(Choice original, Action<int, int> completed, List<Choice> visible = null)
        {
            lock (gate)
            {
                if (stopped || preparing != null || previews == null) return;
                var tabs = (visible ?? latest).Where(item => item.Window == original.Window && item.Element != null).ToList();
                if (tabs.Count == 0) return;
                if (visible != null && tabs.All(previews.HasImage)) return;
                preparing = new TabPreviewBatch(original, tabs, completed);
                wake.Set();
            }
        }

        internal bool CancelPreviewPreparation(bool manualOnlyResult = false)
        {
            lock (gate)
            {
                if (preparing == null) return false;
                preparing.Cancel();
                return !manualOnlyResult || !preparing.FromPicker;
            }
        }

        internal List<Choice> Snapshot(out string current, bool reconcileForeground = false)
        {
            lock (gate)
            {
                if (reconcileForeground && preparing == null)
                    ObserveWindow(Native.GetForegroundWindow());
                current = history.Current;
                return history.Order(latest);
            }
        }

        internal void WindowChanged(uint kind, IntPtr window)
        {
            lock (gate)
            {
                if (stopped) return;
                bool foreground = kind == Native.EventForeground;
                bool titleOnly = kind == Native.EventName;
                var known = windows.Find(item => item.Window == window);
                if (titleOnly && (known == null || !known.Samsung) && window != Native.GetForegroundWindow())
                    return;
                if ((foreground || titleOnly) && preparing == null && window == Native.GetForegroundWindow())
                    ObserveWindow(window);
                if (known != null && known.Samsung)
                    dirtyTabs.Add(window);
                if (!titleOnly || known == null || !known.Samsung)
                    windowListDirty = true;
                wake.Set();
            }
        }

        internal bool IsTrackedWindow(IntPtr window)
        {
            lock (gate) return windows.Exists(item => item.Window == window);
        }

        internal void Commit(Choice choice)
        {
            lock (gate)
            {
                if (stopped) return;
                history.Commit(choice);
                selection = choice.Element == null ? null : choice;
                selectionVersion++;
                wake.Set();
            }
        }

        private void ObserveWindow(IntPtr window)
        {
            var tabs = latest.Where(item => item.Window == window).ToList();
            var known = tabs.FirstOrDefault();
            if (known == null) return;
            var observed = known.Samsung
                ? BrowserTabs.MatchTitle(tabs, Native.WindowTitle(window)) ?? tabs.Find(t => t.Selected)
                : known;
            if (observed != null) history.Observe(observed);
        }

        private void TabsChanged(IntPtr window, string selectedKey)
        {
            lock (gate)
            {
                if (stopped) return;
                if (preparing == null && selectedKey != null && Native.GetForegroundWindow() == window)
                {
                    var tab = latest.Find(item => item.Window == window && item.Key == selectedKey);
                    if (tab != null)
                    {
                        var title = BrowserTabs.MatchTitle(latest.FindAll(t => t.Window == window), Native.WindowTitle(window));
                        if (title == null || title.Key == tab.Key) history.Observe(tab);
                    }
                }
                dirtyTabs.Add(window);
                wake.Set();
            }
        }

        private void Run()
        {
            try
            {
                while (true)
                {
                    Choice request;
                    long version;
                    TabPreviewBatch batch;
                    bool refreshWindows;
                    HashSet<IntPtr> refreshTabs;
                    lock (gate)
                    {
                        if (stopped) return;
                        request = selection;
                        selection = null;
                        batch = preparing;
                        version = selectionVersion;
                        refreshWindows = windowListDirty;
                        windowListDirty = false;
                        refreshTabs = new HashSet<IntPtr>(dirtyTabs);
                        dirtyTabs.Clear();
                    }
                    if (batch != null)
                    {
                        batch.Run(previews);
                        refreshTabs.Add(batch.Original.Window);
                        lock (gate) preparing = null;
                        var finished = PickerPreparationFinished;
                        if (batch.FromPicker && finished != null) finished();
                    }
                    if (request != null)
                    {
                        bool selected = Native.Matches(request) && BrowserTabs.Select(request,
                            delegate { lock (gate) return !stopped && version == selectionVersion; });
                        if (selected && Native.SameWindow(request)) Native.DismissTabHover(request.Window);
                        lock (gate)
                        {
                            if (version == selectionVersion) history.Complete(request, selected);
                        }
                        refreshTabs.Add(request.Window);
                    }

                    if (refreshWindows || refreshTabs.Count != 0)
                        Refresh(refreshWindows, refreshTabs);
                    wake.WaitOne();
                }
            }
            finally
            {
                lock (gate) stopped = true;
                foreach (var events in subscriptions.Values) events.Dispose();
                lock (gate) wake.Dispose();
            }
        }

        private void Refresh(bool refreshWindows, HashSet<IntPtr> refreshTabs)
        {
            var currentWindows = refreshWindows ? Native.Windows() : windows;
            if (refreshWindows)
            {
                var stillOpen = new HashSet<IntPtr>(currentWindows.Where(item => item.Samsung).Select(item => item.Window));
                foreach (var closed in tabCache.Keys.Where(window => !stillOpen.Contains(window)).ToList())
                {
                    tabCache.Remove(closed);
                    TabEvents events;
                    if (subscriptions.TryGetValue(closed, out events))
                    {
                        subscriptions.Remove(closed);
                        events.Dispose();
                    }
                }
            }

            var next = new List<Choice>();
            var backgroundTabs = new List<Choice>();
            foreach (var window in currentWindows)
            {
                List<Choice> tabs = null;
                if (window.Samsung)
                {
                    if (!tabCache.TryGetValue(window.Window, out tabs) || refreshTabs.Contains(window.Window))
                    {
                        AutomationElement strip;
                        var previous = tabs;
                        tabs = BrowserTabs.Read(window, out strip);
                        if (tabs.Count == 0 && previous != null && previous.Count != 0) tabs = previous;
                        tabCache[window.Window] = tabs;
                        TabEvents existing;
                        if (strip != null && (!subscriptions.TryGetValue(window.Window, out existing) || !existing.Matches(strip)))
                        {
                            if (existing != null) existing.Dispose();
                            var events = new TabEvents(strip, window, key => TabsChanged(window.Window, key));
                            subscriptions[window.Window] = events;
                        }
                    }
                }
                if (tabs == null || tabs.Count == 0)
                    next.Add(window);
                else
                {
                    var selected = tabs.Find(tab => tab.Selected);
                    next.Add(selected ?? window);
                    backgroundTabs.AddRange(tabs.Where(tab => !object.ReferenceEquals(tab, selected)));
                }
            }
            next.AddRange(backgroundTabs);

            IntPtr foreground = Native.GetForegroundWindow();
            var observed = next.Find(item => item.Window == foreground && (item.Element == null || item.Selected));
            lock (gate)
            {
                windows = currentWindows;
                latest = next;
                if (observed != null && foreground == Native.GetForegroundWindow() && preparing == null)
                {
                    var confirmed = observed.Samsung ? BrowserTabs.MatchTitle(
                        latest.FindAll(item => item.Window == foreground), Native.WindowTitle(foreground)) : null;
                    observed = confirmed ?? observed;
                    history.Observe(observed);
                }
                history.Prune(next);
            }
            if (previews != null)
            {
                string currentPreview = observed == null || observed.Element == null ? null :
                    observed.Key + "\0" + observed.Title;
                if (currentPreview != lastObservedPreview && currentPreview != null)
                    previews.Remember(observed);
                lastObservedPreview = currentPreview;
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (stopped) return;
                stopped = true;
                if (preparing != null) preparing.Cancel();
                wake.Set();
            }
        }
    }

    internal sealed class TabPreviewBatch
    {
        private readonly List<Choice> tabs;
        private readonly Action<int, int> completed;
        private volatile bool cancelled;

        internal TabPreviewBatch(Choice original, List<Choice> tabs, Action<int, int> completed)
        {
            Original = original;
            this.tabs = tabs;
            this.completed = completed;
        }

        internal Choice Original { get; private set; }
        internal bool FromPicker { get { return completed == null; } }
        internal void Cancel() { cancelled = true; }

        internal void Run(PreviewCache previews)
        {
            for (int retry = 0; retry < 10 && !cancelled && !Native.SameWindow(Original); retry++)
                Thread.Sleep(15);

            Choice last = Original;
            try
            {
                foreach (var tab in tabs)
                {
                    if (!CanContinue() || !BrowserTabs.IsSelected(last)) break;
                    if (previews.HasImage(tab)) continue;
                    if (tab.Key != last.Key)
                    {
                        if (!BrowserTabs.Select(tab, CanContinue))
                        {
                            if (BrowserTabs.IsSelected(tab)) last = tab;
                            break;
                        }
                        last = tab;
                        Thread.Sleep(140);
                    }
                    for (int attempt = 0; attempt < 2 && CanContinue(); attempt++)
                    {
                        if (previews.CaptureSelected(tab)) break;
                        if (attempt == 0) Thread.Sleep(100);
                    }
                }
            }
            finally
            {
                if (last.Key != Original.Key && Native.SameWindow(Original) && BrowserTabs.IsSelected(last))
                    BrowserTabs.Select(Original);
                if (Native.SameWindow(Original)) Native.DismissTabHover(Original.Window);
            }
            if (!cancelled && completed != null) completed(tabs.Count(previews.HasImage), tabs.Count);
        }

        private bool CanContinue()
        {
            return !cancelled && Native.SameWindow(Original) && !WindowPreview.EnergySaverOn;
        }
    }

    internal sealed class SwitchHistory
    {
        private readonly Dictionary<string, long> recent = new Dictionary<string, long>();
        private long clock;
        private string current;
        private Choice pending;
        private int pendingUntil;
        private long previousRank;
        private string previousCurrent;

        internal string Current { get { return current; } }

        internal void Commit(Choice choice)
        {
            previousCurrent = current;
            recent.TryGetValue(choice.Key, out previousRank);
            pending = choice;
            pendingUntil = unchecked(Environment.TickCount + 1000);
            Promote(choice);
        }

        internal void Complete(Choice choice, bool selected)
        {
            if (!object.ReferenceEquals(pending, choice)) return;
            if (!selected)
            {
                if (previousRank == 0) recent.Remove(choice.Key);
                else recent[choice.Key] = previousRank;
                current = previousCurrent;
            }
            pending = null;
        }

        internal void Observe(Choice choice)
        {
            if (pending != null && unchecked(pendingUntil - Environment.TickCount) > 0)
            {
                if (pending.Key != choice.Key) return;
            }
            pending = null;
            Promote(choice);
        }

        private void Promote(Choice choice)
        {
            if (current == choice.Key) return;
            current = choice.Key;
            recent[current] = ++clock;
        }

        internal List<Choice> Order(List<Choice> entries)
        {
            return entries.OrderByDescending(item =>
            {
                long rank;
                return recent.TryGetValue(item.Key, out rank) ? rank : 0;
            }).ToList();
        }

        internal void Prune(List<Choice> entries)
        {
            var existing = new HashSet<string>(entries.Select(item => item.Key));
            foreach (string key in recent.Keys.Where(key => !existing.Contains(key)).ToList())
                recent.Remove(key);
        }
    }

    internal sealed class TabEvents : IDisposable
    {
        private readonly AutomationElement strip;
        private readonly AutomationEventHandler selection;
        private readonly StructureChangedEventHandler structure;

        internal TabEvents(AutomationElement strip, Choice window, Action<string> changed)
        {
            this.strip = strip;
            selection = delegate(object sender, AutomationEventArgs e)
            {
                string key = null;
                BrowserTabs.TryAutomation(delegate
                {
                    var tab = sender as AutomationElement;
                    if (tab != null && tab.Current.ControlType == ControlType.TabItem)
                        key = window.Key + string.Join(".", tab.GetRuntimeId());
                });
                changed(key);
            };
            structure = delegate { changed(null); };
            BrowserTabs.TryAutomation(delegate
            {
                Automation.AddAutomationEventHandler(SelectionItemPattern.ElementSelectedEvent,
                    strip, TreeScope.Descendants, selection);
            });
            BrowserTabs.TryAutomation(delegate
            {
                Automation.AddStructureChangedEventHandler(strip, TreeScope.Subtree, structure);
            });
        }

        internal bool Matches(AutomationElement candidate)
        {
            bool same = false;
            BrowserTabs.TryAutomation(delegate { same = Automation.Compare(strip, candidate); });
            return same;
        }

        public void Dispose()
        {
            BrowserTabs.TryAutomation(delegate
            {
                Automation.RemoveAutomationEventHandler(SelectionItemPattern.ElementSelectedEvent, strip, selection);
            });
            BrowserTabs.TryAutomation(delegate { Automation.RemoveStructureChangedEventHandler(strip, structure); });
        }
    }

    internal static class BrowserTabs
    {
        private static readonly TreeWalker Walker = TreeWalker.RawViewWalker;
        private static readonly string[] CaptionSuffixes = { " - Samsung Browser", " – Samsung Browser", " - Samsung Internet", " – Samsung Internet" };

        internal static Choice MatchTitle(List<Choice> tabs, string caption)
        {
            string page = caption;
            foreach (string product in CaptionSuffixes)
            {
                if (!caption.EndsWith(product, StringComparison.OrdinalIgnoreCase)) continue;
                page = caption.Substring(0, caption.Length - product.Length);
                break;
            }
            Choice match = null;
            foreach (var tab in tabs)
            {
                if (tab.Element == null || string.IsNullOrEmpty(tab.Title)) continue;
                if (page != tab.Title) continue;
                if (match != null) return null;
                match = tab;
            }
            return match;
        }

        internal static List<Choice> Read(Choice window)
        {
            AutomationElement strip;
            return Read(window, out strip);
        }

        internal static List<Choice> Read(Choice window, out AutomationElement strip)
        {
            var tabs = new List<Choice>();
            AutomationElement foundStrip = null;
            TryAutomation(delegate
            {
                var root = AutomationElement.FromHandle(window.Window);
                var pending = new Queue<AutomationElement>();
                pending.Enqueue(root);
                int visited = 0;
                while (pending.Count != 0 && visited++ < 700)
                {
                    var element = pending.Dequeue();
                    var type = element.Current.ControlType;
                    if (type == ControlType.Document)
                        continue;

                    if (type == ControlType.TabItem)
                    {
                        if (foundStrip == null)
                            foundStrip = Walker.GetParent(element);
                        object value;
                        bool selected = element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out value)
                            && ((SelectionItemPattern)value).Current.IsSelected;
                        string id = string.Join(".", element.GetRuntimeId());
                        string title = element.Current.Name;
                        tabs.Add(new Choice(window.Window, window.Process,
                            title, true, element, id, selected));
                        continue;
                    }

                    for (var child = Walker.GetFirstChild(element); child != null && pending.Count < 700;
                         child = Walker.GetNextSibling(child))
                        pending.Enqueue(child);
                }
            });
            if (tabs.Count > 0 && !tabs.Exists(t => t.Selected))
            {
                var active = MatchTitle(tabs, Native.WindowTitle(window.Window));
                if (active != null) tabs[tabs.IndexOf(active)] = new Choice(active.Window, active.Process,
                    active.Title, true, active.Element, active.TabId, true);
            }
            strip = foundStrip;
            return tabs;
        }

        internal static bool Select(Choice choice, Func<bool> canContinue = null)
        {
            if (IsSelected(choice)) return true;
            if (canContinue != null && !canContinue()) return false;
            // Hit-test the actual tab header. Leave the real pointer and its hover target alone.
            bool pressed = false;
            TryAutomation(delegate
            {
                var bounds = choice.Element.Current.BoundingRectangle;
                if (bounds.IsEmpty || bounds.Width < 3 || bounds.Height < 3) return;
                var point = new System.Windows.Point(bounds.Left + bounds.Width * 0.45, bounds.Top + bounds.Height / 2);
                var hit = AutomationElement.FromPoint(point);
                for (int depth = 0; depth < 6 && hit != null; depth++, hit = Walker.GetParent(hit))
                {
                    if (hit.Current.ControlType == ControlType.Button) return;
                    if (hit.Current.ControlType != ControlType.TabItem) continue;
                    if (Automation.Compare(hit, choice.Element) && (canContinue == null || canContinue()))
                        pressed = Native.PressTabHeader(choice, new System.Drawing.Point((int)point.X, (int)point.Y));
                    break;
                }
            });
            if (pressed && WaitForSelection(choice, 3)) return true;
            if (canContinue != null && !canContinue()) return false;
            TryAutomation(delegate
            {
                object pattern;
                if (choice.Element.TryGetCurrentPattern(InvokePattern.Pattern, out pattern))
                    ((InvokePattern)pattern).Invoke();
                else if (choice.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pattern))
                    ((SelectionItemPattern)pattern).Select();
            });
            if (WaitForSelection(choice, 3)) return true;
            for (int attempt = 0; attempt < 4 && !Native.SameWindow(choice); attempt++)
                Thread.Sleep(15);
            if (!Native.SameWindow(choice) || Native.GetAsyncKeyState(Native.Alt) < 0 ||
                Native.GetAsyncKeyState(Native.Control) < 0 || Native.GetAsyncKeyState(Native.Shift) < 0)
                return false;

            // Chromium's tab controls do not always implement the selection action.
            // Use the browser's own tab navigation and check the target after each step.
            var tabs = Read(new Choice(choice.Window, choice.Process, "", true));
            int current = tabs.FindIndex(tab => tab.Selected);
            int target = tabs.FindIndex(tab => tab.Key == choice.Key);
            if (current < 0 || target < 0) return false;
            int forward = (target - current + tabs.Count) % tabs.Count;
            if (target < 8 || target == tabs.Count - 1)
            {
                if (!Native.SameWindow(choice) || (canContinue != null && !canContinue())) return false;
                Native.BrowserShortcut(target < 8 ? 0x31 + target : 0x39);
                if (WaitForSelection(choice, 5)) return true;
                // The order can differ from UI Automation in a grouped or vertical tab strip.
                tabs = Read(new Choice(choice.Window, choice.Process, "", true));
                current = tabs.FindIndex(tab => tab.Selected);
                target = tabs.FindIndex(tab => tab.Key == choice.Key);
                if (current < 0 || target < 0) return false;
                forward = (target - current + tabs.Count) % tabs.Count;
            }
            bool reverse = forward > tabs.Count / 2;
            int expectedSteps = reverse ? tabs.Count - forward : forward;
            int limit = Math.Min(tabs.Count, expectedSteps + 4);
            for (int step = 0; step < limit && Native.SameWindow(choice); step++)
            {
                if (canContinue != null && !canContinue()) return false;
                if (Native.GetAsyncKeyState(Native.Alt) < 0 ||
                    Native.GetAsyncKeyState(Native.Control) < 0 || Native.GetAsyncKeyState(Native.Shift) < 0)
                    break;
                Native.BrowserShortcut(reverse ? 0x21 : 0x22); // Ctrl+Page Up / Page Down
                if (WaitForSelection(choice, 3)) return true;
            }
            return false;
        }

        private static bool WaitForSelection(Choice choice, int attempts)
        {
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                if (IsSelected(choice)) return true;
                Thread.Sleep(20);
            }
            return IsSelected(choice);
        }

        internal static bool IsSelected(Choice choice)
        {
            bool selected = false;
            bool canReadSelection = false;
            TryAutomation(delegate
            {
                object pattern;
                if (choice.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pattern))
                {
                    canReadSelection = true;
                    selected = ((SelectionItemPattern)pattern).Current.IsSelected;
                }
            });
            if (canReadSelection) return selected;
            var match = MatchTitle(Read(new Choice(choice.Window, choice.Process, "", true)),
                Native.WindowTitle(choice.Window));
            return match != null && match.Key == choice.Key;
        }

        internal static void TryAutomation(Action action)
        {
            try { action(); }
            catch (ElementNotAvailableException) { }
            catch (ElementNotEnabledException) { }
            catch (System.Runtime.InteropServices.COMException) { }
            catch (UnauthorizedAccessException) { }
            catch (InvalidOperationException) { }
            catch (ArgumentException) { }
        }
    }
}
