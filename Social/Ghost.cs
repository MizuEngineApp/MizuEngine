// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Windows;
using System.Windows.Controls;

namespace MizuEngine
{
    /// <summary>
    /// 0.12.1 (Mizu Plus) — «Призрак», как в AyuGram: читать, не ставя «прочитано», не показывать «в сети» и «печатает…».
    /// Работает только пока действует Plus; настройки в «Настройки → Призрак» и кнопкой-призраком в «Чатах».
    /// </summary>
    internal static class Ghost
    {
        static Settings S => Inbox.Prefs;

        /// <summary>Призрак включён и Plus действует.</summary>
        public static bool On => S?.GhostOn == true && Plus.IsActive;

        public static bool NoRead => On && S.GhostNoRead;
        public static bool NoOnline => On && S.GhostNoOnline;
        public static bool NoTyping => On && S.GhostNoTyping;
        public static bool ReadOnReply => On && S.GhostNoRead && S.GhostReadOnReply;

        public static event Action Changed;

        public static void Set(bool on)
        {
            if (S == null) return;
            S.GhostOn = on;
            S.Save();
            Changed?.Invoke();
        }

        /// <summary>Страница «Настройки → Призрак».</summary>
        public static FrameworkElement Page(Action<string> toast)
        {
            var sp = new StackPanel();
            var head = UI.Row(UI.L("ghost.title", 18, true), UI.PlusAfter(18, 8));
            sp.Children.Add(head);
            var sub = UI.L("ghost.sub", 12.5, sub: true, wrap: true);
            sub.Margin = new Thickness(0, 6, 0, 4);
            sp.Children.Add(sub);

            bool can = Plus.IsActive && S != null;
            CheckBox Sw(string key, bool value, Action<bool> set, string hint = null)
            {
                var c = new CheckBox { Style = (Style)UI.Owner.FindResource("Switch"), IsChecked = value, Margin = new Thickness(0, 14, 0, 0), IsEnabled = can };
                c.SetResourceReference(ContentControl.ContentProperty, key);
                c.Click += (s, e) => { set(c.IsChecked == true); S.Save(); Changed?.Invoke(); };
                sp.Children.Add(c);
                if (hint != null)
                {
                    var h = UI.L(hint, 12, sub: true, wrap: true);
                    h.Margin = new Thickness(0, 4, 0, 0);
                    sp.Children.Add(h);
                }
                return c;
            }

            var main = Sw("ghost.on", S?.GhostOn == true, v => S.GhostOn = v);
            var group = new StackPanel { Margin = new Thickness(18, 4, 0, 0) };
            sp.Children.Add(group);
            var opts = new StackPanel();
            group.Children.Add(opts);
            void Opt(string key, bool value, Action<bool> set, string hint)
            {
                var c = Sw(key, value, set, hint);
                sp.Children.Remove(c);
                opts.Children.Add(c);
                if (hint != null)
                {
                    var h = sp.Children[sp.Children.Count - 1];
                    sp.Children.Remove(h);
                    opts.Children.Add(h);
                }
            }
            Opt("ghost.read", S?.GhostNoRead ?? true, v => S.GhostNoRead = v, "ghost.read.d");
            Opt("ghost.reply", S?.GhostReadOnReply ?? true, v => S.GhostReadOnReply = v, "ghost.reply.d");
            Opt("ghost.online", S?.GhostNoOnline ?? true, v => S.GhostNoOnline = v, "ghost.online.d");
            Opt("ghost.typing", S?.GhostNoTyping ?? true, v => S.GhostNoTyping = v, null);
            void Dim() => Anim.To(group, UIElement.OpacityProperty, main.IsChecked == true ? 1 : 0.45, Motion.Ms(200));
            group.Opacity = main.IsChecked == true ? 1 : 0.45;
            main.Click += (s, e) => Dim();

            if (!can)
            {
                var get = UI.Primary("decor.get", (s, e) => UI.OpenPlus?.Invoke());
                get.HorizontalAlignment = HorizontalAlignment.Left;
                get.Margin = new Thickness(0, 16, 0, 0);
                sp.Children.Add(get);
            }
            return new Border { Style = (Style)UI.Owner.FindResource("Panel"), Child = sp };
        }
    }
}
