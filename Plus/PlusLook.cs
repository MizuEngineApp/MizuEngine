// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WPath = System.Windows.Shapes.Path;

namespace MizuEngine
{
    /// <summary>
    /// 0.12.1 — оформление подписчика Mizu Plus, которое видят все:
    /// градиентный ник, значок-статус рядом с ником, цвет значка Plus и «стаж» подписки (1 / 3 / 6 / 12 месяцев).
    /// Всё рисуется самой программой (векторные значки, статичные кисти) — в списках ничего не анимируется и не грузит ПК.
    /// На сервере: profiles.nick_style, status_icon, plus_color, plus_since (Server/v14.sql).
    /// </summary>
    internal static class PlusLook
    {
        // ================== градиентный ник ==================

        public static readonly string[] NickStyles = { "aurora", "sunset", "ocean", "sakura", "gold", "mint", "fire", "ice", "galaxy", "rainbow" };

        static readonly Dictionary<string, Brush> _nickCache = new Dictionary<string, Brush>();

        static Color C(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

        static Color[] NickColors(string style) => style switch
        {
            "aurora"  => new[] { C(0x5EEAD4), C(0x60A5FA), C(0xA78BFA) },
            "sunset"  => new[] { C(0xFDBA74), C(0xF472B6), C(0xA855F7) },
            "ocean"   => new[] { C(0x67E8F9), C(0x3B82F6), C(0x1D4ED8) },
            "sakura"  => new[] { C(0xFBCFE8), C(0xF472B6), C(0xE879F9) },
            "gold"    => new[] { C(0xFDE68A), C(0xF59E0B), C(0xD97706) },
            "mint"    => new[] { C(0xA7F3D0), C(0x34D399), C(0x10B981) },
            "fire"    => new[] { C(0xFDE047), C(0xF97316), C(0xEF4444) },
            "ice"     => new[] { C(0xF0F9FF), C(0xBAE6FD), C(0x7DD3FC) },
            "galaxy"  => new[] { C(0x818CF8), C(0xC084FC), C(0x22D3EE) },
            "rainbow" => new[] { C(0xF87171), C(0xFBBF24), C(0x4ADE80), C(0x38BDF8), C(0xA78BFA), C(0xF472B6) },
            _ => null
        };

        public static bool IsNickStyle(string s) => s != null && Array.IndexOf(NickStyles, s) >= 0;

        /// <summary>Кисть для ника (замороженная, общая для всех строк — экономит память).</summary>
        public static Brush NickBrush(string style)
        {
            if (!IsNickStyle(style)) return null;
            if (_nickCache.TryGetValue(style, out var b)) return b;
            var cs = NickColors(style);
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0.2), EndPoint = new Point(1, 0.8) };
            for (int i = 0; i < cs.Length; i++) g.GradientStops.Add(new GradientStop(cs[i], cs.Length == 1 ? 0 : i / (double)(cs.Length - 1)));
            g.Freeze();
            _nickCache[style] = g;
            return g;
        }

        /// <summary>Есть ли у человека оформление Plus (подписка действует).</summary>
        static bool Has(Profile p) => p != null && p.IsPlus;

        /// <summary>Покрасить ник подписчика градиентом. Без Plus или без стиля — ник остаётся как был.</summary>
        public static TextBlock Nick(TextBlock t, Profile p)
        {
            if (t == null || !Has(p)) return t;
            var b = NickBrush(p.NickStyle);
            if (b != null) t.Foreground = b;
            return t;
        }

        /// <summary>
        /// Крупный ник в шапке профиля: градиент медленно «переливается» (блик едет слева направо).
        /// Одна анимация на экран, 30 к/с — нагрузки нет.
        /// </summary>
        public static TextBlock NickLive(TextBlock t, Profile p)
        {
            if (t == null || !Has(p) || !IsNickStyle(p.NickStyle)) return t;
            var cs = NickColors(p.NickStyle);
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0.2), EndPoint = new Point(1, 0.8), SpreadMethod = GradientSpreadMethod.Reflect };
            for (int i = 0; i < cs.Length; i++) g.GradientStops.Add(new GradientStop(cs[i], cs.Length == 1 ? 0 : i / (double)(cs.Length - 1)));
            if (Motion.Off) { g.Freeze(); t.Foreground = g; return t; }
            var shift = new TranslateTransform();
            g.RelativeTransform = shift;
            t.Foreground = g;
            var a = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(4.5)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            Timeline.SetDesiredFrameRate(a, 30);
            t.Loaded += (s, e) => shift.BeginAnimation(TranslateTransform.XProperty, a);
            t.Unloaded += (s, e) => shift.BeginAnimation(TranslateTransform.XProperty, null);
            return t;
        }

        // ================== значок-статус ==================

        public static readonly string[] Statuses = { "star", "heart", "bolt", "moon", "sun", "flame", "crown", "music", "game", "snow", "diamond", "sparkle" };

        public static bool IsStatus(string s) => s != null && Array.IndexOf(Statuses, s) >= 0;

        /// <summary>Значок-статус размером size — глянцевый, в стиле Apple (AppleIcons), как сердечко-реакция.</summary>
        public static FrameworkElement StatusIcon(string id, double size) => IsStatus(id) ? AppleIcons.View(AppleIcons.Status(id), size) : null;

        /// <summary>Корона — только у автора MizuEngine (админа); остальным в выборе её нет (сервер тоже не даст).</summary>
        public static bool CanUseStatus(Profile me, string id) => id != "crown" || me?.IsAdmin == true;

        // ================== цвет значка Plus ==================

        public static readonly string[] BadgeColors = { "violet", "gold", "sky", "pink", "mint", "ruby" };

        public static bool IsBadgeColor(string s) => s != null && Array.IndexOf(BadgeColors, s) >= 0;

        /// <summary>Светлый / средний / глубокий цвет значка. null — фирменный фиолетовый.</summary>
        public static (Color light, Color mid, Color deep) BadgeTones(string color) => color switch
        {
            "gold" => (C(0xFDE68A), C(0xF59E0B), C(0xB45309)),
            "sky"  => (C(0xBAE6FD), C(0x38BDF8), C(0x0369A1)),
            "pink" => (C(0xFBCFE8), C(0xEC4899), C(0xBE185D)),
            "mint" => (C(0xA7F3D0), C(0x10B981), C(0x047857)),
            "ruby" => (C(0xFECACA), C(0xEF4444), C(0xB91C1C)),
            _      => (UI.PlusLight, UI.PlusMid, UI.PlusDeep)
        };

        static readonly Dictionary<string, Brush> _badgeCache = new Dictionary<string, Brush>();

        public static Brush BadgeBrush(string color)
        {
            string key = IsBadgeColor(color) ? color : "violet";
            if (_badgeCache.TryGetValue(key, out var b)) return b;
            var t = BadgeTones(key);
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            g.GradientStops.Add(new GradientStop(t.light, 0));
            g.GradientStops.Add(new GradientStop(t.mid, 0.55));
            g.GradientStops.Add(new GradientStop(t.deep, 1));
            g.Freeze();
            _badgeCache[key] = g;
            return g;
        }

        // ================== стаж ==================

        /// <summary>Сколько полных месяцев подписка идёт без перерыва (0 — меньше месяца или нет Plus).</summary>
        public static int TenureMonths(Profile p)
        {
            if (!Has(p) || p.PlusSince == DateTime.MinValue) return 0;
            var now = DateTime.UtcNow;
            int m = (now.Year - p.PlusSince.Year) * 12 + now.Month - p.PlusSince.Month;
            if (now.Day < p.PlusSince.Day) m--;
            return Math.Max(0, m);
        }

        /// <summary>Ступень стажа: 0 — нет, 1 — месяц, 3, 6 или 12 месяцев.</summary>
        public static int TenureLevel(int months) => months >= 12 ? 12 : months >= 6 ? 6 : months >= 3 ? 3 : months >= 1 ? 1 : 0;

        public static string TenureText(int months)
        {
            if (months <= 0) return Loc.T("plus.tenure.new");
            if (months >= 12 && months % 12 == 0) return Plural(months / 12, "plus.tenure.year");
            return Plural(months, "plus.tenure.month");
        }

        /// <summary>«1 месяц / 2 месяца / 5 месяцев» (в английском — 1 / 2+).</summary>
        static string Plural(int n, string key)
        {
            int m10 = n % 10, m100 = n % 100;
            string form = m10 == 1 && m100 != 11 ? "1" : m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14) ? "2" : "5";
            return string.Format(Loc.T(key + form), n);
        }

        /// <summary>Подсказка у значка: «Mizu Plus · 6 мес.».</summary>
        public static string BadgeTip(Profile p)
        {
            if (!Has(p)) return Loc.T("plus.badge_tip");
            int m = TenureMonths(p);
            return m <= 0 ? Loc.T("plus.badge_tip") : Loc.T("plus.badge_tip") + "\n" + Loc.T("plus.tenure") + ": " + TenureText(m);
        }

        // ================== значок + статус после ника ==================

        /// <summary>Значок Plus в цвете подписчика (со ступенью стажа) и его значок-статус.</summary>
        public static FrameworkElement After(Profile p, double size, double left, bool big)
        {
            var badge = UI.PlusBadge(size, big, color: p?.PlusColor, tenure: TenureLevel(TenureMonths(p)));
            badge.ToolTip = BadgeTip(p);
            var st = Has(p) ? StatusIcon(p.StatusIcon, Math.Round(size * 0.95)) : null;
            if (st == null) { badge.Margin = new Thickness(left, 0, 0, 0); return badge; }
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(left, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(badge);
            st.Margin = new Thickness(Math.Max(4, size * 0.3), 0, 0, 0);
            st.ToolTip = Loc.T("plus.status." + p.StatusIcon);
            row.Children.Add(st);
            return row;
        }

        // ================== редактор (профиль и вкладка Plus) ==================

        /// <summary>
        /// Карточка «Ник, статус и значок»: живой пример строки с ником, плитки градиентов, значков-статусов и цветов значка.
        /// Без Plus всё видно, но выбрать нельзя (кнопка «Оформить»).
        /// </summary>
        public static FrameworkElement Editor(Profile me, Action<string> toast, Func<Task> saved, bool bare = false, bool buttons = false)
        {
            bool can = Plus.IsActive && me != null;
            var sp = new StackPanel();
            if (!bare)
            {
                var head = UI.Row(UI.L("plus.look.title", 16, true), UI.PlusAfter(18, 8));
                sp.Children.Add(head);
                var sub = UI.L(can ? "plus.look.sub" : "plus.look.sub.locked", 12.5, sub: true, wrap: true);
                sub.Margin = new Thickness(0, 4, 0, 0);
                sp.Children.Add(sub);
            }

            // ---- живой пример ----
            var preview = new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 12, 0, 0), BorderThickness = new Thickness(1) };
            preview.SetResourceReference(Border.BackgroundProperty, "HoverBg");
            preview.SetResourceReference(Border.BorderBrushProperty, "CardRim");
            sp.Children.Add(preview);
            var demo = me != null ? Copy(me) : new Profile { Nickname = "MizuEngine", Handle = "mizu", PlusForever = true };
            if (!demo.IsPlus) demo.PlusForever = true;   // пример всегда показываем «как с Plus»
            void Redraw()
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.Children.Add(UI.Avatar(demo, 40));
                var col = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                var name = UI.Row(Nick(UI.T(demo.Nickname, 15.5, true), demo));
                if (demo.Verified) { var b = UI.Badge(16, demo.Badge); b.Margin = new Thickness(6, 0, 0, 0); name.Children.Add(b); }
                name.Children.Add(After(demo, 16, 6, false));
                col.Children.Add(name);
                col.Children.Add(UI.T(string.IsNullOrEmpty(demo.Handle) ? Loc.T("plus.look.preview") : "@" + demo.Handle, 12, sub: true));
                Grid.SetColumn(col, 1);
                g.Children.Add(col);
                preview.Child = g;
                Motion.Pop(preview, 1.02);
            }
            Redraw();

            var error = UI.Error();
            bool busy = false;
            var nickTiles = new List<(Border b, string id)>();
            var statTiles = new List<(Border b, string id)>();
            var colorTiles = new List<(Border b, string id)>();
            // 0.12.1: выбор не сохраняется сразу — сначала можно повыбирать (меняется только пример сверху).
            // Сохраняется кнопкой «Сохранить» (в «Оформлении» профиля) или молча, когда карточку закрыли или ушли на другую вкладку.
            var saved0 = (nick: demo.NickStyle, status: demo.StatusIcon, color: demo.PlusColor);
            bool Dirty() => can && (demo.NickStyle, demo.StatusIcon, demo.PlusColor) != (saved0.nick, saved0.status, saved0.color);
            Border bar = null;

            void Pick(Action apply)
            {
                if (!can || busy) return;
                UI.ShowError(error, null);
                apply();
                Redraw();
                Mark();
                ShowBar();
            }

            async Task<bool> Commit(bool quiet)
            {
                if (!Dirty() || busy) return true;
                busy = true;
                var ch = new JsonObject();
                if (demo.NickStyle != saved0.nick) ch["nick_style"] = demo.NickStyle;
                if (demo.StatusIcon != saved0.status) ch["status_icon"] = demo.StatusIcon;
                if (demo.PlusColor != saved0.color) ch["plus_color"] = demo.PlusColor;
                var sending = (demo.NickStyle, demo.StatusIcon, demo.PlusColor);
                string err = await SocialApi.UpdateMe(ch);
                busy = false;
                if (err != null)
                {
                    UI.ShowError(error, err);
                    toast?.Invoke(err);   // ошибку видно сразу, даже если подпись внизу карточки за краем экрана
                    return false;
                }
                saved0 = sending;
                ShowBar();
                toast?.Invoke(Loc.T("profile.saved"));
                if (!quiet && saved != null) await saved();
                return true;
            }

            void Cancel()
            {
                (demo.NickStyle, demo.StatusIcon, demo.PlusColor) = (saved0.nick, saved0.status, saved0.color);
                UI.ShowError(error, null);
                Redraw();
                Mark();
                ShowBar();
            }

            // Кнопки появляются, только когда что-то поменял
            void ShowBar()
            {
                if (bar == null) return;
                bool show = Dirty();
                bool shown = bar.Visibility == Visibility.Visible && bar.IsHitTestVisible;
                if (show == shown) return;
                var tt = (TranslateTransform)bar.RenderTransform;
                if (show)
                {
                    bar.Visibility = Visibility.Visible;
                    bar.IsHitTestVisible = true;
                    Anim.To(bar, UIElement.OpacityProperty, 1, Motion.Ms(200), from: 0);
                    Anim.To(tt, TranslateTransform.YProperty, 0, Motion.Ms(320), from: 8, ease: Anim.Spring);
                }
                else
                {
                    bar.IsHitTestVisible = false;
                    Anim.To(bar, UIElement.OpacityProperty, 0, Motion.Ms(160), done: () => { if (!bar.IsHitTestVisible) bar.Visibility = Visibility.Collapsed; });
                }
            }

            // Ушёл со страницы, закрыл «Оформление» или окно — несохранённое сохраняем молча
            sp.IsVisibleChanged += (s, e) => { if (!(bool)e.NewValue && Dirty()) _ = Commit(quiet: true); };
            sp.Unloaded += (s, e) => { if (Dirty()) _ = Commit(quiet: true); };

            // ---- ник ----
            sp.Children.Add(Head("plus.look.nick"));
            var nicks = new WrapPanel();
            Border NickTile(string id)
            {
                var t = new TextBlock { Text = id == null ? Loc.T("decor.none") : Loc.T("plus.nick." + id), FontSize = 14, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center };
                if (id == null) t.SetResourceReference(TextBlock.ForegroundProperty, "Text");
                else t.Foreground = NickBrush(id);
                var b = Tile(t, 104, 40);
                b.MouseLeftButtonUp += (s, e) => Pick(() => demo.NickStyle = id);
                nickTiles.Add((b, id));
                return b;
            }
            nicks.Children.Add(NickTile(null));
            foreach (var id in NickStyles) nicks.Children.Add(NickTile(id));
            sp.Children.Add(nicks);

            // ---- значок-статус ----
            sp.Children.Add(Head("plus.look.status"));
            var stats = new WrapPanel();
            Border StatTile(string id)
            {
                FrameworkElement icon = id == null ? (FrameworkElement)UI.Icon("", 13) : StatusIcon(id, 24);
                icon.HorizontalAlignment = HorizontalAlignment.Center;
                var b = Tile(icon, 48, 48);
                b.ToolTip = id == null ? Loc.T("decor.none") : Loc.T("plus.status." + id);
                b.MouseLeftButtonUp += (s, e) => Pick(() => demo.StatusIcon = id);
                statTiles.Add((b, id));
                return b;
            }
            stats.Children.Add(StatTile(null));
            foreach (var id in Statuses) if (CanUseStatus(me, id)) stats.Children.Add(StatTile(id));
            sp.Children.Add(stats);

            // ---- цвет значка ----
            sp.Children.Add(Head("plus.look.badge"));
            var colors = new WrapPanel();
            Border ColorTile(string id)
            {
                var badge = UI.PlusBadge(26, clickable: false, color: id);
                badge.ToolTip = null;
                var stack = new StackPanel();
                badge.HorizontalAlignment = HorizontalAlignment.Center;
                stack.Children.Add(badge);
                var lt = UI.L("plus.color." + id, 11.5, true);
                lt.HorizontalAlignment = HorizontalAlignment.Center;
                lt.Margin = new Thickness(0, 4, 0, 0);
                stack.Children.Add(lt);
                var b = Tile(stack, 84, 64);
                string value = id == "violet" ? null : id;
                b.MouseLeftButtonUp += (s, e) => Pick(() => demo.PlusColor = value);
                colorTiles.Add((b, value));
                return b;
            }
            foreach (var id in BadgeColors) colors.Children.Add(ColorTile(id));
            sp.Children.Add(colors);

            // Подсветка выбранного (обновляется после каждого выбора)
            void Mark()
            {
                foreach (var (b, id) in nickTiles) Select(b, (demo.NickStyle ?? "") == (id ?? "") || (id == null && !IsNickStyle(demo.NickStyle)));
                foreach (var (b, id) in statTiles) Select(b, (demo.StatusIcon ?? "") == (id ?? "") || (id == null && !IsStatus(demo.StatusIcon)));
                foreach (var (b, id) in colorTiles) Select(b, (demo.PlusColor ?? "") == (id ?? "") || (id == null && !IsBadgeColor(demo.PlusColor)));
            }
            Mark();

            sp.Children.Add(error);
            if (buttons && can)
            {
                var save = UI.Primary("plus.look.save", async (s, e) => await Commit(quiet: false));
                var undo = UI.Glass("\uE7A7", "plus.look.cancel", (s, e) => Cancel(), 9);
                undo.Margin = new Thickness(10, 0, 0, 0);
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(save);
                row.Children.Add(undo);
                bar = new Border { Child = row, Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed, Opacity = 0, IsHitTestVisible = false, RenderTransform = new TranslateTransform() };
                sp.Children.Add(bar);
            }
            if (bare) return sp;
            if (!can)
            {
                var get = UI.Primary("decor.get", (s, e) => UI.OpenPlus?.Invoke());
                get.Margin = new Thickness(0, 14, 0, 0);
                get.HorizontalAlignment = HorizontalAlignment.Left;
                sp.Children.Add(get);
            }
            return UI.Card(sp);

            Border Tile(UIElement child, double w, double h)
            {
                var b = new Border
                {
                    MinWidth = w, Height = h, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(10, 0, 10, 0),
                    Margin = new Thickness(0, 0, 8, 8), Child = child, Cursor = can ? Cursors.Hand : Cursors.Arrow, Opacity = can ? 1 : 0.75
                };
                if (child is FrameworkElement fe) fe.VerticalAlignment = VerticalAlignment.Center;
                b.SetResourceReference(Border.BackgroundProperty, "HoverBg");
                b.SetResourceReference(Border.BorderBrushProperty, "CardRim");
                return b;
            }
        }

        static void Select(Border b, bool on)
        {
            b.BorderThickness = new Thickness(on ? 2 : 1);
            if (on) b.SetResourceReference(Border.BorderBrushProperty, "Accent");
            else b.SetResourceReference(Border.BorderBrushProperty, "CardRim");
        }

        static FrameworkElement Head(string key)
        {
            var t = UI.L(key, 13.5, true);
            t.Margin = new Thickness(0, 16, 0, 8);
            return t;
        }

        static Profile Copy(Profile p) => new Profile
        {
            Id = p.Id, Nickname = p.Nickname, Handle = p.Handle, AvatarUrl = p.AvatarUrl, Badge = p.Badge, Verified = p.Verified,
            PlusForever = p.PlusForever, PlusUntil = p.PlusUntil, PlusSince = p.PlusSince,
            NickStyle = p.NickStyle, StatusIcon = p.StatusIcon, PlusColor = p.PlusColor, AvatarFrame = p.AvatarFrame
        };

        // ================== стаж: карточка на вкладке Plus ==================

        /// <summary>«Твой стаж»: сколько месяцев подряд с Plus и шкала 1 → 3 → 6 → 12 месяцев с ближайшей наградой.</summary>
        public static FrameworkElement TenureCard(Profile me)
        {
            int months = TenureMonths(me);
            var sp = new StackPanel();
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition());
            var badge = UI.PlusBadge(46, big: true, clickable: false, color: me?.PlusColor, tenure: TenureLevel(months));
            badge.Margin = new Thickness(0, 0, 16, 0);
            top.Children.Add(badge);
            var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            col.Children.Add(UI.L("plus.tenure", 13, sub: true));
            col.Children.Add(UI.T(TenureText(months), 22, true));
            Grid.SetColumn(col, 1);
            top.Children.Add(col);
            sp.Children.Add(top);

            // Шкала ступеней
            int[] steps = { 1, 3, 6, 12 };
            var bar = new Grid { Margin = new Thickness(0, 18, 0, 0) };
            for (int i = 0; i < steps.Length; i++) bar.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < steps.Length; i++)
            {
                bool got = months >= steps[i];
                var cell = new StackPanel { Margin = new Thickness(i == 0 ? 0 : 4, 0, i == steps.Length - 1 ? 0 : 4, 0) };
                var line = new Border { Height = 6, CornerRadius = new CornerRadius(3) };
                if (got) line.Background = BadgeBrush(me?.PlusColor);
                else line.SetResourceReference(Border.BackgroundProperty, "HoverBg");
                cell.Children.Add(line);
                var mark = UI.Row(UI.PlusBadge(18, clickable: false, color: got ? me?.PlusColor : null, tenure: steps[i]));
                mark.Opacity = got ? 1 : 0.4;
                mark.Margin = new Thickness(0, 8, 0, 0);
                var lbl = UI.T(TenureText(steps[i]), 12, true);
                lbl.Margin = new Thickness(6, 0, 0, 0);
                lbl.VerticalAlignment = VerticalAlignment.Center;
                mark.Children.Add(lbl);
                cell.Children.Add(mark);
                Grid.SetColumn(cell, i);
                bar.Children.Add(cell);
            }
            sp.Children.Add(bar);

            int next = Array.Find(steps, s => s > months);
            var hint = UI.T(next == 0 ? Loc.T("plus.tenure.max") : string.Format(Loc.T("plus.tenure.next"), TenureText(next)), 12.5, sub: true, wrap: true);
            hint.Margin = new Thickness(0, 12, 0, 0);
            sp.Children.Add(hint);
            return UI.Card(sp);
        }
    }
}
