// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MizuEngine
{
    /// <summary>
    /// 0.12: вкладка «Настройки → Производительность»: эко-режим и «Что ест память» — живые цифры раз в секунду,
    /// пока вкладка открыта (закрыли — таймер стоит и ничего не считает).
    /// </summary>
    public partial class MainWindow
    {
        DispatcherTimer _perfTimer;
        readonly List<(TextBlock value, Border bar, Func<long> get)> _perfRows = new List<(TextBlock, Border, Func<long>)>();
        TextBlock _perfTotal, _perfExtra;
        Grid _perfBarsHost;

        void BuildPerfTab()
        {
            if (SetPerf.Children.Count == 0)
            {
                // ---- эко-режим ----
                var eco = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = _s.EcoMode, VerticalAlignment = VerticalAlignment.Center };
                eco.Click += (o, e) =>
                {
                    _s.EcoMode = eco.IsChecked == true;
                    Eco.On = _s.EcoMode;
                    _s.Save();
                    _fx.Run(() => _s.ApplyTo(_fx.Snow.Layer));
                    global::MizuEngine.Shell.Run(() => global::MizuEngine.Shell.Dock?.RefreshAll());
                    ShowToast(Loc.T(_s.EcoMode ? "perf.eco.on" : "perf.eco.off"));
                };
                var ecoRow = new DockPanel();
                DockPanel.SetDock(eco, System.Windows.Controls.Dock.Right);
                ecoRow.Children.Add(eco);
                var leaf = Tile("\U0001F33F", Color.FromRgb(0x4C, 0xE0, 0x7A), Color.FromRgb(0x1F, 0xA8, 0x55));
                DockPanel.SetDock(leaf, System.Windows.Controls.Dock.Left);
                ecoRow.Children.Add(leaf);
                var ecoText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                ecoText.Children.Add(new TextBlock { Text = Loc.T("perf.eco"), FontSize = 15, FontWeight = FontWeights.SemiBold });
                ecoText.Children.Add(new TextBlock { Text = Loc.T("perf.eco.d"), Style = (Style)FindResource("Sub"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 10, 0) });
                ecoRow.Children.Add(ecoText);
                SetPerf.Children.Add(new Border { Style = (Style)FindResource("Panel"), Child = ecoRow });

                // ---- что ест память ----
                var mem = new StackPanel();
                var head = new DockPanel();
                var upd = new TextBlock { Text = Loc.T("perf.mem.live"), Style = (Style)FindResource("Sub"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(upd, System.Windows.Controls.Dock.Right);
                head.Children.Add(upd);
                head.Children.Add(new TextBlock { Text = Loc.T("perf.mem"), FontSize = 15, FontWeight = FontWeights.SemiBold });
                mem.Children.Add(head);
                _perfTotal = new TextBlock { FontSize = 30, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 10, 0, 0) };
                mem.Children.Add(_perfTotal);
                mem.Children.Add(new TextBlock { Text = Loc.T("perf.mem.total"), Style = (Style)FindResource("Sub"), FontSize = 12 });
                _perfBarsHost = new Grid { Margin = new Thickness(0, 14, 0, 0) };
                var rows = new StackPanel();
                _perfBarsHost.Children.Add(rows);
                mem.Children.Add(_perfBarsHost);
                _perfRows.Clear();
                AddPerfRow(rows, "perf.mem.heap", Color.FromRgb(0x4D, 0xA8, 0xFF), () => GC.GetTotalMemory(false));
                AddPerfRow(rows, "perf.mem.images", Color.FromRgb(0xFF, 0x7A, 0xD9), () => ImageCache.Stats().bytes);
                AddPerfRow(rows, "perf.mem.icons", Color.FromRgb(0xFF, 0xD2, 0x3F), () => DockApps.IconStats().bytes);
                AddPerfRow(rows, "perf.mem.ui", Color.FromRgb(0x9B, 0x8C, 0xFF), () =>
                {
                    var c = MemoryKeeper.Snapshot();
                    return Math.Max(0, c.privWs - GC.GetTotalMemory(false) - ImageCache.Stats().bytes - DockApps.IconStats().bytes);
                });
                _perfExtra = new TextBlock { Style = (Style)FindResource("Sub"), FontSize = 12, Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap };
                mem.Children.Add(_perfExtra);
                var free = new Button { Style = (Style)FindResource("PrimaryButton"), Content = Loc.T("perf.mem.free"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0) };
                free.Click += (o, e) =>
                {
                    long before = MemoryKeeper.Snapshot().privWs;
                    MemoryKeeper.Trim(true);
                    long after = MemoryKeeper.Snapshot().privWs;
                    ShowToast(string.Format(Loc.T("perf.mem.freed"), Math.Max(0, (before - after) >> 20)));
                    UpdatePerf();
                };
                mem.Children.Add(free);
                mem.Children.Add(new TextBlock { Text = Loc.T("perf.mem.d"), Style = (Style)FindResource("Sub"), FontSize = 12, Margin = new Thickness(0, 12, 20, 0), TextWrapping = TextWrapping.Wrap });
                SetPerf.Children.Add(new Border { Style = (Style)FindResource("Panel"), Margin = new Thickness(0, 14, 0, 0), Child = mem });
                BuildQualityPanels();   // 0.12: характеристики компьютера и качество графики (MainWindow.Quality.cs)
            }
            UpdatePerf();
            if (_perfTimer == null)
            {
                _perfTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
                _perfTimer.Tick += (o, e) =>
                {
                    if (!IsVisible || WindowState == WindowState.Minimized || SetPerf.Visibility != Visibility.Visible || PageSettings.Visibility != Visibility.Visible) { StopPerfTimer(); return; }
                    UpdatePerf();
                };
            }
            _perfTimer.Start();
        }

        void StopPerfTimer() => _perfTimer?.Stop();

        FrameworkElement Tile(string glyph, Color a, Color b)
        {
            var t = new Border
            {
                Width = 40, Height = 40, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = new LinearGradientBrush(a, b, 45)
            };
            t.Child = new TextBlock { Text = glyph, FontFamily = glyph.Length > 0 && glyph[0] >= 0xE000 && glyph[0] <= 0xF8FF ? (FontFamily)FindResource("Icons") : new FontFamily("Segoe UI Emoji"), FontSize = 19, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return t;
        }

        void AddPerfRow(StackPanel host, string key, Color color, Func<long> get)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = new TextBlock { Text = Loc.T(key), FontSize = 13 };
            var value = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
            row.Children.Add(name);
            row.Children.Add(value);
            var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 6, 0, 0), Background = new SolidColorBrush(Color.FromArgb(0x22, 0x80, 0x80, 0x80)) };
            var bar = new Border { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0, Background = new SolidColorBrush(color) };
            var g = new Grid();
            g.Children.Add(track);
            g.Children.Add(bar);
            bar.Margin = track.Margin;
            Grid.SetRow(g, 1);
            row.Children.Add(g);
            host.Children.Add(row);
            _perfRows.Add((value, bar, get));
        }

        void UpdatePerf()
        {
            if (_perfTotal == null) return;
            try
            {
                var c = MemoryKeeper.Snapshot();
                long total = Math.Max(1, c.privWs);
                _perfTotal.Text = $"{total >> 20} {Loc.T("perf.mb")}";
                double width = Math.Max(100, (_perfBarsHost?.ActualWidth ?? 400));
                foreach (var (value, bar, get) in _perfRows)
                {
                    long v = Math.Max(0, get());
                    value.Text = v >= 1 << 20 ? $"{v >> 20} {Loc.T("perf.mb")}" : $"{Math.Max(0, v >> 10)} {Loc.T("perf.kb")}";
                    double w = width * Math.Min(1, (double)v / total);
                    Anim.To(bar, FrameworkElement.WidthProperty, Math.Max(2, w), 380);
                }
                var p = Process.GetCurrentProcess();
                var img = ImageCache.Stats();
                var ic = DockApps.IconStats();
                _perfExtra.Text = string.Format(Loc.T("perf.mem.extra"), p.Threads.Count, p.HandleCount, img.count, ic.count, c.ws >> 20);
            }
            catch (Exception e) { Settings.Log(e); }
        }
    }
}
