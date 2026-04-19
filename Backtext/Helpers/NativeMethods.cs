using System;
using System.Runtime.InteropServices;

namespace Backtext.Helpers;

internal static class NativeMethods
{
    // --- RegisterHotKey ---
    [DllImport("user32.dll")]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public const int WM_HOTKEY = 0x0312;

    [Flags]
    public enum HotkeyModifiers : uint
    {
        MOD_ALT     = 0x0001,
        MOD_CONTROL = 0x0002,
        MOD_SHIFT   = 0x0004,
        MOD_WIN     = 0x0008,
        MOD_NOREPEAT = 0x4000,
    }

    // --- SendInput für Keystroke-Simulation ---
    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT    mi;
        [FieldOffset(0)] public KEYBDINPUT    ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HARDWAREINPUT { public uint uMsg; public ushort wParamL, wParamH; }

    public const uint INPUT_KEYBOARD      = 1;
    public const uint KEYEVENTF_KEYUP     = 0x0002;
    public const uint KEYEVENTF_UNICODE   = 0x0004;
    public const uint KEYEVENTF_SCANCODE  = 0x0008;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    // --- Vordergrundfenster (für Ctrl+V-Paste) ---
    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();
}
