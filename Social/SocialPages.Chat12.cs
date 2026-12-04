// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Ellipse = System.Windows.Shapes.Ellipse;
using Shape = System.Windows.Shapes.Shape;
using WPath = System.Windows.Shapes.Path;

namespace MizuEngine
{
    /// <summary>
    /// Чаты 0.12: ответы, «печатает…», реакции-сердечки, правка и удаление, закреп, пересылка,
    /// @упоминания, поиск по переписке и галочки как в Telegram.
    /// Всё, что меняется у уже отправленных сообщений, приходит одним запросом chat_sync вместе с обычным опросом.
    /// </summary>
    internal sealed partial class SocialPages
    {
        // ================== галочки ==================

        /// <summary>Часики → одна галочка (доставлено) → две (прочитано), как в Telegram.</summary>
        sealed class Ticks : Grid
        {
            readonly TextBlock _clock;
            readonly WPath _one, _two;
            public bool IsRead { get; private set; }

            public Ticks(bool pending)
            {
                Width = 16; Height = 11;
                Margin = new Thickness(5, 1, 0, 0);
                VerticalAlignment = VerticalAlignment.Center;
                _clock = new TextBlock
                {
                    Text = "\uE823", FontFamily = (FontFamily)UI.Owner.FindResource("Icons"), FontSize = 10.5, Opacity = 0.6,
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center
                };
                _clock.SetResourceReference(TextBlock.ForegroundProperty, "ChatMineText");
                _one = Check("M1,5.8 L4,8.8 L10.2,2.2");
                _two = Check("M6.6,8.6 L7,9 L13.4,2.2");
                _two.Opacity = 0;
                _one.Opacity = 0.85;
                Children.Add(_clock);
                Children.Add(_one);
                Children.Add(_two);
                _clock.Visibility = pending ? Visibility.Visible : Visibility.Collapsed;
                _one.Visibility = pending ? Visibility.Collapsed : Visibility.Visible;
            }

            static WPath Check(string data)
            {
                var p = new WPath
                {
                    Data = Geometry.Parse(data), StrokeThickness = 1.5,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
                };
                p.SetResourceReference(Shape.StrokeProperty, "ChatMineText");
                return p;
            }

            /// <summary>Сервер принял сообщение: часики меняются на галочку.</summary>
            public void Sent()
            {
                if (_one.Visibility == Visibility.Visible) return;
                _clock.Visibility = Visibility.Collapsed;
                _one.Visibility = Visibility.Visible;
                Anim.To(_one, UIElement.OpacityProperty, 0.85, Motion.Ms(300), from: 0.2);
            }

            /// <summary>Прочитано: выезжает вторая галочка, обе становятся голубыми.</summary>
            public void Read(bool animate)
            {
                if (IsRead) return;
                IsRead = true;
                Sent();
                void Paint()
                {
                    var blue = new SolidColorBrush(ReadTickColor(this));
                    blue.Freeze();
                    _one.Stroke = blue;
                    _two.Stroke = blue;
                    _one.Opacity = 1;
                }
                if (IsLoaded) Paint();
                else
                {
                    RoutedEventHandler once = null;
                    once = (s, e) => { Loaded -= once; Paint(); };
                    Loaded += once;
                }
                if (!animate || Motion.Off) { _two.Opacity = 1; return; }
                var move = new TranslateTransform(-4, 0);
                _two.RenderTransform = move;
                Anim.To(_two, UIElement.OpacityProperty, 1, Motion.Ms(260), from: 0);
                Anim.To(move, TranslateTransform.XProperty, 0, Motion.Ms(320), ease: Anim.Spring);
            }
        }

        // ================== одно сообщение в ленте ==================

        sealed class MsgView
        {
            public ChatMessage M;
            public FrameworkElement Root;      // то, что лежит в ленте (с аватаркой в группе)
            public Border Bubble;              // сам пузырь (null у карточек приглашений)
            public TextBlock Body, EditedMark;
            public WrapPanel Reacts;
            public Ticks Ticks;
            public bool Mine, InGroup;
            public List<(string emoji, string user)> Reactions = new List<(string emoji, string user)>();
            public bool Translated;            // 0.12.1: под текстом показан перевод
            public Border TranslatedBox;
            // 0.12.1: время и галочки как в Telegram — в конце последней строки, если хватает места
            public FrameworkElement Meta;
            public StackPanel Content;
            public InlineUIContainer BodySpacer;
            public Border ReactSpacer, BlockSpacer;
        }

        readonly Dictionary<long, MsgView> _views = new Dictionary<long, MsgView>();
        readonly Dictionary<long, SocialApi.SyncChange> _changeCache = new Dictionary<long, SocialApi.SyncChange>();
        readonly HashSet<long> _inflight = new HashSet<long>();   // реакция ещё летит на сервер — старые данные из синхронизации не применяем
        DateTimeOffset? _syncSince;
        DateTime _typingUntil;                                     // я печатаю (до этого времени)
        bool _syncBusy;
        Head _head;
        bool _groupOwner;
        List<Group> _chatGroups = new List<Group>();
        Profile _peer;                                             // собеседник открытого личного чата

        static readonly Regex MentionRx = new Regex(@"(?<![\w@])@[A-Za-z0-9_]{3,32}", RegexOptions.Compiled);
        static readonly Brush HitBg = FrozenBrush(Color.FromRgb(0xFF, 0xD5, 0x4F));
        static readonly Brush HitFg = FrozenBrush(Color.FromRgb(0x1A, 0x1A, 0x1A));
        static Brush FrozenBrush(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        /// <summary>Новый чат открыт — всё состояние 0.12 с нуля.</summary>
        void ResetChat12(Profile friend)
        {
            _views.Clear();
            _changeCache.Clear();
            _inflight.Clear();
            _syncSince = null;
            _typingUntil = default;
            _syncBusy = false;
            _peer = _groupOpen > 0 ? null : friend;
            _composeMode = null;
            _composeView = null;
            _searchOn = false;
            _searchQuery = null;
            _hits.Clear();
            _pinId = 0;
            _typingShown = false;
            _typingLabel = null;
            if (_head?.Sub?.Parent is Panel col)
            {
                _typingLabel = UI.Accent("", 12.5, false);
                _typingLabel.Margin = _head.Sub.Margin;
                _typingLabel.Visibility = Visibility.Collapsed;
                col.Children.Add(_typingLabel);
            }
        }

        string NameOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return "…";
            if (id == Supa.Me) return SocialApi.MyProfile?.Nickname ?? "…";
            if (_peer != null && _peer.Id == id) return _peer.Nickname;
            if (_groupPeople.TryGetValue(id, out var g)) return g.Nickname;
            if (_people.TryGetValue(id, out var p)) return p.Nickname;
            return "…";
        }

        static string Short(string s, int max)
        {
            s = (s ?? "").Replace('\n', ' ').Replace('\r', ' ').Trim();
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }

        /// <summary>Пузырь сообщения со всем, что появилось в 0.12. null — сообщение удалено у всех.</summary>
        MsgView MakeView(ChatMessage m, bool inGroup, bool pending = false)
        {
            SocialApi.SyncChange ch = null;
            if (m.Id > 0 && _changeCache.Remove(m.Id, out var cached))
            {
                ch = cached;
                if (ch.Deleted) m.Deleted = true;
                m.Body = ch.Body;
                m.Edited = ch.Edited;
            }
            if (m.Deleted) return null;
            bool mine = m.Sender == Supa.Me;
            var v = new MsgView { M = m, Mine = mine, InGroup = inGroup };
            if (ch != null) v.Reactions = ch.Reactions.ToList();
            if (m.Kind == "group_invite") { v.Root = InviteCard(m); return v; }
            if (m.Kind == "group_added") { v.Root = AddedCard(m); return v; }

            var corners = mine ? new CornerRadius(20, 20, 6, 20) : new CornerRadius(20, 20, 20, 6);
            var b = new Border
            {
                CornerRadius = corners, BorderThickness = new Thickness(1),
                Margin = new Thickness(mine ? 80 : 0, 4, mine ? 0 : 80, 4),
                HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left, MaxWidth = 460
            };
            b.SetResourceReference(Border.BackgroundProperty, mine ? "ChatMine" : "ChatOther");
            if (mine) b.BorderBrush = new SolidColorBrush(Color.FromArgb(0x48, 255, 255, 255));
            else b.SetResourceReference(Border.BorderBrushProperty, "CardRim");
            v.Bubble = b;
            string fg = mine ? "ChatMineText" : "Text";
            string sub = mine ? "ChatMineText" : "SubText";

            var sp = new StackPanel();
            if (inGroup && !mine)
            {
                var author = UI.Accent(_groupPeople.TryGetValue(m.Sender ?? "", out var who) ? who.Nickname : " ", 12, true);
                PlusLook.Nick(author, who);   // 0.12.1: у подписчиков Plus — градиентный ник
                author.Margin = new Thickness(0, 0, 0, 2);
                author.Cursor = Cursors.Hand;
                author.HorizontalAlignment = HorizontalAlignment.Left;
                string senderId = m.Sender;
                author.MouseLeftButtonUp += (s, e) => { e.Handled = true; OpenSender(senderId, null); };
                if (who == null) AwaitAuthor(senderId, p => { author.Text = p.Nickname; PlusLook.Nick(author, p); });
                sp.Children.Add(author);
            }

            // «Переслано от …»
            if (m.Forward != null)
            {
                var fw = new TextBlock { Text = string.Format(Loc.T("chats.forwarded_from"), (string)m.Forward["name"] ?? "…"), FontSize = 12, FontStyle = FontStyles.Italic, Margin = new Thickness(0, 0, 0, 4), TextTrimming = TextTrimming.CharacterEllipsis };
                if (mine) { fw.SetResourceReference(TextBlock.ForegroundProperty, "ChatMineText"); fw.Opacity = 0.8; }
                else fw.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
                sp.Children.Add(fw);
            }

            // Цитата сообщения, на которое ответили: полоска, имя, текст. Клик — к оригиналу.
            if (m.Reply != null)
            {
                long replyId = (long?)m.Reply["id"] ?? 0;
                var bar = new Border { Width = 3, CornerRadius = new CornerRadius(1.5) };
                if (mine) { bar.Background = Brushes.White; bar.Opacity = 0.85; }
                else bar.SetResourceReference(Border.BackgroundProperty, "Accent");
                var rn = new TextBlock { Text = (string)m.Reply["name"] ?? "…", FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                rn.SetResourceReference(TextBlock.ForegroundProperty, mine ? "ChatMineText" : "Accent");
                var rt = new TextBlock { Text = Short((string)m.Reply["text"], 120), FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, Opacity = 0.85 };
                rt.SetResourceReference(TextBlock.ForegroundProperty, fg);
                var col = new StackPanel { Margin = new Thickness(8, 1, 6, 2) };
                col.Children.Add(rn);
                col.Children.Add(rt);
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.Children.Add(bar);
                Grid.SetColumn(col, 1);
                g.Children.Add(col);
                var quote = new Border
                {
                    Child = g, CornerRadius = new CornerRadius(8), Padding = new Thickness(4, 4, 4, 4), Margin = new Thickness(0, 0, 0, 6),
                    Background = new SolidColorBrush(mine ? Color.FromArgb(0x2A, 255, 255, 255) : Color.FromArgb(0x16, 0x80, 0x80, 0x80)),
                    Cursor = Cursors.Hand
                };
                quote.MouseLeftButtonUp += (s, e) => { e.Handled = true; JumpTo(replyId); };
                sp.Children.Add(quote);
            }

            if (m.Kind == "preset")
            {
                var icon = new TextBlock { Text = "", FontFamily = (FontFamily)UI.Owner.FindResource("Icons"), FontSize = 16, VerticalAlignment = VerticalAlignment.Center };
                icon.SetResourceReference(TextBlock.ForegroundProperty, mine ? "ChatMineText" : "Accent");
                var name = new TextBlock { Text = m.Body, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
                name.SetResourceReference(TextBlock.ForegroundProperty, fg);
                sp.Children.Add(UI.Row(icon, Pad(name, 8)));
                var subT = new TextBlock { Text = Loc.T("chats.preset"), FontSize = 12, Opacity = mine ? 0.75 : 1, Margin = new Thickness(0, 2, 0, 0) };
                subT.SetResourceReference(TextBlock.ForegroundProperty, sub);
                sp.Children.Add(subT);
                if (!mine)
                {
                    string url = (string)m.Payload?["url"];
                    var install = UI.Primary("chats.install", null);
                    install.Margin = new Thickness(0, 10, 0, 2);
                    install.Click += async (s, e) => await InstallShared(url, install);
                    sp.Children.Add(install);
                }
            }
            else
            {
                v.Body = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14 };
                v.Body.SetResourceReference(TextBlock.ForegroundProperty, fg);
                SetBody(v, _searchOn ? _searchQuery : null);
                sp.Children.Add(v.Body);
            }

            // Реакции под текстом
            v.Reacts = new WrapPanel { Margin = new Thickness(0, 2, 0, 0), Visibility = Visibility.Collapsed };
            sp.Children.Add(v.Reacts);
            RenderReacts(v, null);

            var time = new TextBlock { Text = m.Created.ToString("HH:mm"), FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 };
            time.SetResourceReference(TextBlock.ForegroundProperty, sub);
            v.EditedMark = new TextBlock { Text = Loc.T("chats.edited"), FontSize = 10.5, FontStyle = FontStyles.Italic, Opacity = 0.65, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
            v.EditedMark.SetResourceReference(TextBlock.ForegroundProperty, sub);
            v.EditedMark.Visibility = m.Edited != null ? Visibility.Visible : Visibility.Collapsed;
            var timeRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 3, 0, 0) };
            timeRow.Children.Add(v.EditedMark);
            timeRow.Children.Add(time);
            if (mine)
            {
                v.Ticks = new Ticks(pending);
                timeRow.Children.Add(v.Ticks);
                if (!pending)
                {
                    if (m.Read) v.Ticks.Read(false);
                    else if (m.Id > 0) _unreadTicks[m.Id] = v.Ticks;
                }
            }
            // 0.12.1: время поверх нижнего правого угла, а под него в тексте (или в строке реакций) оставляется «место» —
            // хватает места в последней строке — время там же, нет — переносится на новую строку (как в Telegram)
            timeRow.Margin = new Thickness(0);
            timeRow.VerticalAlignment = VerticalAlignment.Bottom;
            timeRow.IsHitTestVisible = false;
            var content = new Grid { Margin = new Thickness(15, 10, 14, 8) };
            content.Children.Add(sp);
            content.Children.Add(timeRow);
            v.Meta = timeRow;
            v.Content = sp;
            var layers = new Grid();
            if (mine)
                layers.Children.Add(new Border
                {
                    CornerRadius = corners, IsHitTestVisible = false,
                    Background = new LinearGradientBrush(new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(0x40, 255, 255, 255), 0),
                        new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 0.6),
                        new GradientStop(Color.FromArgb(0x22, 0, 0, 0x30), 1)
                    }, new Point(0, 0), new Point(1, 1))
                });
            layers.Children.Add(content);
            b.Child = layers;
            PlaceMeta(v);

            // Двойной клик — сердечко, правый клик — меню (ответить, изменить, переслать, закрепить, копировать, удалить)
            b.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2 && !(e.OriginalSource is FrameworkElement fe && fe.TemplatedParent is Button)) { e.Handled = true; _ = ToggleReaction(v, "❤"); }
            };
            b.MouseRightButtonUp += (s, e) => { e.Handled = true; ShowMsgMenu(v); };

            if (m.Id > 0 && !pending) _views[m.Id] = v;

            if (!inGroup || mine) { v.Root = b; return v; }

            var avHost = new Border { Width = 30, Height = 30, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 8, 4), Cursor = Cursors.Hand };
            string sid = m.Sender;
            void SetAvatar(Profile p) => avHost.Child = UI.Avatar(p, 30);
            if (_groupPeople.TryGetValue(sid ?? "", out var known)) SetAvatar(known);
            else { SetAvatar(new Profile { Nickname = " " }); AwaitAuthor(sid, SetAvatar); }
            avHost.MouseLeftButtonUp += (s, e) => { e.Handled = true; OpenSender(sid, avHost); };
            b.Margin = new Thickness(0, 3, 80, 3);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            row.Children.Add(avHost);
            row.Children.Add(b);
            v.Root = row;
            return v;
        }

        /// <summary>Текст сообщения: @упоминания подсвечены, найденное поиском — жёлтым.</summary>
        void SetBody(MsgView v, string query)
        {
            var t = v.Body;
            if (t == null) return;
            string text = v.M.Body ?? "";
            t.Inlines.Clear();
            if (text.Length == 0) return;
            var mention = new bool[text.Length];
            var hit = new bool[text.Length];
            foreach (Match mm in MentionRx.Matches(text))
                for (int i = mm.Index; i < mm.Index + mm.Length; i++) mention[i] = true;
            if (!string.IsNullOrEmpty(query))
            {
                int at = 0;
                while ((at = text.IndexOf(query, at, StringComparison.OrdinalIgnoreCase)) >= 0)
                {
                    for (int i = at; i < at + query.Length; i++) hit[i] = true;
                    at += Math.Max(1, query.Length);
                }
            }
            string myHandle = SocialApi.MyProfile?.Handle;
            int start = 0;
            for (int i = 1; i <= text.Length; i++)
            {
                if (i < text.Length && mention[i] == mention[start] && hit[i] == hit[start]) continue;
                string piece = text.Substring(start, i - start);
                var run = new Run(piece);
                if (mention[start])
                {
                    run.FontWeight = FontWeights.SemiBold;
                    if (!v.Mine) run.SetResourceReference(TextElement.ForegroundProperty, "Accent");
                    else run.TextDecorations = TextDecorations.Underline;
                    if (!string.IsNullOrEmpty(myHandle) && piece.TrimStart('@').Equals(myHandle, StringComparison.OrdinalIgnoreCase))
                        run.Background = new SolidColorBrush(Color.FromArgb(0x33, 0x4A, 0x97, 0xFF));
                }
                if (hit[start]) { run.Background = HitBg; run.Foreground = HitFg; }
                t.Inlines.Add(run);
                start = i;
            }
            PlaceMeta(v);
        }

        /// <summary>
        /// 0.12.1: «место» под время и галочки. Есть реакции — в конце строки реакций; есть текст — в конце текста
        /// (невидимый блок шириной со строку времени: влезает — время в той же строке, нет — переносится вниз);
        /// иначе (перевод, карточки) — отдельной строкой снизу.
        /// </summary>
        void PlaceMeta(MsgView v)
        {
            if (v?.Meta == null || v.Content == null) return;
            v.Meta.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            // До появления на экране галочки и шрифт окна ещё не применены — ширину берём с запасом,
            // а после раскладки (SizeChanged) подгоняем «место» точно под настоящую ширину строки времени
            double real = v.Meta.ActualWidth > 0 ? v.Meta.ActualWidth : v.Meta.DesiredSize.Width;
            double w = Math.Ceiling(Math.Max(real, v.M.Sender == Supa.Me ? 62 : 40)) + 8, h = Math.Ceiling(Math.Max(v.Meta.DesiredSize.Height, 14));
            if (v.Meta.Tag == null)
            {
                v.Meta.Tag = "meta";
                v.Meta.SizeChanged += (s, e) =>
                {
                    if (!e.WidthChanged) return;
                    double nw = Math.Ceiling(e.NewSize.Width) + 8;
                    if (v.ReactSpacer != null && Math.Abs(v.ReactSpacer.Width - nw) > 0.5) v.ReactSpacer.Width = nw;
                    if (v.BlockSpacer != null) v.BlockSpacer.Width = nw;
                };
            }
            if (v.ReactSpacer != null) v.Reacts?.Children.Remove(v.ReactSpacer);
            if (v.BlockSpacer != null) v.Content.Children.Remove(v.BlockSpacer);
            v.BodySpacer = null; v.ReactSpacer = null; v.BlockSpacer = null;
            if (v.Reacts != null && v.Reacts.Visibility == Visibility.Visible && v.Reacts.Children.Count > 0)
            {
                v.ReactSpacer = new Border { Width = w, Height = 22, Margin = new Thickness(0, 6, 0, 0), IsHitTestVisible = false };
                v.Reacts.Children.Add(v.ReactSpacer);
                v.Meta.Margin = new Thickness(0, 0, 0, 4);
            }
            else if (v.Body != null && v.Body.Inlines.Count > 0 && !v.Translated)
            {
                // Текст: где кончается последняя строка, узнаём после раскладки (FitMeta)
                v.Meta.Margin = new Thickness(0, 0, 0, 1);
                if (v.Body.Tag == null)
                {
                    v.Body.Tag = "fit";
                    v.Body.SizeChanged += (s, e) => FitMeta(v);
                    v.Body.Loaded += (s, e) => FitMeta(v);
                    v.Meta.SizeChanged += (s, e) => FitMeta(v);
                }
                v.Body.Dispatcher.BeginInvoke(new Action(() => FitMeta(v)), DispatcherPriority.Loaded);
                return;
            }
            else
            {
                v.BlockSpacer = new Border { Height = h + 4, Width = w, HorizontalAlignment = HorizontalAlignment.Right, IsHitTestVisible = false };
                v.Content.Children.Add(v.BlockSpacer);
                v.Meta.Margin = new Thickness(0);
            }
            if (v.Body != null) { v.Body.MinWidth = 0; v.Body.Margin = new Thickness(0); }
        }

        /// <summary>
        /// Время в конце последней строки текста: хватает места справа — пузырь чуть шире и время в той же строке,
        /// не хватает — под текстом появляется строка для времени (как в Telegram).
        /// </summary>
        double AvailText(MsgView v)
        {
            var b = v.Bubble;
            if (b == null) return 0;
            double slot = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot(b).Width - b.Margin.Left - b.Margin.Right;
            if (slot <= 0 || double.IsNaN(slot)) return 0;
            double max = double.IsInfinity(b.MaxWidth) ? slot : Math.Min(slot, b.MaxWidth);
            return max - 29 - b.BorderThickness.Left - b.BorderThickness.Right;
        }

        /// <summary>Лента стала уже/шире — заново решаем, где время (иначе текст мог бы вылезти за пузырь).</summary>
        void RefitAll()
        {
            foreach (var v in _views.Values) FitMeta(v);
        }

        void FitMeta(MsgView v)
        {
            var t = v.Body;
            if (t == null || v.Meta == null || !t.IsLoaded) return;
            if (v.ReactSpacer != null || v.BlockSpacer != null || v.Translated) return;   // время в строке реакций или отдельной строкой
            // + запас: галочки рисуются чуть шире своей разметки, и между текстом и временем нужен воздух (как в Telegram)
            double mw = (v.Meta.ActualWidth > 0 ? v.Meta.ActualWidth : v.Meta.DesiredSize.Width) + (v.Mine ? 18 : 12);
            double mh = Math.Max(14, v.Meta.ActualHeight > 0 ? v.Meta.ActualHeight : v.Meta.DesiredSize.Height);
            Rect r;
            try { r = t.ContentEnd.GetCharacterRect(LogicalDirection.Backward); } catch { return; }
            if (r.IsEmpty || double.IsInfinity(r.Right)) return;
            // Сколько места реально есть у текста: ширина, которую ленте даёт пузырю (узкое окно — меньше 460), минус отступы
            double maxW = AvailText(v);
            if (maxW <= 0) return;
            bool sameLine = r.Right + mw <= maxW;
            double needMin = sameLine ? Math.Ceiling(r.Right + mw) : 0;
            var margin = sameLine ? new Thickness(0) : new Thickness(0, 0, 0, mh + 2);
            if (Math.Abs(t.MinWidth - needMin) > 0.5) t.MinWidth = needMin;
            if (t.Margin != margin) t.Margin = margin;
        }

        // ================== реакции ==================

        void RenderReacts(MsgView v, string burstEmoji)
        {
            if (v.Reacts == null) return;
            v.Reacts.Children.Clear();
            FrameworkElement burst = null;
            foreach (var g in v.Reactions.GroupBy(r => r.emoji))
            {
                string emoji = g.Key;
                bool minein = g.Any(r => r.user == Supa.Me);
                // 0.12.1: реакции Plus — глянцевые картинки в стиле Apple, как сердечко
                FrameworkElement icon = emoji == "❤" ? new Heart.Icon(14, true)
                    : AppleIcons.View(AppleIcons.Reaction(emoji), 15) ?? new TextBlock { Text = emoji, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
                var count = new TextBlock { Text = g.Count().ToString(), FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                count.SetResourceReference(TextBlock.ForegroundProperty, v.Mine ? "ChatMineText" : "Text");
                var chip = new Border
                {
                    CornerRadius = new CornerRadius(11), Padding = new Thickness(7, 3, 9, 3), Margin = new Thickness(0, 6, 6, 0),
                    BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
                    Child = UI.Row(icon, count),
                    ToolTip = string.Join(", ", g.Select(r => NameOf(r.user)))
                };
                if (v.Mine)
                {
                    chip.Background = new SolidColorBrush(Color.FromArgb(minein ? (byte)0x55 : (byte)0x2A, 255, 255, 255));
                    chip.BorderBrush = new SolidColorBrush(Color.FromArgb(minein ? (byte)0x99 : (byte)0x30, 255, 255, 255));
                }
                else
                {
                    chip.SetResourceReference(Border.BackgroundProperty, "HoverBg");
                    if (minein) chip.SetResourceReference(Border.BorderBrushProperty, "Accent");
                    else chip.SetResourceReference(Border.BorderBrushProperty, "CardRim");
                }
                chip.MouseLeftButtonDown += (s, e) => e.Handled = true;
                chip.MouseLeftButtonUp += (s, e) => { e.Handled = true; _ = ToggleReaction(v, emoji); };
                v.Reacts.Children.Add(chip);
                if (emoji == burstEmoji) burst = icon;
            }
            v.Reacts.Visibility = v.Reacts.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            PlaceMeta(v);
            if (burst != null)
            {
                var icon = burst;
                if (icon is Heart.Icon) icon.Dispatcher.BeginInvoke(new Action(() => Heart.Burst(icon)), DispatcherPriority.Loaded);
                else icon.Dispatcher.BeginInvoke(new Action(() => Motion.Pop(icon, 1.6)), DispatcherPriority.Loaded);
            }
        }

        async Task ToggleReaction(MsgView v, string emoji)
        {
            if (v.M.Id <= 0 || v.Bubble == null) return;
            long id = v.M.Id;
            bool on = !v.Reactions.Any(r => r.user == Supa.Me && r.emoji == emoji);
            if (on && emoji != "❤" && !Plus.IsActive) { _toast(Loc.T("react.plus")); return; }   // 0.12.1: кроме сердечка — только Plus
            var before = v.Reactions.ToList();
            if (on) v.Reactions.Add((emoji, Supa.Me)); else v.Reactions.RemoveAll(r => r.user == Supa.Me && r.emoji == emoji);
            RenderReacts(v, on ? emoji : null);
            if (!on) Motion.Pop(v.Bubble, 0.97);
            var rewind = _syncSince;
            long group = _groupOpen;
            _inflight.Add(id);
            string err = await SocialApi.ToggleReaction(group, id, on, emoji);
            _inflight.Remove(id);
            if (err != null)
            {
                v.Reactions = before;
                RenderReacts(v, null);
                _toast(err);
                return;
            }
            // Пока реакция летела, синхронизация могла уйти вперёд — перечитаем изменения с момента нажатия
            if (rewind == null || _syncSince == null || rewind < _syncSince) _syncSince = rewind;
        }

        // ================== меню сообщения ==================

        bool CanPin => _groupOpen == 0 || _groupOwner || IsStaff || SocialApi.MyProfile?.IsAdmin == true;
        bool CanModerate => _groupOpen > 0 && (_groupOwner || IsStaff || SocialApi.MyProfile?.IsAdmin == true);

        void ShowMsgMenu(MsgView v)
        {
            if (v.Bubble == null || v.M.Id <= 0) return;
            var m = v.M;
            bool liked = v.Reactions.Any(r => r.user == Supa.Me && r.emoji == "❤");
            var items = new List<(string key, string glyph, Action act)>();
            if (_inputBox != null) items.Add(("chats.reply", "\uE97A", () => OpenCompose("reply", v)));
            items.Add((liked ? "chats.unlike" : "chats.like", liked ? "\uEB52" : "\uEB51", () => _ = ToggleReaction(v, "❤")));
            if (v.Mine && m.Kind == "text" && _inputBox != null && DateTime.Now - m.Created < TimeSpan.FromHours(48))
                items.Add(("chats.edit", "\uE70F", () => OpenCompose("edit", v)));
            if (m.Kind == "text") items.Add(("chats.forward", "\uE72A", () => ShowForward(v)));
            if (CanPin) items.Add((_pinId == m.Id ? "chats.unpin" : "chats.pin", _pinId == m.Id ? "\uE77A" : "\uE718", () => _ = SetPin(v.M.Id, _pinId != v.M.Id, v)));
            if (m.Kind == "text") items.Add(("chats.copy", "\uE8C8", () =>
            {
                try { Clipboard.SetText(m.Body ?? ""); _toast(Loc.T("chats.copied")); } catch (Exception e) { Settings.Log(e); }
            }));
            if (m.Kind == "text") items.Add((v.Translated ? "translate.hide" : "translate.do", "\uE8C1", () => _ = Translate(v)));   // 0.12.1: перевод (Plus + Muzule)
            if (v.Mine || CanModerate) items.Add(("chats.delete", "\uE74D", () => AskDelete(v)));
            ShowMenuAtMouse(v.Bubble, close => ReactBar(v, close), items.ToArray());
        }

        void AskDelete(MsgView v)
        {
            if (_chatRoot == null) return;
            BuildUi.Confirm(_chatRoot, Loc.T("chats.delete_q"), Loc.T("chats.delete_d"), "chats.delete", async () =>
            {
                string err = await SocialApi.DeleteMessage(_groupOpen, v.M.Id);
                if (err != null) { _toast(err); return; }
                RemoveView(v);
            });
        }

        /// <summary>Сообщение удалили: плавно схлопывается и исчезает из ленты.</summary>
        void RemoveView(MsgView v)
        {
            _views.Remove(v.M.Id);
            _unreadTicks.Remove(v.M.Id);
            if (_pinId == v.M.Id) ApplyPin(0, null);
            if (_composeView == v) CloseCompose();
            if (_hits.Remove(v)) UpdateSearchCounter();
            var root = v.Root;
            if (root?.Parent is not Panel feed) return;
            if (Motion.Off || !root.IsLoaded) { feed.Children.Remove(root); return; }
            double h = root.ActualHeight;
            root.IsHitTestVisible = false;
            Anim.To(root, UIElement.OpacityProperty, 0, Motion.Ms(200));
            Anim.To(root, FrameworkElement.HeightProperty, 0, Motion.Ms(280), from: h, delayMs: Motion.Ms(120), done: () => feed.Children.Remove(root));
        }

        // ================== ответ / правка (полоса над полем ввода) ==================

        string _composeMode;                 // null, "reply" или "edit"
        MsgView _composeView;
        Border _composeBar;
        TextBlock _composeIcon, _composeTitle, _composeText;

        FrameworkElement BuildComposeBar()
        {
            _composeIcon = UI.Icon("\uE97A", 15, accent: true);
            _composeIcon.VerticalAlignment = VerticalAlignment.Center;
            _composeTitle = UI.Accent("", 12.5, true);
            _composeTitle.TextTrimming = TextTrimming.CharacterEllipsis;
            _composeText = UI.T("", 12.5, sub: true);
            _composeText.TextTrimming = TextTrimming.CharacterEllipsis;
            var col = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            col.Children.Add(_composeTitle);
            col.Children.Add(_composeText);
            var bar = new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(10, 0, 0, 0) };
            bar.SetResourceReference(Border.BackgroundProperty, "Accent");
            var close = RoundIcon("\uE711", 30, () => CloseCompose(), iconSize: 11);
            close.ToolTip = Loc.T("chats.cancel");
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(_composeIcon);
            Grid.SetColumn(bar, 1);
            g.Children.Add(bar);
            Grid.SetColumn(col, 2);
            g.Children.Add(col);
            Grid.SetColumn(close, 3);
            g.Children.Add(close);
            _composeBar = new Border
            {
                Child = g, CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 7, 8, 7), Margin = new Thickness(14, 8, 14, 0),
                BorderThickness = new Thickness(1), Visibility = Visibility.Collapsed, Cursor = Cursors.Hand,
                RenderTransform = new TranslateTransform()
            };
            _composeBar.SetResourceReference(Border.BackgroundProperty, "CardBg");
            _composeBar.SetResourceReference(Border.BorderBrushProperty, "CardRim");
            _composeBar.MouseLeftButtonUp += (s, e) => { if (_composeView != null) JumpTo(_composeView.M.Id); };
            return _composeBar;
        }

        void OpenCompose(string mode, MsgView v)
        {
            if (_composeBar == null || _inputBox == null || v == null) return;
            bool wasEdit = _composeMode == "edit";
            _composeMode = mode;
            _composeView = v;
            bool edit = mode == "edit";
            _composeIcon.Text = edit ? "\uE70F" : "\uE97A";
            _composeTitle.Text = edit ? Loc.T("chats.editing") : string.Format(Loc.T("chats.reply_to"), NameOf(v.M.Sender));
            _composeText.Text = Short(v.M.Body, 160);
            if (edit) { _inputBox.Text = v.M.Body ?? ""; }
            else if (wasEdit) _inputBox.Text = "";
            if (_composeBar.Visibility != Visibility.Visible)
            {
                _composeBar.Visibility = Visibility.Visible;
                Anim.To(_composeBar, UIElement.OpacityProperty, 1, Motion.Ms(200), from: 0);
                Anim.To(_composeBar.RenderTransform, TranslateTransform.YProperty, 0, Motion.Ms(320), from: 14, ease: Anim.Spring);
            }
            else Anim.To(_composeBar, UIElement.OpacityProperty, 1, Motion.Ms(300), from: 0.5);
            _inputBox.Focus();
            Keyboard.Focus(_inputBox);
            _inputBox.CaretIndex = _inputBox.Text.Length;
        }

        void CloseCompose()
        {
            bool wasEdit = _composeMode == "edit";
            _composeMode = null;
            _composeView = null;
            if (wasEdit && _inputBox != null) _inputBox.Text = "";
            if (_composeBar == null || _composeBar.Visibility != Visibility.Visible) return;
            var bar = _composeBar;
            Anim.To(bar, UIElement.OpacityProperty, 0, Motion.Ms(160), done: () => { if (_composeMode == null) bar.Visibility = Visibility.Collapsed; });
        }

        /// <summary>Стрелка вверх в пустом поле — изменить своё последнее сообщение (как в Telegram).</summary>
        void ComposeKeys(TextBox box, KeyEventArgs e)
        {
            if (e.Key != Key.Up || box.Text.Length > 0 || Keyboard.Modifiers != ModifierKeys.None) return;
            var last = _views.Values.Where(x => x.Mine && x.M.Kind == "text" && DateTime.Now - x.M.Created < TimeSpan.FromHours(48))
                                    .OrderByDescending(x => x.M.Id).FirstOrDefault();
            if (last == null) return;
            e.Handled = true;
            OpenCompose("edit", last);
        }

        JsonObject ReplyPayload(MsgView v)
        {
            if (v == null || v.M.Id <= 0) return null;
            return new JsonObject
            {
                ["reply"] = new JsonObject { ["id"] = v.M.Id, ["name"] = NameOf(v.M.Sender), ["text"] = Short(v.M.Body, 120) }
            };
        }

        async Task DoEdit(MsgView v, string text)
        {
            if (text == v.M.Body) return;
            string old = v.M.Body;
            var oldEdited = v.M.Edited;
            v.M.Body = text;
            v.M.Edited = DateTime.Now;
            SetBody(v, _searchOn ? _searchQuery : null);
            v.EditedMark.Visibility = Visibility.Visible;
            PlaceMeta(v);
            if (v.Bubble != null) Motion.Pop(v.Bubble, 1.03);
            string err = await SocialApi.EditMessage(_groupOpen, v.M.Id, text);
            if (err == null) return;
            v.M.Body = old;
            v.M.Edited = oldEdited;
            SetBody(v, _searchOn ? _searchQuery : null);
            v.EditedMark.Visibility = oldEdited != null ? Visibility.Visible : Visibility.Collapsed;
            PlaceMeta(v);
            _toast(err);
        }

        // ================== переход к сообщению ==================

        void JumpTo(long id)
        {
            if (!_views.TryGetValue(id, out var v) || v.Root == null || !v.Root.IsLoaded) { _toast(Loc.T("chats.not_loaded")); return; }
            var sv = _messagesScroll;
            try
            {
                double y = v.Root.TranslatePoint(new Point(0, 0), _messages).Y + _messages.Margin.Top;
                sv.ScrollToVerticalOffset(Math.Max(0, y - (sv.ViewportHeight - v.Root.ActualHeight) / 2));
            }
            catch { v.Root.BringIntoView(); }
            var target = v.Bubble ?? v.Root;
            Anim.To(target, UIElement.OpacityProperty, 1, Motion.Ms(700), from: 0.35, delayMs: Motion.Ms(120));
            Motion.Pop(target, 1.04);
        }

        // ================== 0.12.1: реакции (полоса над меню) ==================

        /// <summary>
        /// Полоса реакций в стиле Apple над меню сообщения: ❤ — всем, остальные — с Mizu Plus.
        /// Наведение — значок пружинисто увеличивается, своя реакция подсвечена.
        /// </summary>
        FrameworkElement ReactBar(MsgView v, Action close)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var e in AppleIcons.Reactions)
            {
                string emoji = e;
                bool mine = v.Reactions.Any(r => r.user == Supa.Me && r.emoji == emoji);
                bool locked = emoji != "❤" && !Plus.IsActive;
                var img = AppleIcons.View(AppleIcons.Reaction(emoji), 24);
                img.RenderTransformOrigin = new Point(0.5, 0.5);
                var sc = new ScaleTransform(1, 1);
                img.RenderTransform = sc;
                var cell = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Child = img, Cursor = Cursors.Hand, Opacity = locked ? 0.5 : 1 };
                if (mine) cell.Background = new SolidColorBrush(Color.FromArgb(0x40, UI.PlusMid.R, UI.PlusMid.G, UI.PlusMid.B));
                else cell.Background = Brushes.Transparent;
                cell.ToolTip = locked ? Loc.T("react.plus") : null;
                cell.MouseEnter += (s, a) => { Anim.To(sc, ScaleTransform.ScaleXProperty, 1.28, Motion.Ms(260), ease: Anim.Spring); Anim.To(sc, ScaleTransform.ScaleYProperty, 1.28, Motion.Ms(260), ease: Anim.Spring); };
                cell.MouseLeave += (s, a) => { Anim.To(sc, ScaleTransform.ScaleXProperty, 1, Motion.Ms(220)); Anim.To(sc, ScaleTransform.ScaleYProperty, 1, Motion.Ms(220)); };
                cell.MouseLeftButtonUp += (s, a) => { close(); _ = ToggleReaction(v, emoji); };
                row.Children.Add(cell);
            }
            var capsule = new Border { CornerRadius = new CornerRadius(22), Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 0, 0, 6), Child = row, BorderThickness = new Thickness(1) };
            capsule.SetResourceReference(Border.BackgroundProperty, "HoverBg");
            capsule.SetResourceReference(Border.BorderBrushProperty, "CardRim");
            return capsule;
        }

        // ================== 0.12.1: перевод сообщения (Mizu Plus + ключ Claude из Muzule) ==================

        async Task Translate(MsgView v)
        {
            if (v.Translated)
            {
                var box = v.TranslatedBox;
                v.Translated = false;
                v.TranslatedBox = null;
                if (box?.Parent is Panel old) Anim.To(box, UIElement.OpacityProperty, 0, Motion.Ms(160), done: () => { old.Children.Remove(box); PlaceMeta(v); });
                return;
            }
            if (!Plus.IsActive) { _toast(Loc.T("err.plus_only")); return; }
            if (!MuzuleStore.HasKey) { _toast(Loc.T("translate.need_key")); return; }
            if (v.Body?.Parent is not Panel panel || string.IsNullOrWhiteSpace(v.M.Body)) return;

            var t = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Text = Loc.T("translate.wait"), Opacity = 0 };
            t.SetResourceReference(TextBlock.ForegroundProperty, v.Mine ? "ChatMineText" : "Text");
            var line = new Border { BorderThickness = new Thickness(2, 0, 0, 0), Padding = new Thickness(8, 0, 0, 0), Margin = new Thickness(0, 6, 0, 0) };
            line.SetResourceReference(Border.BorderBrushProperty, "Accent");
            var col = new StackPanel();
            var head = UI.T(Loc.T("translate.title"), 11, true);
            head.SetResourceReference(TextBlock.ForegroundProperty, v.Mine ? "ChatMineText" : "SubText");
            head.Opacity = 0.8;
            col.Children.Add(head);
            t.Margin = new Thickness(0, 2, 0, 0);
            col.Children.Add(t);
            line.Child = col;
            panel.Children.Insert(panel.Children.IndexOf(v.Body) + 1, line);
            v.Translated = true;
            v.TranslatedBox = line;
            PlaceMeta(v);
            Anim.To(t, UIElement.OpacityProperty, 1, Motion.Ms(200));

            string lang;
            try { lang = System.Globalization.CultureInfo.GetCultureInfo(Loc.Code).EnglishName; } catch { lang = "English"; }
            var body = new JsonObject
            {
                ["model"] = "claude-haiku-5-5",
                ["max_tokens"] = 1024,
                ["system"] = $"You translate chat messages. Translate the user's message into {lang}. If it is already in {lang}, translate it into English. Keep emoji, names and the tone. Reply with the translation only, no quotes and no notes.",
                ["messages"] = new JsonArray { new JsonObject { ["role"] = "user", ["content"] = v.M.Body } }
            };
            var sb = new System.Text.StringBuilder();
            var turn = await ClaudeApi.StreamAsync(MuzuleStore.Key, body,
                txt => t.Dispatcher.BeginInvoke(new Action(() => { lock (sb) sb.Append(txt); t.Text = sb.ToString(); })), _ => { }, System.Threading.CancellationToken.None);
            if (turn.Error != null) t.Text = Loc.T(turn.Error);
            else if (sb.Length == 0) t.Text = Loc.T("translate.empty");
        }

        // ================== пересылка ==================

        // 0.12.1: окно пересылки по центру области «список чатов + переписка» (а не внутри узкой переписки),
        // само подстраивается под размер окна, есть крестик, поиск и выбор нескольких чатов галочками.
        // Открывается и закрывается плавно. Esc и клик по затемнению тоже закрывают.

        sealed class FwdTarget
        {
            public Profile Look;
            public string Sub, Find;
            public Func<JsonObject, Task<string>> Send;
            public bool Here;
            public Button Row;
            public Border Check;
            public TextBlock Tick;
            public bool On;
        }

        void ShowForward(MsgView v)
        {
            Grid host = _chatsGrid != null && _chatsGrid.IsLoaded ? _chatsGrid : _chatRoot;
            if (host == null) return;
            var m = v.M;
            string fwdName = (string)m.Forward?["name"] ?? NameOf(m.Sender);
            string fwdId = (string)m.Forward?["id"] ?? m.Sender;
            string body = m.Body;
            Action close = null;

            // ----- кому можно переслать: друзья и группы -----
            var targets = new List<FwdTarget>();
            var friendIds = _friendIds ?? new HashSet<string>();
            foreach (var f in _people.Values.Where(p => friendIds.Contains(p.Id)).OrderBy(p => p.Nickname))
            {
                var friend = f;
                targets.Add(new FwdTarget
                {
                    Look = friend, Sub = string.IsNullOrEmpty(friend.Handle) ? "" : "@" + friend.Handle,
                    Find = ((friend.Nickname ?? "") + " " + (friend.Handle ?? "")).ToLowerInvariant(),
                    Send = pl => SocialApi.SendText(friend.Id, body, pl), Here = _groupOpen == 0 && _chatWith == friend.Id
                });
            }
            foreach (var g in _chatGroups ?? new List<Group>())
            {
                var grp = g;
                var look = grp.Look();
                targets.Add(new FwdTarget
                {
                    Look = look, Sub = Loc.T("groups.subtitle"),
                    Find = ((look.Nickname ?? "") + " " + (look.Handle ?? "")).ToLowerInvariant(),
                    Send = pl => SocialApi.SendGroupText(grp.Id, body, pl), Here = _groupOpen == grp.Id
                });
            }

            // ----- шапка: заголовок + крестик -----
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var title = UI.T(Loc.T("chats.forward_to"), 19, true);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.VerticalAlignment = VerticalAlignment.Center;
            title.Margin = new Thickness(4, 0, 10, 0);
            head.Children.Add(title);
            var closeBtn = RoundIcon("", 36, () => close?.Invoke(), iconSize: 12);
            closeBtn.ToolTip = Loc.T("chats.forward_close");
            Grid.SetColumn(closeBtn, 1);
            head.Children.Add(closeBtn);
            DockPanel.SetDock(head, Dock.Top);

            // ----- поиск -----
            var search = new TextBox { Style = (Style)UI.Owner.FindResource("PillField"), MaxLength = 40, Padding = new Thickness(46, 0, 16, 0), Margin = new Thickness(0, 14, 0, 10) };
            search.SetResourceReference(FrameworkElement.TagProperty, "chats.forward_search");
            var searchIcon = UI.Icon("", 16);
            searchIcon.SetResourceReference(TextBlock.ForegroundProperty, "SubText");
            searchIcon.HorizontalAlignment = HorizontalAlignment.Left;
            searchIcon.Margin = new Thickness(18, 14, 0, 10);
            searchIcon.IsHitTestVisible = false;
            var searchBox = new Grid();
            searchBox.Children.Add(search);
            searchBox.Children.Add(searchIcon);
            DockPanel.SetDock(searchBox, Dock.Top);
            if (targets.Count == 0) searchBox.Visibility = Visibility.Collapsed;

            // ----- кнопка «Переслать · N» внизу (появляется, когда что-то выбрано) -----
            var sendText = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis };
            var sendRow = new StackPanel { Orientation = Orientation.Horizontal };
            sendRow.Children.Add(new TextBlock { Text = "", FontFamily = (FontFamily)UI.Owner.FindResource("Icons"), FontSize = 15, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 10, 0) });
            sendRow.Children.Add(sendText);
            var sendBtn = new Button { Style = (Style)UI.Owner.FindResource("PrimaryButton"), Height = 44, Content = sendRow, HorizontalAlignment = HorizontalAlignment.Stretch };
            var sendHost = new Border
            {
                Child = sendBtn, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed, Opacity = 0,
                RenderTransform = new TranslateTransform()
            };
            DockPanel.SetDock(sendHost, Dock.Bottom);

            // ----- список -----
            var list = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            var none = UI.T(Loc.T(targets.Count == 0 ? "chats.forward_empty" : "chats.search_none"), 13, sub: true, wrap: true);
            none.Margin = new Thickness(4, 8, 4, 8);
            none.Visibility = targets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            list.Children.Add(none);

            void UpdateSend()
            {
                int n = targets.Count(t => t.On);
                if (n > 0) sendText.Text = n == 1 ? Loc.T("chats.forward") : Loc.T("chats.forward") + " · " + n;
                bool show = n > 0;
                bool shown = sendHost.Visibility == Visibility.Visible && sendHost.IsHitTestVisible;
                if (show == shown) return;
                var tt = (TranslateTransform)sendHost.RenderTransform;
                if (show)
                {
                    sendHost.Visibility = Visibility.Visible;
                    sendHost.IsHitTestVisible = true;
                    Anim.To(sendHost, UIElement.OpacityProperty, 1, Motion.Ms(200));
                    Anim.To(tt, TranslateTransform.YProperty, 0, Motion.Ms(340), from: 12, ease: Anim.Spring);
                }
                else
                {
                    sendHost.IsHitTestVisible = false;
                    Anim.To(tt, TranslateTransform.YProperty, 10, Motion.Ms(180));
                    Anim.To(sendHost, UIElement.OpacityProperty, 0, Motion.Ms(160), done: () =>
                    {
                        if (!sendHost.IsHitTestVisible) sendHost.Visibility = Visibility.Collapsed;
                    });
                }
            }

            void SetOn(FwdTarget t, bool on)
            {
                t.On = on;
                if (on) t.Check.SetResourceReference(Border.BackgroundProperty, "Accent");
                else t.Check.Background = Brushes.Transparent;
                t.Check.BorderThickness = new Thickness(on ? 0 : 1.5);
                Anim.To(t.Tick, UIElement.OpacityProperty, on ? 1 : 0, Motion.Ms(on ? 160 : 120));
                Motion.Pop(t.Check, on ? 1.18 : 0.9);
                UpdateSend();
            }

            foreach (var t in targets)
            {
                var tgt = t;
                tgt.Tick = new TextBlock
                {
                    Text = "", FontFamily = (FontFamily)UI.Owner.FindResource("Icons"), FontSize = 12, Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0
                };
                tgt.Check = new Border
                {
                    Width = 24, Height = 24, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1.5), Background = Brushes.Transparent,
                    Child = tgt.Tick, Margin = new Thickness(8, 0, 2, 0), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1)
                };
                tgt.Check.SetResourceReference(Border.BorderBrushProperty, "SubText");
                tgt.Row = UI.UserRow(tgt.Look, () => SetOn(tgt, !tgt.On), tgt.Sub, tgt.Check);
                list.Children.Add(tgt.Row);
            }

            search.TextChanged += (s, e) =>
            {
                string q = (search.Text ?? "").Trim().TrimStart('@').ToLowerInvariant();
                int shown = 0;
                foreach (var t in targets)
                {
                    bool vis = q.Length == 0 || t.On || t.Find.Contains(q);
                    t.Row.Visibility = vis ? Visibility.Visible : Visibility.Collapsed;
                    if (vis) shown++;
                }
                if (targets.Count > 0) none.Visibility = shown == 0 ? Visibility.Visible : Visibility.Collapsed;
            };

            var scroll = UI.Scroll(list);
            var dock = new DockPanel { LastChildFill = true };
            dock.Children.Add(head);
            dock.Children.Add(searchBox);
            dock.Children.Add(sendHost);
            dock.Children.Add(scroll);

            // ----- карточка и затемнение -----
            var layer = new Grid { Focusable = true, FocusVisualStyle = null };
            if (host == _chatsGrid) { Grid.SetColumn(layer, 0); Grid.SetColumnSpan(layer, 2); }
            else { Grid.SetRowSpan(layer, 99); Grid.SetColumnSpan(layer, 99); }
            Panel.SetZIndex(layer, 100);
            var dim = new Border { Background = new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0)), CornerRadius = new CornerRadius(24), Opacity = 0 };
            layer.Children.Add(dim);

            bool light = Themes.Current == "light";
            var shade = new Border { CornerRadius = new CornerRadius(22), Background = new SolidColorBrush(light ? Color.FromArgb(0xF5, 255, 255, 255) : Color.FromArgb(0xC8, 0x0C, 0x10, 0x1A)) };
            var inner = new Border { CornerRadius = new CornerRadius(22), Padding = new Thickness(18, 16, 14, 16), Child = dock };
            inner.SetResourceReference(Border.BackgroundProperty, "CardBg");
            var cardGrid = new Grid();
            cardGrid.Children.Add(shade);
            cardGrid.Children.Add(inner);
            var scale = new ScaleTransform(0.92, 0.92);
            var shift = new TranslateTransform(0, 16);
            var tg = new TransformGroup();
            tg.Children.Add(scale);
            tg.Children.Add(shift);
            var card = new Border
            {
                CornerRadius = new CornerRadius(22), BorderThickness = new Thickness(1), Child = cardGrid, Opacity = 0,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = tg, Width = 440
            };
            card.SetResourceReference(Border.BackgroundProperty, "WinBg");
            card.SetResourceReference(Border.BorderBrushProperty, "CardRim");
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 36, ShadowDepth = 8, Opacity = 0.45, Color = Colors.Black };
            card.MouseLeftButtonUp += (s, e) => e.Handled = true;
            layer.Children.Add(card);

            // Под размер области: не шире 440 и не выше 620, но всегда с отступами от краёв — ничего не обрезается
            void Fit(Size sz)
            {
                if (sz.Width <= 0 || sz.Height <= 0) return;
                card.Width = Math.Max(220, Math.Min(440, sz.Width - 32));
                card.MaxHeight = Math.Max(220, Math.Min(620, sz.Height - 40));
            }
            layer.SizeChanged += (s, e) => Fit(e.NewSize);
            host.Children.Add(layer);

            Anim.To(dim, UIElement.OpacityProperty, 1, Motion.Ms(220));
            Anim.To(card, UIElement.OpacityProperty, 1, Motion.Ms(220));
            Anim.To(scale, ScaleTransform.ScaleXProperty, 1, Motion.Ms(420), ease: Anim.Spring);
            Anim.To(scale, ScaleTransform.ScaleYProperty, 1, Motion.Ms(420), ease: Anim.Spring);
            Anim.To(shift, TranslateTransform.YProperty, 0, Motion.Ms(420), ease: Anim.Spring);

            bool isClosed = false;
            close = () =>
            {
                if (isClosed) return;
                isClosed = true;
                layer.IsHitTestVisible = false;
                Anim.To(dim, UIElement.OpacityProperty, 0, Motion.Ms(240));
                Anim.To(scale, ScaleTransform.ScaleXProperty, 0.94, Motion.Ms(220));
                Anim.To(scale, ScaleTransform.ScaleYProperty, 0.94, Motion.Ms(220));
                Anim.To(shift, TranslateTransform.YProperty, 12, Motion.Ms(220));
                Anim.To(card, UIElement.OpacityProperty, 0, Motion.Ms(200), done: () => host.Children.Remove(layer));
                _inputBox?.Focus();
            };
            dim.MouseLeftButtonUp += (s, e) => close();
            layer.PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; close(); } };
            layer.Loaded += (s, e) =>
            {
                Fit(new Size(layer.ActualWidth, layer.ActualHeight));
                if (searchBox.Visibility == Visibility.Visible) { search.Focus(); Keyboard.Focus(search); }
                else layer.Focus();
            };

            sendBtn.Click += async (s, e) =>
            {
                var chosen = targets.Where(t => t.On).ToList();
                if (chosen.Count == 0) return;
                close();
                string err = null;
                bool here = false;
                int ok = 0;
                foreach (var t in chosen)
                {
                    var payload = new JsonObject { ["fwd"] = new JsonObject { ["name"] = fwdName, ["id"] = fwdId } };
                    string e1 = await t.Send(payload);
                    if (e1 != null) err ??= e1;
                    else { ok++; here |= t.Here; }
                }
                _toast(err ?? (ok == 1 ? Loc.T("chats.forwarded") : string.Format(Loc.T("chats.forwarded_n"), ok)));
                if (here) await PollMessages();
            };
        }

        // ================== закреп ==================

        long _pinId;
        Border _pinBar;
        TextBlock _pinText;
        Button _pinClose;

        FrameworkElement BuildPinBar()
        {
            var bar = new Border { Width = 3, CornerRadius = new CornerRadius(1.5) };
            bar.SetResourceReference(Border.BackgroundProperty, "Accent");
            var t1 = UI.Accent(Loc.T("chats.pinned"), 12.5, true);
            _pinText = UI.T("", 13);
            _pinText.TextTrimming = TextTrimming.CharacterEllipsis;
            var col = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            col.Children.Add(t1);
            col.Children.Add(_pinText);
            var pinIcon = UI.Icon("\uE718", 14, accent: true);
            pinIcon.VerticalAlignment = VerticalAlignment.Center;
            pinIcon.Margin = new Thickness(0, 0, 10, 0);
            _pinClose = RoundIcon("\uE711", 28, () => _ = SetPin(_pinId, false, null), iconSize: 10);
            _pinClose.ToolTip = Loc.T("chats.unpin");
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(pinIcon);
            Grid.SetColumn(bar, 1);
            g.Children.Add(bar);
            Grid.SetColumn(col, 2);
            g.Children.Add(col);
            Grid.SetColumn(_pinClose, 3);
            g.Children.Add(_pinClose);
            _pinBar = new Border
            {
                Child = g, Padding = new Thickness(20, 8, 16, 8), Visibility = Visibility.Collapsed, Cursor = Cursors.Hand,
                BorderThickness = new Thickness(0, 0, 0, 1), Background = Brushes.Transparent
            };
            _pinBar.SetResourceReference(Border.BorderBrushProperty, "Divider");
            _pinBar.MouseLeftButtonUp += (s, e) => { if (_pinId > 0) JumpTo(_pinId); };
            return _pinBar;
        }

        void ApplyPin(long id, string body)
        {
            if (_pinBar == null) return;
            bool changed = id != _pinId;
            _pinId = id;
            if (id <= 0)
            {
                if (_pinBar.Visibility == Visibility.Visible)
                {
                    var bar = _pinBar;
                    Anim.To(bar, UIElement.OpacityProperty, 0, Motion.Ms(180), done: () => { if (_pinId <= 0) bar.Visibility = Visibility.Collapsed; });
                }
                return;
            }
            _pinText.Text = Short(body, 200);
            _pinClose.Visibility = CanPin ? Visibility.Visible : Visibility.Collapsed;
            if (_pinBar.Visibility != Visibility.Visible || changed)
            {
                _pinBar.Visibility = Visibility.Visible;
                Anim.To(_pinBar, UIElement.OpacityProperty, 1, Motion.Ms(240), from: 0);
            }
        }

        async Task SetPin(long id, bool on, MsgView v)
        {
            if (id <= 0) return;
            long before = _pinId;
            string beforeText = _pinText?.Text;
            ApplyPin(on ? id : 0, v?.M.Body ?? beforeText);
            string err = await SocialApi.PinMessage(_groupOpen, id, on);
            if (err == null) { _toast(Loc.T(on ? "chats.pinned_done" : "chats.unpinned_done")); return; }
            ApplyPin(before, beforeText);
            _toast(err);
        }

        // ================== поиск по переписке ==================

        bool _searchOn;
        string _searchQuery;
        Border _searchBar;
        TextBox _findBox;
        TextBlock _searchCount;
        readonly List<MsgView> _hits = new List<MsgView>();
        int _hitIndex;

        FrameworkElement BuildSearchBar()
        {
            _findBox = new TextBox { Style = (Style)UI.Owner.FindResource("PillField"), MaxLength = 100, MinHeight = 38, Padding = new Thickness(16, 0, 12, 0) };
            _findBox.SetResourceReference(FrameworkElement.TagProperty, "chats.search_hint");
            _searchCount = UI.T("", 12.5, sub: true);
            _searchCount.VerticalAlignment = VerticalAlignment.Center;
            _searchCount.Margin = new Thickness(12, 0, 8, 0);
            var up = RoundIcon("\uE70E", 32, () => StepHit(-1), iconSize: 11);
            var down = RoundIcon("\uE70D", 32, () => StepHit(1), iconSize: 11);
            down.Margin = new Thickness(6, 0, 0, 0);
            var close = RoundIcon("\uE711", 32, () => ToggleSearch(false), iconSize: 11);
            close.Margin = new Thickness(10, 0, 0, 0);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(_findBox);
            var right = UI.Row(_searchCount, up, down, close);
            right.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(right, 1);
            g.Children.Add(right);
            _searchBar = new Border { Child = g, Padding = new Thickness(16, 8, 16, 8), Visibility = Visibility.Collapsed, BorderThickness = new Thickness(0, 0, 0, 1) };
            _searchBar.SetResourceReference(Border.BorderBrushProperty, "Divider");
            _findBox.TextChanged += (s, e) => RunSearch(_findBox.Text.Trim());
            _findBox.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; StepHit(Keyboard.Modifiers == ModifierKeys.Shift ? 1 : -1); }
                else if (e.Key == Key.Escape) { e.Handled = true; ToggleSearch(false); }
            };
            return _searchBar;
        }

        void ToggleSearch(bool on)
        {
            if (_searchBar == null) return;
            if (on)
            {
                _searchOn = true;
                if (_searchBar.Visibility != Visibility.Visible)
                {
                    _searchBar.Visibility = Visibility.Visible;
                    Anim.To(_searchBar, UIElement.OpacityProperty, 1, Motion.Ms(200), from: 0);
                }
                _findBox.Dispatcher.BeginInvoke(new Action(() => { _findBox.Focus(); Keyboard.Focus(_findBox); _findBox.SelectAll(); }), DispatcherPriority.Input);
                return;
            }
            _searchOn = false;
            _findBox.Text = "";
            RunSearch(null);
            _searchBar.Visibility = Visibility.Collapsed;
            _inputBox?.Focus();
        }

        void RunSearch(string q)
        {
            foreach (var v in _hits) SetBody(v, null);
            _hits.Clear();
            _searchQuery = string.IsNullOrEmpty(q) ? null : q;
            if (_searchQuery != null)
            {
                _hits.AddRange(_views.Values.Where(v => v.Body != null && (v.M.Body ?? "").IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0)
                                            .OrderBy(v => v.M.Id));
                foreach (var v in _hits) SetBody(v, _searchQuery);
            }
            _hitIndex = _hits.Count - 1;          // как в Telegram — с самого нового
            UpdateSearchCounter();
            if (_hits.Count > 0) JumpTo(_hits[_hitIndex].M.Id);
        }

        void StepHit(int dir)
        {
            if (_hits.Count == 0) return;
            _hitIndex = (_hitIndex + dir + _hits.Count) % _hits.Count;
            UpdateSearchCounter();
            JumpTo(_hits[_hitIndex].M.Id);
        }

        void UpdateSearchCounter()
        {
            if (_searchCount == null) return;
            if (_hitIndex >= _hits.Count) _hitIndex = _hits.Count - 1;
            _searchCount.Text = _searchQuery == null ? "" :
                _hits.Count == 0 ? Loc.T("chats.search_none") : string.Format(Loc.T("chats.search_of"), _hitIndex + 1, _hits.Count);
        }

        // ================== «печатает…» ==================

        TextBlock _typingLabel;
        Border _typingRow;
        TextBlock _typingName;
        readonly List<Ellipse> _dots = new List<Ellipse>();

        /// <summary>Три точки «печатает» прыгают по очереди. Анимация идёт, только пока их видно.</summary>
        void Dots(bool run)
        {
            for (int i = 0; i < _dots.Count; i++)
            {
                var d = _dots[i];
                var tr = (TranslateTransform)d.RenderTransform;
                if (!run || Motion.Off)
                {
                    d.BeginAnimation(UIElement.OpacityProperty, null);
                    tr.BeginAnimation(TranslateTransform.YProperty, null);
                    continue;
                }
                var op = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(i * 160), Duration = TimeSpan.FromMilliseconds(1200), RepeatBehavior = RepeatBehavior.Forever };
                op.KeyFrames.Add(new EasingDoubleKeyFrame(0.35, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                op.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(300))));
                op.KeyFrames.Add(new EasingDoubleKeyFrame(0.35, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(600))));
                var y = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(i * 160), Duration = TimeSpan.FromMilliseconds(1200), RepeatBehavior = RepeatBehavior.Forever };
                y.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                y.KeyFrames.Add(new EasingDoubleKeyFrame(-3, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(300)), new SineEase()));
                y.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(600)), new SineEase()));
                d.BeginAnimation(UIElement.OpacityProperty, op);
                tr.BeginAnimation(TranslateTransform.YProperty, y);
            }
        }
        bool _typingShown;

        FrameworkElement BuildTypingBubble()
        {
            var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _dots.Clear();
            for (int i = 0; i < 3; i++)
            {
                var d = new Ellipse { Width = 7, Height = 7, Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0), Opacity = 0.35, RenderTransform = new TranslateTransform() };
                d.SetResourceReference(Shape.FillProperty, "SubText");
                dots.Children.Add(d);
                _dots.Add(d);
            }
            _typingName = UI.T("", 12, sub: true);
            _typingName.Margin = new Thickness(10, 0, 0, 0);
            _typingName.VerticalAlignment = VerticalAlignment.Center;
            var bubble = new Border
            {
                CornerRadius = new CornerRadius(16, 16, 16, 6), Padding = new Thickness(14, 10, 14, 10), BorderThickness = new Thickness(1),
                Child = UI.Row(dots, _typingName), HorizontalAlignment = HorizontalAlignment.Left
            };
            bubble.SetResourceReference(Border.BackgroundProperty, "ChatOther");
            bubble.SetResourceReference(Border.BorderBrushProperty, "CardRim");
            _typingRow = new Border { Child = bubble, Margin = new Thickness(26, 0, 0, 6), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            return _typingRow;
        }

        void ShowTyping(List<string> who)
        {
            bool any = who != null && who.Count > 0;
            string text = !any ? "" :
                _groupOpen == 0 ? Loc.T("chats.typing") :
                who.Count == 1 ? string.Format(Loc.T("chats.typing_one"), NameOf(who[0])) :
                string.Format(Loc.T("chats.typing_many"), who.Count);
            if (_typingLabel != null)
            {
                _typingLabel.Text = text;
                _typingLabel.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
                if (_head?.Sub != null) _head.Sub.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
            }
            if (_typingName != null) _typingName.Text = _groupOpen > 0 && any ? text : "";
            if (any == _typingShown || _typingRow == null) return;
            _typingShown = any;
            var sv = _messagesScroll;
            bool atBottom = sv != null && sv.VerticalOffset >= sv.ScrollableHeight - 30;
            if (any)
            {
                _typingRow.Visibility = Visibility.Visible;
                Anim.To(_typingRow, UIElement.OpacityProperty, 1, Motion.Ms(220), from: 0);
                Dots(true);
            }
            else
            {
                Dots(false);
                _typingRow.Visibility = Visibility.Collapsed;
            }
            if (atBottom) sv.Dispatcher.BeginInvoke(new Action(() => sv.ScrollToEnd()), DispatcherPriority.Background);
        }

        // ================== синхронизация ==================

        /// <summary>Правки, удаления, реакции, закреп и «печатает…» — один запрос вместе с обычным опросом.</summary>
        async Task SyncChat(string friendId, long groupId, StackPanel feed)
        {
            if (_syncBusy) return;
            _syncBusy = true;
            try
            {
                bool typing = DateTime.Now < _typingUntil && !Ghost.NoTyping;   // 0.12.1: «Призрак»
                var since = _syncSince;
                var r = await SocialApi.ChatSync(friendId, groupId, since?.ToString("o"), typing);
                if (r == null || friendId != _chatWith || groupId != _groupOpen || feed != _messages) return;
                // С запасом в 3 с назад — изменение, которое записывалось одновременно с запросом, не потеряется
                if (DateTimeOffset.TryParse(r.Now, out var now) && _syncSince == since) _syncSince = now.AddSeconds(-3);
                foreach (var c in r.Changed) ApplyChange(c);
                if (r.PinId != _pinId || (r.PinId > 0 && _pinText != null && _pinText.Text != Short(r.PinBody, 200))) ApplyPin(r.PinId, r.PinBody);
                ShowTyping(r.Typing);
            }
            catch (Exception e) { Settings.Log(e); }
            finally { _syncBusy = false; }
        }

        void ApplyChange(SocialApi.SyncChange c)
        {
            if (!_views.TryGetValue(c.Id, out var v))
            {
                if (c.Id > _lastMessageId) _changeCache[c.Id] = c;    // сообщение ещё не пришло — применим, когда появится
                else if (c.Deleted) RemovePendingFor(c.Id);
                return;
            }
            if (c.Deleted) { RemoveView(v); return; }
            if ((c.Body ?? "") != (v.M.Body ?? "") || c.Edited != v.M.Edited)
            {
                bool textChanged = (c.Body ?? "") != (v.M.Body ?? "");
                v.M.Body = c.Body;
                v.M.Edited = c.Edited;
                SetBody(v, _searchOn ? _searchQuery : null);
                if (v.EditedMark != null) v.EditedMark.Visibility = c.Edited != null ? Visibility.Visible : Visibility.Collapsed;
                PlaceMeta(v);
                if (textChanged && v.Bubble != null) Motion.Pop(v.Bubble, 1.02);
            }
            if (_inflight.Contains(c.Id)) return;
            var a = v.Reactions.Select(x => x.emoji + "|" + x.user).OrderBy(x => x).ToList();
            var b = c.Reactions.Select(x => x.emoji + "|" + x.user).OrderBy(x => x).ToList();
            if (a.SequenceEqual(b)) return;
            // Кто-то поставил сердечко — показываем ту же анимацию, что и у себя
            string burst = c.Reactions.Where(x => x.user != Supa.Me && !v.Reactions.Contains(x)).Select(x => x.emoji).FirstOrDefault();
            v.Reactions = c.Reactions.ToList();
            RenderReacts(v, burst);
        }

        // ================== точки и «@» у групп в списке ==================

        readonly Dictionary<long, (bool unread, bool mention)> _groupDotState = new Dictionary<long, (bool unread, bool mention)>();

        /// <summary>Пришли новые сообщения (Inbox) — перерисовать строки групп, у которых поменялась точка или «@».</summary>
        public void RefreshGroupDots()
        {
            if (!_chatsVisible || _chatGroups == null) return;
            foreach (var g in _chatGroups)
            {
                if (!_groupRows.ContainsKey(g.Id) || !_groupDotState.TryGetValue(g.Id, out var old)) continue;
                var now = (Inbox.GroupUnread(g.Id) > 0, Inbox.GroupMentioned(g.Id));
                if (old == now) continue;
                RefreshGroupRow(g);
                if (_selectedKey == "g:" + g.Id) SelectRow(_selectedKey);
            }
        }

        /// <summary>Удалённое сообщение, которое ещё висит в ленте как «отправляется» — убрать.</summary>
        void RemovePendingFor(long id)
        {
            var p = _pending.FirstOrDefault(x => x.View?.M.Id == id);
            if (p != null) RemovePending(p);
        }
    }
}
