// Disambiguate WPF vs WinForms / System.Drawing types.
// The project references both (UseWPF + UseWindowsForms) because we use a WinForms NotifyIcon
// for the tray. These aliases pin the common name-clashes to WPF — files that need the
// Drawing/Forms variant (e.g. TrayIconService.cs) override with a local `using X = ...;`.
global using Application = System.Windows.Application;
global using MessageBox = System.Windows.MessageBox;
global using Clipboard = System.Windows.Clipboard;
global using Button = System.Windows.Controls.Button;
global using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
// `Color` deliberately NOT globally aliased — TrayIconService paints with System.Drawing.Color,
// OverlayWindow uses System.Windows.Media.Color. Each file picks via its own `using`.
