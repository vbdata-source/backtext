using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Backtext.Helpers;
using Backtext.Models;
using static Backtext.Helpers.NativeMethods;

namespace Backtext.Services;

/// <summary>
/// Globale System-Hotkeys via Win32 RegisterHotKey. Hört über eine unsichtbare HwndSource auf WM_HOTKEY.
/// Die Hotkey-Ausführung ruft WorkflowCoordinator.TriggerAsync(mode) auf.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private readonly HwndSource _source;
    private readonly Dictionary<int, HotkeyBinding> _idToBinding = new();
    private WorkflowCoordinator? _coordinator;
    private int _nextId = 9000;

    public HotkeyService()
    {
        var parameters = new HwndSourceParameters("BacktextHotkeyHost")
        {
            WindowClassStyle = 0,
            WindowStyle = 0,
            ExtendedWindowStyle = 0,
            Width = 0, Height = 0, PositionX = 0, PositionY = 0,
            ParentWindow = new IntPtr(-3) // HWND_MESSAGE
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    /// <summary>
    /// Registriert alle enableden Hotkeys aus den Settings.
    /// Liefert die Liste der Bindings, deren Registrierung fehlgeschlagen ist
    /// (z. B. weil eine andere Anwendung den Hotkey global belegt hat).
    /// </summary>
    public List<HotkeyBinding> RegisterAll(AppSettings settings, WorkflowCoordinator coordinator)
    {
        _coordinator = coordinator;
        UnregisterAll();

        var failures = new List<HotkeyBinding>();
        foreach (var b in settings.Hotkeys)
        {
            if (!b.Enabled || string.IsNullOrWhiteSpace(b.Hotkey)) continue;
            if (!TryParse(b.Hotkey, out var mods, out var vk))
            {
                failures.Add(b);
                DiagnosticLog.Write($"Hotkey '{b.Hotkey}' ({b.Mode}) konnte nicht geparst werden.");
                continue;
            }

            int id = _nextId++;
            if (RegisterHotKey(_source.Handle, id, (uint)(mods | HotkeyModifiers.MOD_NOREPEAT), vk))
            {
                _idToBinding[id] = b;
                var lang = string.IsNullOrWhiteSpace(b.TargetLanguage) ? "" : $" → {b.TargetLanguage}";
                DiagnosticLog.Write($"Hotkey registriert: {b.Hotkey} -> {b.Mode}{lang} (id={id})");
            }
            else
            {
                int err = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                failures.Add(b);
                DiagnosticLog.Write($"RegisterHotKey FEHLGESCHLAGEN für {b.Hotkey} ({b.Mode}) – Win32 err={err} (1409=Bereits belegt).");
            }
        }
        return failures;
    }

    public void UnregisterAll()
    {
        foreach (var id in _idToBinding.Keys)
            UnregisterHotKey(_source.Handle, id);
        _idToBinding.Clear();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && _idToBinding.TryGetValue(wParam.ToInt32(), out var binding))
        {
            handled = true;
            DiagnosticLog.Write($"WM_HOTKEY empfangen: mode={binding.Mode} target={binding.TargetLanguage ?? "-"}");
            var coord = _coordinator;
            if (coord != null)
            {
                var mode = binding.Mode;
                var target = binding.TargetLanguage;
                var source = binding.SourceLanguage;
                var speak = binding.SpeakOutput;
                Application.Current.Dispatcher.InvokeAsync(() => coord.ToggleAsync(mode, target, speak, source));
            }
            else
            {
                DiagnosticLog.Write("WM_HOTKEY empfangen, aber _coordinator ist null.");
            }
        }
        return IntPtr.Zero;
    }

    /// <summary>Parst Strings wie "Ctrl+Alt+F9" -> (Modifier, VK).</summary>
    internal static bool TryParse(string hotkey, out HotkeyModifiers mods, out uint vk)
    {
        mods = 0; vk = 0;
        if (string.IsNullOrWhiteSpace(hotkey)) return false;

        var parts = hotkey.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var p in parts)
        {
            switch (p.ToLowerInvariant())
            {
                case "ctrl": case "control": mods |= HotkeyModifiers.MOD_CONTROL; break;
                case "alt":                  mods |= HotkeyModifiers.MOD_ALT;     break;
                case "shift":                mods |= HotkeyModifiers.MOD_SHIFT;   break;
                case "win": case "windows":  mods |= HotkeyModifiers.MOD_WIN;     break;
                default:
                    if (TryParseKey(p, out var key))
                    {
                        vk = (uint)KeyInterop.VirtualKeyFromKey(key);
                    }
                    else return false;
                    break;
            }
        }
        return vk != 0;
    }

    private static bool TryParseKey(string s, out Key key)
    {
        // Einzelne Buchstaben/Zahlen
        if (s.Length == 1)
        {
            if (char.IsLetter(s[0])) return Enum.TryParse($"{char.ToUpper(s[0])}", out key);
            if (char.IsDigit(s[0]))  return Enum.TryParse($"D{s[0]}", out key);
        }
        return Enum.TryParse(s, true, out key);
    }

    public void Dispose()
    {
        try { UnregisterAll(); } catch { }
        try { _source.RemoveHook(WndProc); } catch { }
        try { _source.Dispose(); } catch { }
    }
}
