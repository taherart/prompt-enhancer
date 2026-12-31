using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using System.Windows.Interop;

namespace PromptEnhancer
{
    /// <summary>Reads the selected text from, and writes text back to, whichever program is in front.</summary>
    internal sealed class TextBridge
    {
        private static readonly string[] BackupFormats =
        {
            DataFormats.UnicodeText, DataFormats.Rtf, DataFormats.Html, DataFormats.FileDrop, DataFormats.Dib, "PNG"
        };

        private const string PrivateFormat = "ExcludeClipboardContentFromMonitorProcessing";
        private readonly Window anchor;
        private string attempts; // what each copy attempt saw, for the log

        public TextBridge()
        {
            // Invisible window used to close an open context menu by briefly taking the focus.
            anchor = new Window();
            anchor.WindowStyle = WindowStyle.None;
            anchor.ShowInTaskbar = false;
            anchor.AllowsTransparency = true;
            anchor.Opacity = 0;
            anchor.Width = anchor.Height = 1;
            anchor.Left = anchor.Top = -32000;
            anchor.Title = "Prompt Enhancer helper";
            new WindowInteropHelper(anchor).EnsureHandle();
        }

        /// <summary>
        /// Reads the selection of the target window, or null when nothing is selected. The clipboard is left as it was.
        /// The target keeps the focus whenever possible: windows made of several web views, such as Electron apps,
        /// can put it on the wrong view after losing it.
        /// </summary>
        public async Task<string> CaptureAsync(IntPtr target, Native.POINT pt, bool viaButton)
        {
            await WaitForModifiersAsync();
            if (viaButton) await Task.Delay(80); // the click on the button closes most context menus by itself

            attempts = "";
            DataObject backup = await BackupAsync();
            string text = await ReadAsync(target, backup, viaButton ? 500 : 1000);
            // Not for browsers and Electron apps: their menus close on the click, and they may not get the focus back right.
            if (text == null && viaButton && !IsBrowser(target))
            {
                await CloseMenuAsync(target);
                text = await ReadAsync(target, backup, 1000);
            }
            for (int i = 0; i < 2 && text == null; i++) // does not depend on the focus; web pages need a moment to answer
            {
                Task<string> pointed = Task.Run(delegate { return SelectionAt(pt, -1); });
                if (await Task.WhenAny(pointed, Task.Delay(500)) == pointed && !string.IsNullOrWhiteSpace(pointed.Result)) text = pointed.Result;
                else await Task.Delay(150);
            }
            if (text == null) Log.Write("No selection read from " + NameOf(target) + " (" + Native.ClassOf(target) + "): " + attempts + "in front: " + (Native.GetForegroundWindow() == target));
            return text;
        }

        private async Task<string> ReadAsync(IntPtr target, DataObject backup, int copyTimeout)
        {
            if (!IsBrowser(target)) // browsers slow down once UI Automation is used on them
            {
                Task<string> direct = Task.Run(new Func<string>(ReadFocusedSelection));
                if (await Task.WhenAny(direct, Task.Delay(700)) == direct && !string.IsNullOrWhiteSpace(direct.Result)) return direct.Result;
            }

            uint before = Native.GetClipboardSequenceNumber();
            // Ctrl+C would interrupt a running command in a terminal, Ctrl+Insert does not.
            Native.SendChord(Native.VK_CONTROL, IsTerminal(target) ? Native.VK_INSERT : Native.VK_C);

            bool changed = false, copied = false;
            for (int i = 0; i < copyTimeout / 25 && !copied; i++)
            {
                await Task.Delay(25);
                changed = Native.GetClipboardSequenceNumber() != before;
                copied = changed && CopiedBy(target);
            }
            if (!copied)
            {
                attempts += changed ? "clipboard changed by another program (" + NameOf(Native.GetClipboardOwner()) + "); " : "no answer to the copy command; ";
                return null; // what is on the clipboard now is not ours to touch
            }
            await Task.Delay(40);

            string text = null;
            for (int i = 0; i < 8 && text == null; i++)
            {
                try { text = Clipboard.ContainsText() ? Clipboard.GetText(TextDataFormat.UnicodeText) : ""; }
                catch (ExternalException) { }
                if (text == null) await Task.Delay(40);
            }
            if (string.IsNullOrWhiteSpace(text)) attempts += text == null ? "clipboard was locked; " : "copied, but not as text; ";
            await RestoreAsync(backup);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }

        /// <summary>
        /// Whether the target program made the last clipboard change. Clipboard managers and remote desktop programs
        /// write to it as well, sometimes with older text.
        /// </summary>
        public static bool CopiedBy(IntPtr target)
        {
            IntPtr owner = Native.GetClipboardOwner();
            return owner == IntPtr.Zero || Native.ProcessOf(owner) == Native.ProcessOf(target)
                || Native.ClassOf(target) == "ApplicationFrameWindow"; // Store apps: the window belongs to a host process
        }

        private static string NameOf(IntPtr hwnd)
        {
            try { return Process.GetProcessById((int)Native.ProcessOf(hwnd)).ProcessName; }
            catch (Exception) { return "unknown"; }
        }

        /// <summary>
        /// Pastes text over the original selection, leaving the clipboard as it was. focusMoved says that the target lost
        /// the focus since the selection was read, even if its window is in front again.
        /// </summary>
        public async Task<bool> ReplaceAsync(IntPtr target, Native.POINT pt, string original, string text, bool focusMoved)
        {
            await WaitForModifiersAsync();
            if (focusMoved || Native.GetForegroundWindow() != target)
            {
                Native.ForceForeground(target);
                for (int i = 0; i < 20 && Native.GetForegroundWindow() != target; i++) await Task.Delay(25);
                if (Native.GetForegroundWindow() != target) return false;
                await Task.Delay(150);
                Task<bool> back = Task.Run(delegate { return RefocusSelection(pt, original); });
                if (await Task.WhenAny(back, Task.Delay(2000)) == back && !back.Result) return false; // never paste into another box
                await Task.Delay(50);
            }

            DataObject backup = await BackupAsync();
            if (!await SetTextAsync(text, true)) return false;
            await Task.Delay(150); // clipboard managers open the clipboard after each change, which would make the paste fail
            if (Native.GetForegroundWindow() != target) { await RestoreAsync(backup); return false; }

            if (IsTerminal(target)) Native.SendChord(Native.VK_SHIFT, Native.VK_INSERT);
            else Native.SendChord(Native.VK_CONTROL, Native.VK_V);
            await Task.Delay(700); // slow apps read the clipboard late
            await RestoreAsync(backup);
            return true;
        }

        /// <summary>Text the user copied, or null when there is none or its owner marked it as private, as password managers do.</summary>
        public static async Task<string> ReadCopiedAsync()
        {
            for (int i = 0; i < 10; i++)
            {
                try
                {
                    if (Clipboard.ContainsData(PrivateFormat) || !Clipboard.ContainsText()) return null;
                    string text = Clipboard.GetText(TextDataFormat.UnicodeText);
                    return string.IsNullOrWhiteSpace(text) ? null : text;
                }
                catch (ExternalException) { }
                await Task.Delay(40);
            }
            return null;
        }

        public static async Task<bool> SetTextAsync(string text, bool temporary)
        {
            var data = new DataObject();
            data.SetData(DataFormats.UnicodeText, text);
            if (temporary) HideFromHistory(data);
            return await PutAsync(data);
        }

        /// <summary>Whether the control under the pointer, or the focused one, has selected text.</summary>
        public static Task<bool> HasSelectionAsync(Native.POINT pt)
        {
            return Task.Run(delegate { return SelectionAt(pt, 1).Length > 0 || ReadFocusedSelection().Length > 0; });
        }

        private static string SelectionAt(Native.POINT pt, int maxLength)
        {
            string text;
            FindSelection(pt, maxLength, out text);
            return text;
        }

        /// <summary>The control at a point, or a close parent of it, that has selected text.</summary>
        private static AutomationElement FindSelection(Native.POINT pt, int maxLength, out string text)
        {
            text = "";
            try
            {
                AutomationElement el = AutomationElement.FromPoint(new Point(pt.X, pt.Y));
                for (int depth = 0; el != null && depth < 6; depth++)
                {
                    text = SelectionOf(el, maxLength);
                    if (text.Length > 0) return el;
                    el = TreeWalker.ControlViewWalker.GetParent(el);
                }
            }
            catch (Exception) { text = ""; } // the control vanished or does not support it
            return null;
        }

        /// <summary>
        /// Focuses the text box we read from, if it still has the same text selected. False when the focus is known
        /// to be in another box and could not be moved back.
        /// </summary>
        private static bool RefocusSelection(Native.POINT pt, string original)
        {
            string text = "", problem;
            if (Same(ReadFocusedSelection(), original)) return true;
            AutomationElement el = FindSelection(pt, -1, out text);
            if (el == null || !Same(text, original)) problem = "original selection not found, " + text.Length + " characters selected there";
            else
            {
                try
                {
                    el.SetFocus();
                    for (int i = 0; i < 10; i++)
                    {
                        if (Same(ReadFocusedSelection(), original)) return true;
                        Thread.Sleep(50);
                    }
                    problem = "focus did not move";
                }
                catch (Exception ex) { problem = ex.GetType().Name + " " + ex.Message; }
            }
            Log.Write("Could not return to the text box: " + problem);
            try
            {
                object pattern;
                AutomationElement focused = AutomationElement.FocusedElement;
                return focused == null || !focused.TryGetCurrentPattern(TextPattern.Pattern, out pattern); // unknown control: allow
            }
            catch (Exception) { return true; }
        }

        private static bool Same(string a, string b)
        {
            string[] none = null;
            return string.Join(" ", a.Split(none, StringSplitOptions.RemoveEmptyEntries)) == string.Join(" ", b.Split(none, StringSplitOptions.RemoveEmptyEntries));
        }

        private static string ReadFocusedSelection()
        {
            try { return SelectionOf(AutomationElement.FocusedElement, -1); }
            catch (Exception) { return ""; }
        }

        private static string SelectionOf(AutomationElement el, int maxLength)
        {
            object pattern;
            if (el == null || !el.TryGetCurrentPattern(TextPattern.Pattern, out pattern)) return "";
            TextPatternRange[] ranges = ((TextPattern)pattern).GetSelection();
            if (ranges == null) return "";
            string text = string.Join("\n", Array.ConvertAll(ranges, delegate(TextPatternRange r) { return r.GetText(maxLength); }));
            return text.Replace("\r\n", "\n").Replace('\r', '\n');
        }

        public static bool IsBrowser(IntPtr hwnd)
        {
            string cls = Native.ClassOf(hwnd);
            return cls.StartsWith("Chrome_WidgetWin") || cls == "MozillaWindowClass";
        }

        private async Task CloseMenuAsync(IntPtr target)
        {
            await Task.Delay(60);
            anchor.Show();
            Native.ForceForeground(new WindowInteropHelper(anchor).Handle);
            await Task.Delay(60);
            Native.ForceForeground(target);
            for (int i = 0; i < 12 && Native.GetForegroundWindow() != target; i++) await Task.Delay(25);
            anchor.Hide();
            await Task.Delay(100);
        }

        private static async Task WaitForModifiersAsync()
        {
            int[] keys = { Native.VK_CONTROL, Native.VK_MENU, Native.VK_SHIFT, Native.VK_LWIN, Native.VK_RWIN };
            for (int i = 0; i < 80 && Array.Exists(keys, Native.KeyDown); i++) await Task.Delay(25);
        }

        private static bool IsTerminal(IntPtr hwnd)
        {
            string cls = Native.ClassOf(hwnd);
            return cls == "CASCADIA_HOSTING_WINDOW_CLASS" || cls == "ConsoleWindowClass" || cls == "mintty" || cls == "PuTTY";
        }

        /// <summary>Copy of what is on the clipboard, or null when it is empty or holds nothing we can put back.</summary>
        private static async Task<DataObject> BackupAsync()
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                try
                {
                    IDataObject current = Clipboard.GetDataObject();
                    if (current == null) return null;
                    var copy = new DataObject();
                    bool any = false;
                    foreach (string format in BackupFormats)
                    {
                        if (!current.GetDataPresent(format, false)) continue;
                        object value = current.GetData(format, false);
                        if (value is string || value is string[] || value is MemoryStream) { copy.SetData(format, value, false); any = true; }
                    }
                    return any ? copy : null;
                }
                catch (ExternalException) { } // another program has the clipboard open
                await Task.Delay(30);
            }
            return null;
        }

        private static async Task RestoreAsync(DataObject backup)
        {
            if (backup == null) return;
            HideFromHistory(backup);
            await PutAsync(backup);
        }

        private static void HideFromHistory(DataObject data)
        {
            data.SetData(PrivateFormat, new MemoryStream(new byte[4]), false);
        }

        private static async Task<bool> PutAsync(DataObject data)
        {
            bool set = false;
            for (int i = 0; i < 10 && !set; i++)
            {
                try { Clipboard.SetDataObject(data, false); set = true; }
                catch (ExternalException) { }
                if (!set) await Task.Delay(50);
            }
            // The text can be pasted from here on. Flushing only makes it outlive this program, and it often fails
            // at first because clipboard managers open the clipboard as soon as it changes.
            for (int i = 0; set && i < 10; i++)
            {
                await Task.Delay(30);
                try { Clipboard.Flush(); break; }
                catch (ExternalException) { }
            }
            return set;
        }
    }
}
