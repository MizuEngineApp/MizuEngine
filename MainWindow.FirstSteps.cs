// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MizuEngine
{
    /// <summary>
    /// 0.12: «Первые шаги» на главной — чек-лист для новичка с полоской прогресса. Галочки ставятся сами
    /// (по настройкам), клик по пункту открывает нужный раздел. Можно закрыть крестиком; вернуть —
    /// «Настройки → Основные → Пройти обучение заново».
    /// </summary>
    public partial class MainWindow
    {
        Border _firstSteps;

        (string key, string nav, Func<bool> done)[] FirstStepItems() => new (string, string, Func<bool>)[]
        {
            ("style", "NavSettings", () => !string.IsNullOrEmpty(_s.StyleChosen) && _s.StyleChosen != "keep" || _s.Theme != "blue"),
            ("effect", "NavSnow", () => _s.EffectsOn || _s.NewYearMode),
            ("dock", "NavDock", () => _s.DockEnabled),
            ("cursor", "NavCustom", () => !string.IsNullOrEmpty(_s.CursorPack)),
            ("build", "NavPresets", () => { try { return Presets.List().Count > 0; } catch { return false; } }),
            ("account", "NavProfile", () => Supa.SignedIn),
            ("plus", "NavPlus", () => Plus.IsActive),
        };

        void RefreshFirstSteps()
        {
            if (PageHome.Content is not StackPanel host) return;
            if (_firstSteps != null) { host.Children.Remove(_firstSteps); _firstSteps = null; }
            if (_s.FirstStepsHidden || !_s.TourDone) return;

            var items = FirstStepItems();
            var states = items.Select(it => { try { return it.done(); } catch { return false; } }).ToArray();
            int doneCount = states.Count(x => x);

            var body = new StackPanel();
            // Шапка: заголовок, «3 из 7», крестик
            var head = new DockPanel();
            var x = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Cursor = Cursors.Hand, ToolTip = Loc.T("steps.hide") };
            x.SetResourceReference(Border.BackgroundProperty, "HoverBg");
            var xt = new TextBlock { Text = "", FontFamily = (FontFamily)FindResource("Icons"), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            xt.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            x.Child = xt;
            x.MouseEnter += (o, e) => x.Opacity = 0.75;
            x.MouseLeave += (o, e) => x.Opacity = 1;
            x.MouseLeftButtonUp += (o, e) =>
            {
                _s.FirstStepsHidden = true;
                _s.Save();
                var card = _firstSteps;
                if (card == null) return;
                _firstSteps = null;
                Anim.To(card, OpacityProperty, 0, Motion.Ms(240), done: () => host.Children.Remove(card));
            };
            DockPanel.SetDock(x, System.Windows.Controls.Dock.Right);
            head.Children.Add(x);
            var titles = new StackPanel();
            titles.Children.Add(new TextBlock { Text = Loc.T("steps.t"), FontSize = 17, FontWeight = FontWeights.SemiBold });
            titles.Children.Add(new TextBlock
            {
                Text = doneCount == items.Length ? Loc.T("steps.all") : string.Format(Loc.T("steps.count"), doneCount, items.Length),
                Style = (Style)FindResource("Sub"), FontSize = 12.5, Margin = new Thickness(0, 2, 0, 0)
            });
            head.Children.Add(titles);
            body.Children.Add(head);

            // Полоска прогресса
            var track = new Grid { Height = 6, Margin = new Thickness(0, 12, 0, 8) };
            track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x22, 0x80, 0x80, 0x80)) });
            var bar = new Border { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            bar.SetResourceReference(Border.BackgroundProperty, "Accent");
            track.Children.Add(bar);
            track.Loaded += (o, e) => Anim.To(bar, WidthProperty, Math.Max(6, track.ActualWidth * doneCount / items.Length), Motion.Ms(600));
            body.Children.Add(track);

            // Пункты: два столбца
            var grid = new UniformGrid { Columns = 2 };
            for (int i = 0; i < items.Length; i++)
            {
                var (key, navName, _) = items[i];
                bool done = states[i];
                var row = new Grid { Margin = new Thickness(0, 4, 10, 4), Cursor = Cursors.Hand, Background = Brushes.Transparent };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                var mark = new Grid { Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center };
                if (done)
                {
                    var fill = new Ellipse();
                    fill.SetResourceReference(Shape.FillProperty, "Accent");
                    mark.Children.Add(fill);
                    mark.Children.Add(new TextBlock { Text = "", FontFamily = (FontFamily)FindResource("Icons"), FontSize = 11, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                }
                else
                {
                    var ring = new Ellipse { StrokeThickness = 1.6 };
                    ring.SetResourceReference(Shape.StrokeProperty, "SubText");
                    mark.Children.Add(ring);
                }
                row.Children.Add(mark);
                var label = new TextBlock { Text = Loc.T("steps." + key), FontSize = 13.5, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                if (done) { label.SetResourceReference(TextBlock.ForegroundProperty, "SubText"); label.TextDecorations = TextDecorations.Strikethrough; }
                Grid.SetColumn(label, 1);
                row.Children.Add(label);
                row.MouseEnter += (o, e) => row.Opacity = 0.75;
                row.MouseLeave += (o, e) => row.Opacity = 1;
                row.MouseLeftButtonUp += (o, e) => { if (FindName(navName) is RadioButton nav) nav.IsChecked = true; };
                grid.Children.Add(row);
            }
            body.Children.Add(grid);

            _firstSteps = new Border { Style = (Style)FindResource("Panel"), Margin = new Thickness(0, 4, 0, 16), Child = body };
            host.Children.Insert(Math.Min(1, host.Children.Count), _firstSteps);
        }
    }
}
