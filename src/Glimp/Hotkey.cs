using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Glimp;

[Flags]
public enum Mods { None = 0, Ctrl = 1, Alt = 2, Shift = 4, Win = 8 }

/// <summary>Een sneltoets: één willekeurige toets plus optionele modifiers.</summary>
public sealed record Hotkey(int Vk, Mods Mods)
{
    [JsonIgnore] public bool IsEmpty => Vk == 0;
    public static readonly Hotkey None = new(0, Mods.None);

    public override string ToString()
    {
        if (IsEmpty) return L.T("key.none");
        var parts = new List<string>();
        if (Mods.HasFlag(Mods.Ctrl)) parts.Add(L.T("key.ctrl"));
        if (Mods.HasFlag(Mods.Alt)) parts.Add("Alt");
        if (Mods.HasFlag(Mods.Shift)) parts.Add(L.T("key.shift"));
        if (Mods.HasFlag(Mods.Win)) parts.Add("Win");
        parts.Add(KeyName(Vk));
        return string.Join(" + ", parts);
    }

    public static bool IsModifierVk(int vk) => vk is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5;

    private static readonly Dictionary<int, string> Names = new()
    {
        [0x13] = "Pause", [0x91] = "Scroll Lock", [0x14] = "Caps Lock", [0x90] = "Num Lock",
        [0x0D] = "Enter", [0x1B] = "Esc", [0x09] = "Tab", [0x08] = "Backspace",
        [0x5D] = "Menu", [0x6A] = "Num *", [0x6B] = "Num +", [0x6D] = "Num -", [0x6E] = "Num ,", [0x6F] = "Num /",
    };

    /// <summary>Toetsnamen die per taal verschillen (sleutels in <see cref="L"/>).</summary>
    private static readonly Dictionary<int, string> LocalNames = new()
    {
        [0x2C] = "key.prtscn", [0x20] = "key.space",
        [0x2D] = "key.insert", [0x2E] = "key.delete", [0x24] = "key.home", [0x23] = "key.end", [0x21] = "key.pgup", [0x22] = "key.pgdn",
        [0x25] = "key.left", [0x26] = "key.up", [0x27] = "key.right", [0x28] = "key.down",
        [0xAD] = "key.mute", [0xAE] = "key.voldown", [0xAF] = "key.volup",
        [0xB0] = "key.next", [0xB1] = "key.prev", [0xB3] = "key.play",
    };

    public static string KeyName(int vk)
    {
        if (LocalNames.TryGetValue(vk, out var k)) return L.T(k);
        if (Names.TryGetValue(vk, out var n)) return n;
        if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
        if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
        if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
        if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);
        try
        {
            uint scan = Native.MapVirtualKey((uint)vk, 0);
            if (scan != 0)
            {
                var sb = new StringBuilder(64);
                if (Native.GetKeyNameText((int)(scan << 16), sb, 64) > 0) return sb.ToString();
            }
        }
        catch { }
        return L.F("key.unknown", vk);
    }
}

/// <summary>
/// Globale sneltoetsen via een low-level keyboard hook op een eigen thread.
/// Daardoor werkt écht elke toets(combinatie), ook PrtScn en Win-combinaties,
/// en blijft de hook actief als de UI-thread even bezig is.
/// </summary>
public sealed class HotkeyHook : IDisposable
{
    private readonly System.Windows.Threading.Dispatcher _ui;
    private volatile Dictionary<Hotkey, Action> _bindings = new();
    private volatile Action<Hotkey?>? _recorder;
    private readonly HashSet<int> _swallowedDown = new();
    private System.Threading.Thread? _thread;
    private uint _threadId;
    private IntPtr _hook;
    private Native.LowLevelKeyboardProc? _proc;

    public bool Suspended { get; set; }

    /// <summary>
    /// Actie voor de screenshot-toets van toetsenborden zoals de Logitech MX Keys. Die toets laat de
    /// fabrikantsoftware (Logi Options+) Ctrl + Shift + S of Win + Shift + S versturen via SendInput.
    /// We reageren daar alleen op als de toets gesimuleerd is: zelf getypt Ctrl + Shift + S blijft
    /// "Opslaan als" in Office en andere programma's. Null = uit.
    /// </summary>
    public volatile Action? ScreenshotKeyAction;

    public HotkeyHook(System.Windows.Threading.Dispatcher ui) { _ui = ui; }

    public void Start()
    {
        var ready = new System.Threading.ManualResetEventSlim();
        _thread = new System.Threading.Thread(() =>
        {
            _threadId = Native.GetCurrentThreadId();
            _proc = HookProc;
            _hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _proc, Native.GetModuleHandle(null), 0);
            ready.Set();
            while (Native.GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                Native.TranslateMessage(ref msg);
                Native.DispatchMessage(ref msg);
            }
            if (_hook != IntPtr.Zero) Native.UnhookWindowsHookEx(_hook);
        }) { IsBackground = true, Name = "Glimp hotkeys", Priority = System.Threading.ThreadPriority.AboveNormal };
        _thread.Start();
        ready.Wait(3000);
    }

    public void SetBindings(Dictionary<Hotkey, Action> bindings) => _bindings = new Dictionary<Hotkey, Action>(bindings);

    /// <summary>Vangt de volgende toetscombinatie op (voor het instellingenscherm). Esc annuleert (null).</summary>
    public void Record(Action<Hotkey?> callback) => _recorder = callback;
    public void CancelRecord() => _recorder = null;

    private static bool Down(int vk) => (Native.GetAsyncKeyState(vk) & 0x8000) != 0;

    private static Mods CurrentMods()
    {
        var m = Mods.None;
        if (Down(0x11)) m |= Mods.Ctrl;
        if (Down(0x12)) m |= Mods.Alt;
        if (Down(0x10)) m |= Mods.Shift;
        if (Down(0x5B) || Down(0x5C)) m |= Mods.Win;
        return m;
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var k = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
            int msg = (int)wParam;
            int vk = (int)k.vkCode;
            bool injected = (k.flags & Native.LLKHF_INJECTED) != 0;
            bool isDown = msg is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN;
            bool isUp = msg is Native.WM_KEYUP or Native.WM_SYSKEYUP;

            // Gesimuleerde toetsen (LLKHF_INJECTED) tellen bewust mee: speciale toetsen zoals de
            // screenshot-toets van een Logitech MX Keys worden door Logi Options+ via SendInput verstuurd
            // (vaak als Win + Shift + S). Alleen onze eigen dummytoets 0xE8 (SendMaskKey) slaan we over.
            if (!Hotkey.IsModifierVk(vk) && vk != 0xE8)
            {
                if (isUp && _swallowedDown.Remove(vk)) return (IntPtr)1;

                if (isDown)
                {
                    var mods = CurrentMods();
                    var rec = _recorder;
                    if (rec != null)
                    {
                        _recorder = null;
                        var hk = vk == 0x1B && mods == Mods.None ? null : new Hotkey(vk, mods);
                        _ui.BeginInvoke(() => rec(hk));
                        Swallow(vk, mods);
                        return (IntPtr)1;
                    }
                    if (!Suspended && _bindings.TryGetValue(new Hotkey(vk, mods), out var action))
                    {
                        bool repeat = _swallowedDown.Contains(vk);
                        Swallow(vk, mods);
                        if (!repeat) _ui.BeginInvoke(action);
                        return (IntPtr)1;
                    }
                    var shot = ScreenshotKeyAction;
                    if (!Suspended && shot != null && injected && vk == 0x53 /* S */ &&
                        (mods == (Mods.Ctrl | Mods.Shift) || mods == (Mods.Win | Mods.Shift)))
                    {
                        bool repeat = _swallowedDown.Contains(vk);
                        Swallow(vk, mods);
                        if (!repeat) _ui.BeginInvoke(shot);
                        return (IntPtr)1;
                    }
                }
            }
        }
        return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private void Swallow(int vk, Mods mods)
    {
        _swallowedDown.Add(vk);
        if ((mods & (Mods.Win | Mods.Alt)) != 0) Native.SendMaskKey();
    }

    public void Dispose()
    {
        if (_threadId != 0) Native.PostThreadMessage(_threadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
    }
}
