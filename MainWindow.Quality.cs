// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MizuEngine
{
    /// <summary>
    /// 0.12: «Настройки → Производительность» — характеристики компьютера и качество графики.
    /// «Авто» подбирает всё само по железу: на мощных ПК — красиво и плавно (до 120 кадров), на слабых —
    /// 60 кадров, меньше частиц, без размытия, на совсем слабых — 30 кадров. Любой пункт можно поменять вручную.
    /// </summary>
    public partial class MainWindow
    {
        StackPanel _qualityHost;

        void BuildQualityPanels()
        {
            // ---- твой компьютер ----
            var dev = new StackPanel();
            dev.Children.Add(PanelHead("\U0001F5A5", Color.FromRgb(0x4D, 0xA8, 0xFF), Color.FromRgb(0x2A, 0x6B, 0xE0), "q.device", "q.device.d"));
            var grid = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            string gpu = DeviceProfile.Gpu + (DeviceProfile.VramMb > 0 ? $" · {Gb(DeviceProfile.VramMb)}" : "")
                         + (DeviceProfile.IntegratedGpu ? " · " + Loc.T("q.gpu.igpu") : "");
            AddSpec(grid, "q.cpu", DeviceProfile.Cpu);
            AddSpec(grid, "q.threads", DeviceProfile.Threads.ToString());
            AddSpec(grid, "q.ram", DeviceProfile.RamMb > 0 ? Gb(DeviceProfile.RamMb) : "?");
            AddSpec(grid, "q.gpu", gpu);
            AddSpec(grid, "q.screen", $"{DeviceProfile.RefreshHz} {Loc.T("q.hz")}");
            AddSpec(grid, "q.os", DeviceProfile.Os + (DeviceProfile.Laptop ? " · " + Loc.T("q.laptop") : ""));
            AddSpec(grid, "q.render", Loc.T("q.render." + Math.Clamp(DeviceProfile.RenderTier, 0, 2)));
            AddSpec(grid, "q.class", Loc.T("q.class." + DeviceProfile.Class.ToString().ToLowerInvariant()), true);
            dev.Children.Add(grid);
            SetPerf.Children.Insert(Math.Min(1, SetPerf.Children.Count), new Border { Style = (Style)FindResource("Panel"), Margin = new Thickness(0, 14, 0, 0), Child = dev });

            // ---- качество графики ----
            _qualityHost = new StackPanel();
            SetPerf.Children.Insert(Math.Min(2, SetPerf.Children.Count), new Border { Style = (Style)FindResource("Panel"), Margin = new Thickness(0, 14, 0, 0), Child = _qualityHost });
            FillQuality();
        }

        void FillQuality()
        {
            if (_qualityHost == null) return;
            _qualityHost.Children.Clear();
            _qualityHost.Children.Add(PanelHead("✨", Color.FromRgb(0xFF, 0x9F, 0x43), Color.FromRgb(0xF0, 0x5A, 0x7E), "q.quality", "q.quality.d"));

            string autoName = Loc.T("q.class." + DeviceProfile.Class.ToString().ToLowerInvariant());
            QualityRow("q.profile", new[]
            {
                ("auto", $"{Loc.T("q.auto")} ({autoName})"), ("max", Loc.T("q.p.max")), ("balanced", Loc.T("q.p.balanced")),
                ("light", Loc.T("q.p.light")), ("potato", Loc.T("q.p.potato")),
            }, _s.QualityMode ?? "auto", v => _s.QualityMode = v);

            int autoFps = AutoValue(() => Quality.Fps, () => _s.FpsLimit, v => _s.FpsLimit = v);
            QualityRow("q.fps", new[]
            {
                ("0", $"{Loc.T("q.auto")} ({autoFps})"), ("30", "30"), ("60", "60"), ("90", "90"), ("120", "120"), ("144", "144"),
            }, _s.FpsLimit.ToString(), v => _s.FpsLimit = int.Parse(v));

            int autoPct = AutoValue(() => (int)Math.Round(Quality.Particles * 100), () => _s.ParticlesPct, v => _s.ParticlesPct = v);
            QualityRow("q.particles", new[]
            {
                ("0", $"{Loc.T("q.auto")} ({autoPct}%)"), ("40", "40%"), ("65", "65%"), ("85", "85%"), ("100", "100%"),
            }, _s.ParticlesPct.ToString(), v => _s.ParticlesPct = int.Parse(v));

            string blurAuto = Quality.Level >= DeviceClass.Medium ? Loc.T("q.on") : Loc.T("q.off");
            QualityRow("q.blur", new[]
            {
                ("auto", $"{Loc.T("q.auto")} ({blurAuto})"), ("on", Loc.T("q.on")), ("off", Loc.T("q.off")),
            }, _s.BlurMode ?? "auto", v => _s.BlurMode = v);

            var now = new TextBlock
            {
                Text = string.Format(Loc.T("q.now"), Quality.Fps, (int)Math.Round(Quality.Particles * 100), Quality.Blur ? Loc.T("q.on") : Loc.T("q.off")),
                Style = (Style)FindResource("Sub"), FontSize = 12, Margin = new Thickness(0, 6, 20, 0), TextWrapping = TextWrapping.Wrap
            };
            _qualityHost.Children.Add(now);
            _qualityHost.Children.Add(new TextBlock { Text = Loc.T("q.restart"), Style = (Style)FindResource("Sub"), FontSize = 12, Margin = new Thickness(0, 4, 20, 0), TextWrapping = TextWrapping.Wrap });
        }

        /// <summary>Значение «Авто» для подписи: временно сбрасываем ручную настройку и смотрим, что выберет профиль.</summary>
        static int AutoValue(Func<int> read, Func<int> get, Action<int> set)
        {
            int keep = get();
            if (keep == 0) return read();
            set(0); Quality.Recalc();
            int v = read();
            set(keep); Quality.Recalc();
            return v;
        }

        void QualityRow(string titleKey, (string id, string text)[] items, string current, Action<string> pick)
        {
            _qualityHost.Children.Add(new TextBlock { Text = Loc.T(titleKey), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 8) });
            var wrap = new WrapPanel();
            foreach (var (id, text) in items)
            {
                string v = id;
                wrap.Children.Add(SoundChip(text, v == current, () =>
                {
                    pick(v);
                    _s.Save();
                    ApplyQuality();
                }));
            }
            _qualityHost.Children.Add(wrap);
        }

        /// <summary>Применить новое качество: эффекты и Island подхватывают сразу, стекло — перекраской окна.</summary>
        void ApplyQuality()
        {
            bool blurBefore = Quality.Blur;
            Quality.Recalc();
            try { _fx.Run(() => _s.ApplyTo(_fx.Snow.Layer)); } catch (Exception e) { Settings.Log(e); }
            if (blurBefore != Quality.Blur) Themes.Apply(_s.Theme, this);
            PerfLog.Event($"качество: {_s.QualityMode}, кадры {Quality.Fps}, частицы {(int)(Quality.Particles * 100)}%, размытие {(Quality.Blur ? "вкл" : "выкл")}");
            FillQuality();
        }

        FrameworkElement PanelHead(string glyph, Color a, Color b, string titleKey, string subKey)
        {
            var row = new DockPanel();
            var tile = Tile(glyph, a, b);
            DockPanel.SetDock(tile, System.Windows.Controls.Dock.Left);
            row.Children.Add(tile);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = Loc.T(titleKey), FontSize = 15, FontWeight = FontWeights.SemiBold });
            text.Children.Add(new TextBlock { Text = Loc.T(subKey), Style = (Style)FindResource("Sub"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 10, 0) });
            row.Children.Add(text);
            return row;
        }

        void AddSpec(Grid g, string key, string value, bool accent = false)
        {
            int r = g.RowDefinitions.Count;
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = new TextBlock { Text = Loc.T(key), FontSize = 13, Margin = new Thickness(0, 0, 18, 7) };
            name.SetResourceReference(TextBlock.ForegroundProperty, "SubText");
            var val = new TextBlock { Text = value, FontSize = 13, FontWeight = accent ? FontWeights.Bold : FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 7) };
            if (accent) val.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            Grid.SetRow(name, r); Grid.SetRow(val, r); Grid.SetColumn(val, 1);
            g.Children.Add(name);
            g.Children.Add(val);
        }

        static string Gb(long mb) => mb >= 1024 ? $"{mb / 1024.0:0.#} {Loc.T("q.gb")}" : $"{mb} {Loc.T("perf.mb")}";
    }
}
