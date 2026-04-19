using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Backtext.Helpers;
using Backtext.Models;
using Color = System.Windows.Media.Color;

namespace Backtext.Views;

public partial class OverlayWindow : Window
{
    private readonly DispatcherTimer _hideTimer;
    private double _levelMaxWidth = 160; // wird beim Loaded ermittelt

    public OverlayWindow()
    {
        InitializeComponent();
        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        _hideTimer.Tick += (_, _) => { _hideTimer.Stop(); FadeOut(); };

        Loaded += (_, _) =>
        {
            _levelMaxWidth = Math.Max(80, ActualWidth - 80);
            PositionBottomRight();
        };
    }

    private void PositionBottomRight()
    {
        var wa = SystemParameters.WorkArea;
        Left = wa.Right  - Width  - 24;
        Top  = wa.Bottom - Height - 24;
    }

    public void ShowRecording(TranscriptionMode mode, string? targetLanguage = null, string? sourceLanguage = null)
    {
        _hideTimer.Stop();
        Dispatcher.Invoke(() =>
        {
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
            StatusText.Text = "Aufnahme läuft …";
            ModeText.Text = FormatModeLabel(mode, targetLanguage, sourceLanguage);
            Dot.Fill = new SolidColorBrush(Color.FromRgb(0xE5, 0x53, 0x53));
            StartPulse();
            if (!IsVisible) Show();
            PositionBottomRight();
        });
    }

    private static string FormatModeLabel(TranscriptionMode mode, string? targetLanguage, string? sourceLanguage = null)
    {
        if (mode == TranscriptionMode.TranslateDeEn)
        {
            if (string.IsNullOrWhiteSpace(targetLanguage))
                return "Übersetzung (DE ↔ EN Auto)";
            var target = ModePrompts.LanguageName(targetLanguage!);
            return string.IsNullOrWhiteSpace(sourceLanguage)
                ? $"Übersetzung → {target}"
                : $"{ModePrompts.LanguageName(sourceLanguage!)} → {target}";
        }
        if (mode == TranscriptionMode.ReplayLastAudio)
            return "Letzte Ausgabe wiederholen";
        return mode.DisplayName();
    }

    public void ShowProcessing()
    {
        Dispatcher.Invoke(() =>
        {
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
            StatusText.Text = "Verarbeite …";
            Dot.Fill = new SolidColorBrush(Color.FromRgb(0x4F, 0x8C, 0xFF));
            StopPulse();
            if (!IsVisible) Show();
        });
    }

    public void UpdateLevel(float rms)
    {
        // rms ist meist 0..0.3, wir skalieren auf Balken
        double w = Math.Clamp(rms / 0.3, 0, 1) * _levelMaxWidth;
        Level.Width = w;
    }

    public void HideSoon()
    {
        Dispatcher.Invoke(() =>
        {
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
            StatusText.Text = "Fertig.";
            Dot.Fill = new SolidColorBrush(Color.FromRgb(0x62, 0xD6, 0x7F));
            if (!IsVisible) Show();
            _hideTimer.Stop();
            _hideTimer.Interval = TimeSpan.FromMilliseconds(1200);
            _hideTimer.Start();
        });
    }

    public void HideWithMessage(string msg)
    {
        Dispatcher.Invoke(() =>
        {
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
            StatusText.Text = msg;
            Dot.Fill = new SolidColorBrush(Color.FromRgb(0xE5, 0xA3, 0x53));
            if (!IsVisible) Show();
            _hideTimer.Stop();
            _hideTimer.Interval = TimeSpan.FromMilliseconds(3500);
            _hideTimer.Start();
        });
    }

    private void FadeOut()
    {
        var anim = new DoubleAnimation(0, TimeSpan.FromMilliseconds(350));
        anim.Completed += (_, _) =>
        {
            // Animation abnehmen, sonst überlagert sie den nächsten Opacity=1-Set.
            BeginAnimation(OpacityProperty, null);
            Opacity = 0;
            Hide();
        };
        BeginAnimation(OpacityProperty, anim);
    }

    private void StartPulse()
    {
        var pulse = new DoubleAnimation
        {
            From = 1.0, To = 0.25,
            Duration = TimeSpan.FromSeconds(0.8),
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever
        };
        Dot.BeginAnimation(OpacityProperty, pulse);
    }

    private void StopPulse()
    {
        Dot.BeginAnimation(OpacityProperty, null);
        Dot.Opacity = 1;
    }
}
