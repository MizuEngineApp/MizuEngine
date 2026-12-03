// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MizuEngine
{
    /// <summary>
    /// 0.12: обучение для новичков (и для всех, кто обновился до 0.12). Четыре части:
    /// 1) приветствие; 2) «Выбери стиль» — готовое оформление одним нажатием (видно сразу);
    /// 3) док и Dynamic Island — включить или нет; 4) тур по разделам: меню подсвечивается, рядом — подсказка,
    /// а за затемнением открывается сам раздел. В конце — «Первые шаги» на главной (MainWindow.FirstSteps).
    /// Пропустить можно на любом шаге. Пройти заново — «Настройки → Основные → Пройти обучение заново».
    /// </summary>
    public partial class MainWindow
    {
        bool _tourOpen;

        /// <summary>Совместимость со старым вызовом после выбора темы при первом запуске.</summary>
        void ShowOnboarding() => ShowTour();

        void ShowTour()
        {
            if (_tourOpen) return;
            _tourOpen = true;
            // Показываем ровно один раз: отметка ставится сразу при показе, а не в конце — даже если окно
            // закрыли посреди обучения, при следующем запуске оно не появится (пройти заново — в настройках)
            _s.TourDone = true;
            _s.Save();
            PerfLog.Event("обучение: начало");
            TourWelcome();
        }

        void TourFinish(bool skipped)
        {
            _tourOpen = false;
            _s.TourDone = true;
            _s.OnboardingDone = true;
            _s.FirstStepsHidden = false;
            _s.Save();
            PerfLog.Event(skipped ? "обучение: пропущено" : "обучение: пройдено");
            NavHome.IsChecked = true;
            RefreshFirstSteps();
        }

        // ================== 1. приветствие ==================

        void TourWelcome()
        {
            var root = new StackPanel();
            root.Children.Add(TourTile("\U0001F44B", Color.FromRgb(0x6F, 0xB6, 0xFF), Color.FromRgb(0x2F, 0x6B, 0xFF)));
            root.Children.Add(TourTitle("tour.hi.t"));
            root.Children.Add(TourText("tour.hi.d"));
            Action close = null;
            bool next = false;
            root.Children.Add(TourButtons("tour.skip", () => close(), "tour.start", () => { next = true; close(); }));
            close = BuildUi.Overlay(Shell, root, 470, () => { if (next) TourStyle(); else TourFinish(true); });
        }

        // ================== 2. стиль ==================

        static readonly (string id, string emoji, Color a, Color b)[] TourStyles =
        {
            ("mac", "✨", Color.FromRgb(0x8E, 0xC5, 0xFF), Color.FromRgb(0x4A, 0x6C, 0xF7)),
            ("minimal", "\U0001F90D", Color.FromRgb(0x4A, 0x50, 0x5E), Color.FromRgb(0x17, 0x1A, 0x21)),
            ("newyear", "\U0001F384", Color.FromRgb(0x2E, 0xC4, 0x7A), Color.FromRgb(0xD9, 0x3A, 0x4A)),
            ("gamer", "\U0001F3AE", Color.FromRgb(0x8B, 0x5C, 0xF6), Color.FromRgb(0x10, 0x12, 0x2A)),
            ("cozy", "\U0001F338", Color.FromRgb(0xFF, 0xB3, 0xD1), Color.FromRgb(0xC0, 0x6C, 0xE8)),
            ("keep", "\U0001F44C", Color.FromRgb(0x5E, 0xD3, 0xF3), Color.FromRgb(0x1C, 0x8E, 0xE8)),
        };

        void TourStyle()
        {
            var root = new StackPanel();
            root.Children.Add(TourTitle("tour.style.t"));
            root.Children.Add(TourText("tour.style.d"));
            var wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0) };
            var cards = new List<(string id, Border card)>();
            string chosen = _s.StyleChosen;
            void Paint()
            {
                foreach (var (id, card) in cards)
                {
                    bool on = id == chosen;
                    if (on) card.SetResourceReference(Border.BorderBrushProperty, "Accent");
                    else card.SetResourceReference(Border.BorderBrushProperty, "CardRim");
                    card.BorderThickness = new Thickness(on ? 2 : 1);
                }
            }
            foreach (var st in TourStyles)
            {
                var sp = new StackPanel();
                var swatch = new Border { Height = 64, CornerRadius = new CornerRadius(12), Background = new LinearGradientBrush(st.a, st.b, 35) };
                swatch.Child = new TextBlock { Text = st.emoji, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 28, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(swatch);
                sp.Children.Add(new TextBlock { Text = Loc.T("tour.style." + st.id), FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 8, 2, 0) });
                var d = new TextBlock { Text = Loc.T("tour.style." + st.id + ".d"), Style = (Style)FindResource("Sub"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 2, 2, 2), Height = 46 };
                sp.Children.Add(d);
                var card = new Border { Width = 176, Padding = new Thickness(8), Margin = new Thickness(5), CornerRadius = new CornerRadius(16), Child = sp, Cursor = Cursors.Hand, Background = Brushes.Transparent };
                card.SetResourceReference(Border.BackgroundProperty, "CardBg");
                string id = st.id;
                card.MouseEnter += (o, e) => card.Opacity = 0.85;
                card.MouseLeave += (o, e) => card.Opacity = 1;
                card.MouseLeftButtonUp += (o, e) =>
                {
                    chosen = id;
                    Paint();
                    Motion.Pop(card, 0.97);
                    ApplyTourStyle(id);
                };
                cards.Add((id, card));
                wrap.Children.Add(card);
            }
            Paint();
            root.Children.Add(wrap);
            root.Children.Add(TourText("tour.style.hint", 12));
            Action close = null;
            int go = 0;   // 0 — пропустить, 1 — дальше
            root.Children.Add(TourButtons("tour.skip", () => close(), "tour.next", () => { go = 1; close(); }));
            close = BuildUi.Overlay(Shell, root, 620, () => { if (go == 1) TourShell(); else TourFinish(true); });
        }

        /// <summary>Готовое оформление. Применяется сразу (тема, эффект, курсор, док и Island) — человек видит результат.</summary>
        void ApplyTourStyle(string id)
        {
            _s.StyleChosen = id;
            _s.Save();
            if (id == "keep") return;
            PerfLog.Event("обучение: стиль " + id);

            void Do(string tool, JsonObject args)
            {
                var (r, ok) = MuzuleTools.Execute(tool, args);
                if (!ok) Settings.Log(new Exception($"стиль {id}: {tool} — {r}"));
            }

            bool ny = id == "newyear";
            if (_s.NewYearMode != ny)
            {
                _s.NewYearMode = ny;
                _s.Save();
                try { _fx.Run(() => _s.ApplyTo(_fx.Snow.Layer)); } catch (Exception e) { Settings.Log(e); }
                global::MizuEngine.Shell.Run(() => global::MizuEngine.Shell.Dock?.RefreshAll());
            }

            switch (id)
            {
                case "mac":
                    Do("set_theme", new JsonObject { ["theme"] = "glass" });
                    Do("set_effects", new JsonObject { ["enabled"] = false, ["cursor_trail"] = false });
                    Do("set_cursor", new JsonObject { ["pack"] = "mac" });
                    Do("set_dock", new JsonObject { ["enabled"] = true, ["magnify"] = 1.6, ["clock"] = true, ["animations"] = true });
                    Do("set_island", new JsonObject { ["enabled"] = true, ["media"] = true });
                    break;
                case "minimal":
                    Do("set_theme", new JsonObject { ["theme"] = "dark" });
                    Do("set_effects", new JsonObject { ["enabled"] = false, ["cursor_trail"] = false });
                    Do("set_cursor", new JsonObject { ["pack"] = "default" });
                    Do("set_island", new JsonObject { ["enabled"] = true, ["hide_idle"] = true });
                    break;
                case "newyear":
                    Do("set_theme", new JsonObject { ["theme"] = "blue" });
                    Do("set_effects", new JsonObject { ["effect"] = "snow", ["enabled"] = true, ["cursor_trail"] = true, ["snow_on_windows"] = true });
                    Do("set_cursor", new JsonObject { ["pack"] = "snow" });
                    break;
                case "gamer":
                    Do("set_theme", new JsonObject { ["theme"] = "dark" });
                    Do("set_effects", new JsonObject { ["enabled"] = false, ["cursor_trail"] = true });
                    Do("set_cursor", new JsonObject { ["pack"] = "neon" });
                    Do("set_overlays", new JsonObject { ["fps"] = true });
                    _s.EcoMode = true;   // в играх эффекты и живые обои встают на паузу
                    Eco.On = true;
                    _s.Save();
                    break;
                case "cozy":
                    Do("set_theme", new JsonObject { ["theme"] = "glass" });
                    Do("set_effects", new JsonObject { ["effect"] = "sakura", ["enabled"] = true, ["cursor_trail"] = true });
                    Do("set_cursor", new JsonObject { ["pack"] = "sakura" });
                    break;
            }
        }

        // ================== 3. док и Dynamic Island ==================

        void TourShell()
        {
            var root = new StackPanel();
            root.Children.Add(TourTitle("tour.shell.t"));
            root.Children.Add(TourText("tour.shell.d"));
            root.Children.Add(TourSwitch("tour.shell.dock", "tour.shell.dock.d", _s.DockEnabled, on =>
                MuzuleTools.Execute("set_dock", new JsonObject { ["enabled"] = on })));
            root.Children.Add(TourSwitch("tour.shell.island", "tour.shell.island.d", _s.IslandOn, on =>
                MuzuleTools.Execute("set_island", new JsonObject { ["enabled"] = on })));
            Action close = null;
            int go = 0;
            root.Children.Add(TourButtons("tour.skip", () => close(), "tour.next", () => { go = 1; close(); }));
            close = BuildUi.Overlay(Shell, root, 500, () =>
            {
                if (go == 1) Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(TourCoach));
                else TourFinish(true);
            });
        }

        FrameworkElement TourSwitch(string titleKey, string subKey, bool value, Action<bool> set)
        {
            var sp = new StackPanel();
            var cb = new CheckBox { Style = (Style)FindResource("Switch"), Content = Loc.T(titleKey), IsChecked = value };
            cb.Click += (o, e) => { try { set(cb.IsChecked == true); } catch (Exception ex) { Settings.Log(ex); } };
            sp.Children.Add(cb);
            sp.Children.Add(new TextBlock { Text = Loc.T(subKey), Style = (Style)FindResource("Sub"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 70, 0) });
            return new Border { Style = (Style)FindResource("Panel"), Margin = new Thickness(0, 14, 0, 0), Child = sp };
        }

        // ================== 4. тур по разделам ==================

        static readonly (string nav, string key)[] TourStops =
        {
            ("NavHome", "home"), ("NavSnow", "snow"), ("NavDock", "dock"), ("NavIsland", "island"), ("NavWe", "we"),
            ("NavWallpapers", "live"), ("NavPresets", "presets"), ("NavTopBuilds", "top"), ("NavCustom", "custom"),
            ("NavAnim", "anim"), ("NavChats", "chats"), ("NavPlus", "plus"), ("NavSettings", "settings"),
        };

        void TourCoach()
        {
            var stops = TourStops.Where(t => FindName(t.nav) is RadioButton r && r.Visibility == Visibility.Visible).ToArray();
            if (stops.Length == 0) { TourDone(); return; }

            // Слой: затемнение с «окном» вокруг пункта меню, светящаяся рамка и карточка с подсказкой
            var layer = new Canvas { Focusable = true, Background = Brushes.Transparent, ClipToBounds = true };
            Grid.SetRowSpan(layer, 99);
            Grid.SetColumnSpan(layer, 99);
            var hole = new RectangleGeometry(new Rect(0, 0, 0, 0), 12, 12);
            var full = new RectangleGeometry(new Rect(0, 0, 4000, 4000));
            var dim = new Path
            {
                Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, hole),
                Fill = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), Opacity = 0
            };
            layer.Children.Add(dim);
            // Начальные размеры и место — числа, а не «авто»: анимация из «авто» (NaN) роняла тур, и невидимый слой
            // оставался поверх окна — обучение «зависало»
            var ring = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), IsHitTestVisible = false, Opacity = 0, Width = 0, Height = 0 };
            Canvas.SetLeft(ring, 0);
            Canvas.SetTop(ring, 0);
            ring.SetResourceReference(Border.BorderBrushProperty, "Accent");
            ring.Effect = new System.Windows.Media.Effects.DropShadowEffect { ShadowDepth = 0, BlurRadius = 18, Opacity = 0.9, Color = Color.FromRgb(0x4A, 0x97, 0xFF) };
            layer.Children.Add(ring);

            var counter = new TextBlock { Style = (Style)FindResource("Sub"), FontSize = 12 };
            var title = new TextBlock { FontSize = 18, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
            var text = new TextBlock { Style = (Style)FindResource("Sub"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            var back = new Button { Style = (Style)FindResource("GlassButton"), Content = Loc.T("tour.back"), Padding = new Thickness(14, 8, 14, 8) };
            var next = new Button { Style = (Style)FindResource("PrimaryButton"), Margin = new Thickness(8, 0, 0, 0) };
            var skip = new TextBlock { Text = Loc.T("tour.skip"), Style = (Style)FindResource("Sub"), FontSize = 12.5, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
            var btns = new DockPanel { Margin = new Thickness(0, 16, 0, 0), LastChildFill = false };
            DockPanel.SetDock(skip, System.Windows.Controls.Dock.Left);
            btns.Children.Add(skip);
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            right.Children.Add(back);
            right.Children.Add(next);
            DockPanel.SetDock(right, System.Windows.Controls.Dock.Right);
            btns.Children.Add(right);
            var body = new StackPanel();
            body.Children.Add(counter);
            body.Children.Add(title);
            body.Children.Add(text);
            body.Children.Add(btns);

            var inner = new Border { CornerRadius = new CornerRadius(18), Padding = new Thickness(18, 16, 18, 14), Child = body };
            inner.SetResourceReference(Border.BackgroundProperty, "CardBg");
            var card = new Border { Width = 340, CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1), Child = inner, Opacity = 0 };
            Canvas.SetLeft(card, 0);
            Canvas.SetTop(card, 0);
            card.SetResourceReference(Border.BackgroundProperty, "WinBg");
            card.SetResourceReference(Border.BorderBrushProperty, "CardRim");
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 34, ShadowDepth = 6, Opacity = 0.45, Color = Colors.Black };
            layer.Children.Add(card);
            Shell.Children.Add(layer);

            int i = 0;
            bool closed = false, first = true;

            void Place()
            {
                if (closed) return;
                try { PlaceCore(); }
                catch (Exception e) { Settings.Log(e); Close(true); }   // что-то пошло не так — убираем слой, чтобы окно не «зависло»
            }

            void PlaceCore()
            {
                var (navName, key) = stops[i];
                if (FindName(navName) is not RadioButton nav) return;
                Rect r;
                try { r = nav.TransformToAncestor(Shell).TransformBounds(new Rect(nav.RenderSize)); }
                catch { return; }
                r.Inflate(4, 3);
                double ms = first ? 1 : Motion.Ms(380);
                var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
                if (first)
                {
                    hole.Rect = r;
                    Canvas.SetLeft(ring, r.Left); Canvas.SetTop(ring, r.Top);
                    ring.Width = r.Width; ring.Height = r.Height;
                }
                else
                {
                    hole.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(r, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
                    Anim.To(ring, Canvas.LeftProperty, r.Left, ms);
                    Anim.To(ring, Canvas.TopProperty, r.Top, ms);
                    Anim.To(ring, WidthProperty, r.Width, ms);
                    Anim.To(ring, HeightProperty, r.Height, ms);
                }

                counter.Text = string.Format(Loc.T("tour.count"), i + 1, stops.Length);
                title.Text = Loc.T("tour.s." + key);
                text.Text = Loc.T("tour.s." + key + ".d");
                back.Visibility = i == 0 ? Visibility.Collapsed : Visibility.Visible;
                next.Content = Loc.T(i == stops.Length - 1 ? "tour.finish" : "tour.next");

                card.Measure(new Size(card.Width, double.PositiveInfinity));
                double ch = card.DesiredSize.Height, H = Shell.ActualHeight, W = Shell.ActualWidth;
                double left = Math.Min(r.Right + 22, Math.Max(12, W - card.Width - 16));
                double top = Math.Clamp(r.Top + r.Height / 2 - ch / 2, 14, Math.Max(14, H - ch - 14));
                if (first) { Canvas.SetLeft(card, left); Canvas.SetTop(card, top); }
                else { Anim.To(card, Canvas.LeftProperty, left, ms); Anim.To(card, Canvas.TopProperty, top, ms); }
                if (first)
                {
                    first = false;
                    Anim.To(dim, OpacityProperty, 1, Motion.Ms(260));
                    Anim.To(ring, OpacityProperty, 1, Motion.Ms(260));
                    Anim.To(card, OpacityProperty, 1, Motion.Ms(300), delayMs: Motion.Ms(80));
                }
                else
                {
                    Anim.To(title, OpacityProperty, 1, Motion.Ms(240), from: 0.2);
                    Anim.To(text, OpacityProperty, 1, Motion.Ms(300), from: 0.1);
                }
            }

            void Go(int to)
            {
                i = Math.Clamp(to, 0, stops.Length - 1);
                if (FindName(stops[i].nav) is RadioButton nav)
                {
                    nav.IsChecked = true;   // за затемнением открывается сам раздел
                    nav.BringIntoView();    // меню могло быть прокручено
                }
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Place));
            }

            void Close(bool done)
            {
                if (closed) return;
                closed = true;
                layer.IsHitTestVisible = false;
                SizeChanged -= OnSize;
                Anim.To(dim, OpacityProperty, 0, Motion.Ms(220));
                Anim.To(ring, OpacityProperty, 0, Motion.Ms(220));
                Anim.To(card, OpacityProperty, 0, Motion.Ms(220), done: () => Shell.Children.Remove(layer));
                if (done) TourDone(); else TourFinish(true);
            }

            void OnSize(object o, SizeChangedEventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Place));
            SizeChanged += OnSize;
            next.Click += (o, e) => { if (i == stops.Length - 1) Close(true); else Go(i + 1); };
            back.Click += (o, e) => Go(i - 1);
            skip.MouseLeftButtonUp += (o, e) => Close(false);
            layer.KeyDown += (o, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; Close(false); }
                else if (e.Key == Key.Right || e.Key == Key.Enter) { e.Handled = true; next.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
                else if (e.Key == Key.Left && i > 0) { e.Handled = true; Go(i - 1); }
            };
            layer.Loaded += (o, e) => layer.Focus();
            card.MouseLeftButtonUp += (o, e) => e.Handled = true;
            Go(0);
        }

        // ================== 5. готово ==================

        void TourDone()
        {
            var root = new StackPanel();
            root.Children.Add(TourTile("\U0001F389", Color.FromRgb(0xFF, 0x9F, 0x43), Color.FromRgb(0xF0, 0x5A, 0x7E)));
            root.Children.Add(TourTitle("tour.done.t"));
            root.Children.Add(TourText("tour.done.d"));
            Action close = null;
            var b = new Button { Style = (Style)FindResource("PrimaryButton"), Content = Loc.T("tour.done.go"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 4) };
            b.Click += (o, e) => close();
            root.Children.Add(b);
            close = BuildUi.Overlay(Shell, root, 440, () => TourFinish(false));
        }

        // ================== детали ==================

        FrameworkElement TourTile(string glyph, Color a, Color b)
        {
            var tile = new Border
            {
                Width = 76, Height = 76, CornerRadius = new CornerRadius(22), HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 16), Background = new LinearGradientBrush(a, b, 45),
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1)
            };
            tile.Child = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 36, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            tile.Loaded += (o, e) =>
            {
                var sc = (ScaleTransform)tile.RenderTransform;
                Anim.To(sc, ScaleTransform.ScaleXProperty, 1, Motion.Ms(520), from: 0.7, ease: Anim.Spring);
                Anim.To(sc, ScaleTransform.ScaleYProperty, 1, Motion.Ms(520), from: 0.7, ease: Anim.Spring);
            };
            return tile;
        }

        static TextBlock TourTitle(string key) =>
            new TextBlock { Text = Loc.T(key), FontSize = 22, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };

        TextBlock TourText(string key, double size = 13.5) =>
            new TextBlock { Text = Loc.T(key), Style = (Style)FindResource("Sub"), FontSize = size, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 8, 10, 0) };

        FrameworkElement TourButtons(string leftKey, Action left, string rightKey, Action rightAct)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 4) };
            var a = new Button { Style = (Style)FindResource("GlassButton"), Content = Loc.T(leftKey) };
            a.Click += (o, e) => left();
            var b = new Button { Style = (Style)FindResource("PrimaryButton"), Content = Loc.T(rightKey), Margin = new Thickness(10, 0, 0, 0) };
            b.Click += (o, e) => rightAct();
            sp.Children.Add(a);
            sp.Children.Add(b);
            return sp;
        }
    }
}
