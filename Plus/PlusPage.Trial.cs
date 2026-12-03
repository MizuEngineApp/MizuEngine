// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MizuEngine
{
    /// <summary>
    /// 0.12: «3 дня Mizu Plus бесплатно» (под покупкой; пока идёт — таймер до конца, закончился — карточка пропадает)
    /// и «Пригласи друга — +7 дней обоим». Всё проверяет сервер (v13.sql), здесь только показываем.
    /// </summary>
    internal sealed partial class PlusPage
    {
        /// <summary>Карточка пробного периода. Пока сервер не ответил — пустая; недоступно и не идёт — так и остаётся пустой.</summary>
        FrameworkElement TrialCard()
        {
            var slot = new ContentControl { Visibility = Visibility.Collapsed };
            _ = Fill();
            async Task Fill()
            {
                var t = await PlusApi.TrialStatus();
                if (t == null || (!t.Available && !(t.Active && t.EndsAt > DateTime.UtcNow))) return;
                slot.Content = t.Active ? TrialRunning(t.EndsAt) : TrialOffer();
                slot.Visibility = Visibility.Visible;
                Anim.To(slot, UIElement.OpacityProperty, 1, Motion.Ms(320), from: 0);
            }
            return slot;
        }

        Border TrialShell(UIElement child)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(22), Padding = new Thickness(22, 18, 22, 18), Margin = new Thickness(0, 16, 0, 0),
                BorderThickness = new Thickness(1.2), Child = child,
                Background = new LinearGradientBrush(Color.FromArgb(0x48, 0x4D, 0xA8, 0xFF), Color.FromArgb(0x40, 0x8B, 0x5C, 0xF6), 0),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x90, 0x9C, 0xC4, 0xFF))
            };
            return card;
        }

        FrameworkElement TrialOffer()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var gift = new Border
            {
                Width = 50, Height = 50, CornerRadius = new CornerRadius(15), Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = new LinearGradientBrush(UI.PlusLight, UI.PlusMid, 45),
                Child = new TextBlock { Text = "\U0001F381", FontFamily = new FontFamily("Segoe UI Emoji"), FontSize = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            g.Children.Add(gift);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(UI.L("trial.title", 17, true, wrap: true));
            var d = UI.L("trial.d", 12.5, sub: true, wrap: true);
            d.Margin = new Thickness(0, 4, 12, 0);
            text.Children.Add(d);
            Grid.SetColumn(text, 1);
            g.Children.Add(text);
            Button go = null;
            go = UI.Primary("trial.start", async (s, e) =>
            {
                go.IsEnabled = false;
                string err = await PlusApi.StartTrial();
                if (err != null) { _toast(err); go.IsEnabled = true; return; }
                _toast(Loc.T("trial.started"));
                Refresh();
            });
            go.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(go, 2);
            g.Children.Add(go);
            return TrialShell(g);
        }

        FrameworkElement TrialRunning(DateTime endsUtc)
        {
            var sp = new StackPanel();
            sp.Children.Add(UI.L("trial.running", 15, true));
            var left = UI.T("", 30, true);
            left.Margin = new Thickness(0, 6, 0, 0);
            left.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
            sp.Children.Add(left);
            var until = UI.T(string.Format(Loc.T("trial.until"), endsUtc.ToLocalTime().ToString("d MMMM, HH:mm")), 12.5, sub: true);
            sp.Children.Add(until);
            var note = UI.L("trial.after", 12.5, sub: true, wrap: true);
            note.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(note);
            var card = TrialShell(sp);

            void Tick()
            {
                var rest = endsUtc - DateTime.UtcNow;
                if (rest <= TimeSpan.Zero) { left.Text = Loc.T("trial.over"); return; }
                left.Text = rest.Days > 0
                    ? string.Format(Loc.T("trial.left_days"), rest.Days, rest.Hours, rest.Minutes, rest.Seconds)
                    : $"{rest.Hours:00}:{rest.Minutes:00}:{rest.Seconds:00}";
            }
            Tick();
            // Таймер идёт, только пока карточка на экране
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (s, e) =>
            {
                Tick();
                if (endsUtc <= DateTime.UtcNow) { timer.Stop(); Anim.To(card, UIElement.OpacityProperty, 0, Motion.Ms(400), done: () => card.Visibility = Visibility.Collapsed); }
            };
            card.Loaded += (s, e) => timer.Start();
            card.Unloaded += (s, e) => timer.Stop();
            return card;
        }

        // ================== пригласи друга ==================

        FrameworkElement InviteSection()
        {
            var sp = new StackPanel();
            var title = UI.L("invite.title", 18, true);
            title.Margin = new Thickness(2, 26, 0, 12);
            sp.Children.Add(title);
            var body = new StackPanel();
            body.Children.Add(UI.L("invite.d", 13, sub: true, wrap: true));
            var holder = new StackPanel();
            body.Children.Add(holder);
            sp.Children.Add(UI.Card(body, 0));
            sp.Visibility = Visibility.Collapsed;
            _ = Fill();
            async Task Fill()
            {
                var i = await PlusApi.InviteStatus();
                if (i == null) return;
                sp.Visibility = Visibility.Visible;
                Anim.To(sp, UIElement.OpacityProperty, 1, Motion.Ms(320), from: 0);

                // Мой ник для приглашения + «Скопировать приглашение»
                if (!string.IsNullOrEmpty(i.Handle))
                {
                    var row = new Grid { Margin = new Thickness(0, 14, 0, 0) };
                    row.ColumnDefinitions.Add(new ColumnDefinition());
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var mine = new StackPanel();
                    mine.Children.Add(UI.L("invite.your", 12.5, sub: true));
                    var h = UI.T("@" + i.Handle, 20, true);
                    h.FontFamily = new FontFamily("Consolas, Cascadia Mono, Segoe UI");
                    mine.Children.Add(h);
                    row.Children.Add(mine);
                    var copy = UI.Glass("\uE8C8", "invite.copy", (s, e) =>
                    {
                        try { Clipboard.SetText(string.Format(Loc.T("invite.text"), i.Handle)); _toast(Loc.T("invite.copied")); }
                        catch (Exception ex) { Settings.Log(ex); }
                    }, 9);
                    copy.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(copy, 1);
                    row.Children.Add(copy);
                    holder.Children.Add(row);
                }
                var stats = UI.T(string.Format(Loc.T("invite.stats"), i.Invited, i.Rewarded), 12.5, sub: true);
                stats.Margin = new Thickness(0, 10, 0, 0);
                holder.Children.Add(stats);

                // Новичок: «Кто тебя пригласил?»
                if (i.CanClaim)
                {
                    var ask = UI.L("invite.ask", 14, true);
                    ask.Margin = new Thickness(0, 18, 0, 8);
                    holder.Children.Add(ask);
                    var box = UI.Field("", 40);
                    box.SetResourceReference(FrameworkElement.TagProperty, "invite.ask.hint");
                    Button ok = null;
                    ok = UI.Primary("invite.ok", async (s, e) =>
                    {
                        string code = box.Text.Trim();
                        if (code.Length < 3) { _toast(Loc.T("err.invite_not_found")); return; }
                        ok.IsEnabled = false;
                        string err = await PlusApi.ClaimInvite(code);
                        ok.IsEnabled = true;
                        if (err != null) { _toast(err); return; }
                        _toast(Loc.T("invite.claimed"));
                        Refresh();
                    });
                    ok.Margin = new Thickness(10, 0, 0, 0);
                    var line = new Grid();
                    line.ColumnDefinitions.Add(new ColumnDefinition());
                    line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    line.Children.Add(box);
                    Grid.SetColumn(ok, 1);
                    line.Children.Add(ok);
                    holder.Children.Add(line);
                }
                else if (i.Claimed && !i.ClaimedRewarded)
                {
                    long minutes = Math.Max(1, (3600 - i.MySeconds + 59) / 60);
                    var wait = UI.T(string.Format(Loc.T("invite.wait"), minutes), 12.5, sub: true, wrap: true);
                    wait.Margin = new Thickness(0, 10, 0, 0);
                    holder.Children.Add(wait);
                }
                var rules = UI.L("invite.rules", 11.5, sub: true, wrap: true);
                rules.Margin = new Thickness(0, 14, 0, 0);
                holder.Children.Add(rules);
            }
            return sp;
        }
    }
}
