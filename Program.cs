// Novo arquivo do lua_walpapers: suporte a "desktop" nos wallpapers.
// info.json do wallpaper:  "permissions": ["desktop","exec"],
//   "desktop": { "freeIcons": true, "hideTaskbar": true },   (opcional, padrao true)
//   "dock": "dock.html"                                      (opcional: dock real, janela topmost)
// A pagina do dock envia chrome.webview.postMessage("alvo") e o app abre (precisa da permissao "exec").
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class Desk
{
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("shell32.dll")] static extern UIntPtr SHAppBarMessage(uint m, ref APPBARDATA d);
    [StructLayout(LayoutKind.Sequential)]
    struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public int l, t, r, b; public IntPtr lParam; }

    const int GWL_STYLE = -16, LVS_AUTOARRANGE = 0x100, LVS_EX_SNAPTOGRID = 0x80000;
    const int LVM_GETEXT = 0x1037, LVM_SETEXT = 0x1036;

    static bool active, wantFree, wantHide, origAuto, origSnap, origCaptured;
    static uint origTray;
    static System.Windows.Forms.Timer timer;
    static DockForm dock;

    static IntPtr DesktopList()
    {
        IntPtr found = IntPtr.Zero;
        IntPtr pm = FindWindow("Progman", null);
        IntPtr d = FindWindowEx(pm, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (d != IntPtr.Zero) { found = FindWindowEx(d, IntPtr.Zero, "SysListView32", null); if (found != IntPtr.Zero) return found; }
        EnumWindows((h, l) =>
        {
            IntPtr def = FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (def != IntPtr.Zero)
            {
                IntPtr lv = FindWindowEx(def, IntPtr.Zero, "SysListView32", null);
                if (lv != IntPtr.Zero) { found = lv; return false; }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    static void SetIcons(bool free)
    {
        IntPtr lv = DesktopList();
        if (lv == IntPtr.Zero) return;
        int st = GetWindowLong(lv, GWL_STYLE);
        SetWindowLong(lv, GWL_STYLE, free ? st & ~LVS_AUTOARRANGE : st | LVS_AUTOARRANGE);
        SendMessage(lv, LVM_SETEXT, (IntPtr)LVS_EX_SNAPTOGRID, free ? IntPtr.Zero : (IntPtr)LVS_EX_SNAPTOGRID);
    }

    static APPBARDATA Bar()
    {
        APPBARDATA d = new APPBARDATA();
        d.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
        d.hWnd = FindWindow("Shell_TrayWnd", null);
        return d;
    }

    static void SetTray(uint flags)
    {
        APPBARDATA d = Bar();
        d.lParam = (IntPtr)flags;
        SHAppBarMessage(0xA, ref d); // ABM_SETSTATE
    }

    static bool Flag(Dictionary<string, object> c, string k)
    {
        return c == null || !c.ContainsKey(k) || Convert.ToBoolean(c[k]);
    }

    public static void Apply(string id, string dir)
    {
        Restore();
        if (id == null || dir == null) return;
        string[] g = Store.Granted(id, dir);
        if (Array.IndexOf(g, "desktop") < 0) return;
        Dictionary<string, object> info = Store.Read(Path.Combine(dir, "info.json"));
        Dictionary<string, object> cfg = info.ContainsKey("desktop") ? info["desktop"] as Dictionary<string, object> : null;
        wantFree = Flag(cfg, "freeIcons");
        wantHide = Flag(cfg, "hideTaskbar");

        IntPtr lv = DesktopList();
        if (lv != IntPtr.Zero)
        {
            origAuto = (GetWindowLong(lv, GWL_STYLE) & LVS_AUTOARRANGE) != 0;
            origSnap = ((long)SendMessage(lv, LVM_GETEXT, IntPtr.Zero, IntPtr.Zero) & LVS_EX_SNAPTOGRID) != 0;
        }
        APPBARDATA d = Bar();
        origTray = SHAppBarMessage(4, ref d).ToUInt32(); // ABM_GETSTATE
        origCaptured = true;
        active = true;
        Tick();
        timer = new System.Windows.Forms.Timer();
        timer.Interval = 5000;
        timer.Tick += (s, e) => Tick();
        timer.Start();

        string df = Store.Str(info, "dock");
        if (df != null && Store.ValidId(df) && File.Exists(Path.Combine(dir, df)))
        {
            dock = new DockForm("https://lib.local/" + id + "/" + Uri.EscapeUriString(df), Array.IndexOf(g, "exec") >= 0);
            dock.Show();
        }
    }

    static void Tick()
    {
        if (!active) return;
        if (wantFree) SetIcons(true);
        if (wantHide) SetTray((origTray & ~1u) | 1u); // ABS_AUTOHIDE
    }

    public static void Restore()
    {
        if (timer != null) { timer.Stop(); timer.Dispose(); timer = null; }
        if (dock != null) { try { dock.Close(); } catch { } dock = null; }
        if (!active || !origCaptured) { active = false; return; }
        active = false;
        try
        {
            IntPtr lv = DesktopList();
            if (wantFree && lv != IntPtr.Zero)
            {
                int st = GetWindowLong(lv, GWL_STYLE);
                SetWindowLong(lv, GWL_STYLE, origAuto ? st | LVS_AUTOARRANGE : st & ~LVS_AUTOARRANGE);
                SendMessage(lv, LVM_SETEXT, (IntPtr)LVS_EX_SNAPTOGRID, origSnap ? (IntPtr)LVS_EX_SNAPTOGRID : IntPtr.Zero);
            }
            if (wantHide) SetTray(origTray);
        }
        catch { }
    }
}

class DockForm : Form
{
    static readonly Color Key = Color.FromArgb(255, 0, 255);
    WebView2 web = new WebView2();
    readonly string url;
    readonly bool canExec;

    public DockForm(string url, bool canExec)
    {
        this.url = url;
        this.canExec = canExec;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Key;
        TransparencyKey = Key;
        Rectangle b = Screen.PrimaryScreen.Bounds;
        Size = new Size(Math.Min(720, b.Width), 150);
        Location = new Point(b.Left + (b.Width - Width) / 2, b.Bottom - Height - 6);
        web.Dock = DockStyle.Fill;
        Controls.Add(web);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x80; // NOACTIVATE | TOOLWINDOW
            return cp;
        }
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!await Wv.Ensure(this, () => web, w => web = w)) return;
        CoreWebView2 c = web.CoreWebView2;
        try { web.DefaultBackgroundColor = Key; } catch { }
        c.Settings.AreDefaultContextMenusEnabled = false;
        c.Settings.AreDevToolsEnabled = false;
        c.SetVirtualHostNameToFolderMapping("lib.local", Store.Lib, CoreWebView2HostResourceAccessKind.Allow);
        c.WebMessageReceived += (s, ev) =>
        {
            if (!canExec) return;
            try { string t = ev.TryGetWebMessageAsString(); if (!string.IsNullOrEmpty(t)) System.Diagnostics.Process.Start(t); } catch { }
        };
        c.Navigate(url);
    }
}
