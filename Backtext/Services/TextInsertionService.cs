using System;
using System.Threading.Tasks;
using System.Windows;
using Backtext.Helpers;
using Backtext.Models;
using static Backtext.Helpers.NativeMethods;

namespace Backtext.Services;

/// <summary>
/// Fügt Text in die aktive Anwendung ein – entweder über Clipboard-Paste (schnell) oder
/// Keystroke-Simulation (clipboard-schonend).
/// </summary>
public sealed class TextInsertionService
{
    public async Task InsertAsync(string text, InsertionStrategy strategy, TranscriptionMode mode)
    {
        if (string.IsNullOrEmpty(text)) return;

        var resolved = strategy == InsertionStrategy.Auto ? ChooseStrategy(text, mode) : strategy;

        switch (resolved)
        {
            case InsertionStrategy.ClipboardPaste:
                await InsertViaClipboardAsync(text);
                break;
            case InsertionStrategy.KeystrokeSim:
                InsertViaSendInput(text);
                break;
        }
    }

    private static InsertionStrategy ChooseStrategy(string text, TranscriptionMode mode)
    {
        // Kurze Texte + Code-Kommentare -> Clipboard (stabil, respektiert Formatierung)
        // Sehr lange Texte -> Clipboard (Keystroke wäre zu langsam)
        // Mittelkurze Texte -> Keystroke (Clipboard bleibt unangetastet)
        if (text.Length > 300) return InsertionStrategy.ClipboardPaste;
        if (mode == TranscriptionMode.CodeComment) return InsertionStrategy.ClipboardPaste;
        return InsertionStrategy.KeystrokeSim;
    }

    private static async Task InsertViaClipboardAsync(string text)
    {
        // Backup aktueller Clipboard-Inhalt
        string? backupText = null;
        try { if (Clipboard.ContainsText()) backupText = Clipboard.GetText(); } catch { }

        try
        {
            Clipboard.SetText(text);
            await Task.Delay(50); // Clipboard einen Moment Zeit geben
            SendCtrlV();
            await Task.Delay(250); // Warten, dass Paste durch ist, bevor Clipboard wiederhergestellt wird
        }
        finally
        {
            if (backupText != null)
            {
                try { Clipboard.SetText(backupText); } catch { }
            }
        }
    }

    private static void SendCtrlV()
    {
        const ushort VK_CONTROL = 0x11;
        const ushort VK_V = 0x56;

        var inputs = new INPUT[]
        {
            KeyDown(VK_CONTROL),
            KeyDown(VK_V),
            KeyUp(VK_V),
            KeyUp(VK_CONTROL),
        };
        SendInput((uint)inputs.Length, inputs, System.Runtime.InteropServices.Marshal.SizeOf<INPUT>());
    }

    private static void InsertViaSendInput(string text)
    {
        // Unicode-Keystroke pro Zeichen
        var inputs = new INPUT[text.Length * 2];
        int idx = 0;
        foreach (var ch in text)
        {
            inputs[idx++] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT { wVk = 0, wScan = ch, dwFlags = KEYEVENTF_UNICODE, time = 0, dwExtraInfo = IntPtr.Zero }
                }
            };
            inputs[idx++] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT { wVk = 0, wScan = ch, dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP, time = 0, dwExtraInfo = IntPtr.Zero }
                }
            };
        }

        const int Chunk = 200;
        for (int i = 0; i < inputs.Length; i += Chunk)
        {
            int len = Math.Min(Chunk, inputs.Length - i);
            var slice = new INPUT[len];
            Array.Copy(inputs, i, slice, 0, len);
            SendInput((uint)len, slice, System.Runtime.InteropServices.Marshal.SizeOf<INPUT>());
        }
    }

    private static INPUT KeyDown(ushort vk) => new()
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, wScan = 0, dwFlags = 0, time = 0, dwExtraInfo = IntPtr.Zero } }
    };

    private static INPUT KeyUp(ushort vk) => new()
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, wScan = 0, dwFlags = KEYEVENTF_KEYUP, time = 0, dwExtraInfo = IntPtr.Zero } }
    };
}
