// Netbeast - keys that work anywhere, also in a game: written as "Ctrl+Alt+V", and a box to set one by pressing it
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

static class HotKeys
{
    // The two numbers Windows wants. False: no key set, or not one that can be used
    public static bool Parse(string text, out uint mod, out uint vk)
    {
        mod = vk = 0;
        if (string.IsNullOrEmpty(text))
            return false;
        foreach (var p in text.Split('+'))
        {
            var t = p.Trim();
            if (t == "Ctrl")
                mod |= 2;
            else if (t == "Alt")
                mod |= 1;
            else if (t == "Shift")
                mod |= 4;
            else
            {
                Keys k;
                int n;
                if (vk != 0)
                    return false;
                if (t.Length == 1 && char.IsDigit(t[0]))
                    k = Keys.D0 + (t[0] - '0');
                else if (int.TryParse(t, out n) || !Enum.TryParse(t, out k))
                    return false;
                vk = (uint)k;
            }
        }
        return vk != 0 && Good((Keys)vk, mod);
    }

    static bool Alone(Keys k)
    {
        return (k >= Keys.F1 && k <= Keys.F24) || k == Keys.Pause || k == Keys.Scroll;
    }

    // A letter by itself would be taken from everything you type
    static bool Good(Keys k, uint mod)
    {
        if (Alone(k))
            return true;
        bool plain =
            (k >= Keys.A && k <= Keys.Z)
            || (k >= Keys.D0 && k <= Keys.D9)
            || (k >= Keys.NumPad0 && k <= Keys.Divide)
            || new[]
            {
                Keys.Space,
                Keys.Insert,
                Keys.Home,
                Keys.End,
                Keys.PageUp,
                Keys.PageDown,
                Keys.Up,
                Keys.Down,
                Keys.Left,
                Keys.Right,
            }.Contains(k);
        return plain && (mod & 3) != 0;
    }

    // The name of another thing that has this same key, or null. all: name and key of each
    public static string SameAs(string key, string mine, string[][] all)
    {
        if (string.IsNullOrEmpty(key))
            return null;
        foreach (var o in all)
            if (o[0] != mine && !string.IsNullOrEmpty(o[1]) && string.Equals(o[1], key, StringComparison.OrdinalIgnoreCase))
                return o[0];
        return null;
    }

    // What was pressed, or null when it can't be a hotkey
    public static string Name(Keys pressed)
    {
        var k = pressed & Keys.KeyCode;
        uint mod = ((pressed & Keys.Control) != 0 ? 2u : 0) | ((pressed & Keys.Alt) != 0 ? 1u : 0) | ((pressed & Keys.Shift) != 0 ? 4u : 0);
        if (!Good(k, mod))
            return null;
        return ((mod & 2) != 0 ? "Ctrl+" : "")
            + ((mod & 1) != 0 ? "Alt+" : "")
            + ((mod & 4) != 0 ? "Shift+" : "")
            + (k >= Keys.D0 && k <= Keys.D9 ? ((char)('0' + (k - Keys.D0))).ToString() : k.ToString());
    }
}

// Click it, press the key. Backspace: no key
class KeyBox : TextBox
{
    public event Action<string> Picked;
    string key;
    readonly bool none;

    public KeyBox(string now, bool mayBeEmpty)
    {
        key = now ?? "";
        none = mayBeEmpty;
        ReadOnly = true;
        BackColor = Theme.PanelHi;
        ForeColor = Color.White;
        BorderStyle = BorderStyle.FixedSingle;
        Cursor = Cursors.Hand;
        TextAlign = HorizontalAlignment.Center;
        Show(false);
    }

    void Show(bool asking)
    {
        Text =
            asking ? "Press the keys\u2026"
            : key == "" ? "No key set"
            : key;
    }

    protected override void OnEnter(EventArgs e)
    {
        base.OnEnter(e);
        Show(true);
    }

    protected override void OnLeave(EventArgs e)
    {
        base.OnLeave(e);
        Show(false);
    }

    protected override bool ProcessCmdKey(ref Message m, Keys k)
    {
        if ((k & Keys.KeyCode) == Keys.Tab || k == Keys.Escape)
            return base.ProcessCmdKey(ref m, k);
        Press(k);
        return true;
    }

    internal void Press(Keys k)
    {
        if (none && (k == Keys.Back || k == Keys.Delete))
            Set("");
        else
        {
            var n = HotKeys.Name(k);
            if (n != null)
                Set(n);
            else if ((k & Keys.KeyCode) != Keys.ControlKey && (k & Keys.KeyCode) != Keys.Menu && (k & Keys.KeyCode) != Keys.ShiftKey)
                Text = "Add Ctrl or Alt";
        }
    }

    void Set(string n)
    {
        key = n;
        Show(false);
        var p = Picked;
        if (p != null)
            p(n);
    }
}
