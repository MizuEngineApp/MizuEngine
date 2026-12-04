// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MizuEngine
{
    /// <summary>
    /// 0.12.1 (Mizu Plus) — эффекты сообщений на весь чат, как в iMessage: конфетти, сердечки, фейерверк, снег, звёзды, взрыв эмодзи.
    /// Отправить с эффектом может подписчик (ПКМ по кнопке «Отправить»), видят все. Эффект — в payload.fx сообщения.
    /// Рисуется одним элементом (OnRender) ~60 к/с и только пока идёт (2.5–4 с), потом слой удаляется.
    /// </summary>
    internal static class MsgFx
    {
        public static readonly string[] Kinds = { "confetti", "hearts", "fireworks", "snow", "stars", "emoji" };
        public static bool IsKind(string k) => k != null && Array.IndexOf(Kinds, k) >= 0;

        /// <summary>Значок эффекта для меню (символы шрифта Segoe).</summary>
        public static string Glyph(string k) => k switch
        {
            "confetti" => "", "hearts" => "", "fireworks" => "", "snow" => "", "stars" => "", _ => ""
        };

        /// <summary>Запустить эффект поверх host (переписка). Повторный запуск во время эффекта — новый слой поверх.</summary>
        public static void Play(Grid host, string kind)
        {
            if (host == null || !IsKind(kind) || Motion.Off || host.ActualWidth < 50) return;
            var layer = new Layer(kind, host.ActualWidth, host.ActualHeight) { IsHitTestVisible = false };
            Grid.SetRowSpan(layer, 99);
            Grid.SetColumnSpan(layer, 99);
            Panel.SetZIndex(layer, 90);
            host.Children.Add(layer);
            layer.Done += () => host.Children.Remove(layer);
        }

        sealed class Part
        {
            public double X, Y, Vx, Vy, Rot, Vr, Size, Life, Max, Phase, Delay;
            public Color Color;
            public ImageSource Img;
            public bool Spark;
        }

        static readonly Random R = new Random();
        static double Rnd(double a, double b) => a + R.NextDouble() * (b - a);

        static readonly Color[] Party = { Color.FromRgb(0xFF, 0x4F, 0x7B), Color.FromRgb(0x4F, 0xC3, 0xFF), Color.FromRgb(0x7C, 0xE3, 0x8B),
                                          Color.FromRgb(0xFF, 0xC9, 0x3A), Color.FromRgb(0xB0, 0x7C, 0xFF), Color.FromRgb(0xFF, 0x8A, 0x3D) };

        sealed class Layer : FrameworkElement
        {
            readonly string _kind;
            readonly double _w, _h;
            readonly List<Part> _p = new List<Part>();
            readonly DispatcherTimer _t;
            DateTime _last, _start;
            readonly double _len;
            public event Action Done;

            public Layer(string kind, double w, double h)
            {
                _kind = kind; _w = w; _h = h;
                Width = w; Height = h;
                HorizontalAlignment = HorizontalAlignment.Left;
                VerticalAlignment = VerticalAlignment.Top;
                _len = kind switch { "snow" => 4.2, "fireworks" => 3.6, "hearts" => 3.4, _ => 3.0 };
                Seed();
                _t = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
                _t.Tick += Tick;
                _start = _last = DateTime.UtcNow;
                _t.Start();
                Unloaded += (s, e) => _t.Stop();
            }

            void Seed()
            {
                switch (_kind)
                {
                    case "confetti":
                        for (int i = 0; i < 150; i++)
                            _p.Add(new Part { X = Rnd(0, _w), Y = Rnd(-_h * 0.5, -10), Vx = Rnd(-60, 60), Vy = Rnd(120, 260), Rot = Rnd(0, 360), Vr = Rnd(-400, 400),
                                              Size = Rnd(6, 11), Phase = Rnd(0, 6.28), Color = Party[R.Next(Party.Length)], Max = 9 });
                        break;
                    case "hearts":
                        for (int i = 0; i < 34; i++)
                            _p.Add(new Part { X = Rnd(_w * 0.05, _w * 0.95), Y = _h + Rnd(10, 160), Vy = -Rnd(160, 300), Size = Rnd(18, 40), Phase = Rnd(0, 6.28),
                                              Img = Heart.Picture, Max = 9, Delay = Rnd(0, 0.8) });
                        break;
                    case "fireworks":
                        for (int b = 0; b < 5; b++)
                        {
                            double cx = Rnd(_w * 0.18, _w * 0.82), cy = Rnd(_h * 0.15, _h * 0.55), delay = b * 0.45 + Rnd(0, 0.2);
                            var col = Party[R.Next(Party.Length)];
                            for (int i = 0; i < 46; i++)
                            {
                                double a = i / 46.0 * Math.PI * 2 + Rnd(-0.05, 0.05), v = Rnd(140, 230);
                                _p.Add(new Part { X = cx, Y = cy, Vx = Math.Cos(a) * v, Vy = Math.Sin(a) * v, Size = Rnd(2.2, 3.6), Color = col, Max = Rnd(1.1, 1.6), Delay = delay, Spark = true });
                            }
                        }
                        break;
                    case "snow":
                        for (int i = 0; i < 130; i++)
                            _p.Add(new Part { X = Rnd(0, _w), Y = Rnd(-_h, -5), Vy = Rnd(40, 95), Size = Rnd(2.5, 6), Phase = Rnd(0, 6.28), Max = 9, Color = Colors.White });
                        break;
                    case "stars":
                        var star = AppleIcons.Status("sparkle");
                        for (int i = 0; i < 40; i++)
                        {
                            double a = Rnd(0, Math.PI * 2), v = Rnd(120, 420);
                            _p.Add(new Part { X = _w / 2, Y = _h / 2, Vx = Math.Cos(a) * v, Vy = Math.Sin(a) * v, Rot = Rnd(0, 360), Vr = Rnd(-180, 180), Size = Rnd(14, 30), Img = star, Max = Rnd(1.6, 2.4), Delay = Rnd(0, 0.25) });
                        }
                        break;
                    default: // emoji — фонтан реакций снизу
                        for (int i = 0; i < 44; i++)
                        {
                            string e = AppleIcons.Reactions[1 + R.Next(AppleIcons.Reactions.Length - 1)];
                            _p.Add(new Part { X = _w / 2 + Rnd(-40, 40), Y = _h + 20, Vx = Rnd(-260, 260), Vy = -Rnd(520, 900), Rot = Rnd(-30, 30), Vr = Rnd(-120, 120), Size = Rnd(22, 40),
                                              Img = AppleIcons.Reaction(e), Max = 9, Delay = Rnd(0, 0.9) });
                        }
                        break;
                }
            }

            void Tick(object sender, EventArgs e)
            {
                var now = DateTime.UtcNow;
                double dt = Math.Min(0.05, (now - _last).TotalSeconds);
                _last = now;
                double age = (now - _start).TotalSeconds;
                foreach (var p in _p)
                {
                    if (p.Delay > 0) { p.Delay -= dt; continue; }
                    p.Life += dt;
                    switch (_kind)
                    {
                        case "confetti":
                            p.Vy += 40 * dt; p.Vx *= 0.99; p.X += (p.Vx + Math.Sin(p.Life * 4 + p.Phase) * 40) * dt; p.Y += p.Vy * dt; p.Rot += p.Vr * dt; break;
                        case "hearts":
                            p.Y += p.Vy * dt; p.X += Math.Sin(p.Life * 2.4 + p.Phase) * 40 * dt; break;
                        case "fireworks":
                            p.Vx *= 0.975; p.Vy = p.Vy * 0.975 + 90 * dt; p.X += p.Vx * dt; p.Y += p.Vy * dt; break;
                        case "snow":
                            p.Y += p.Vy * dt; p.X += Math.Sin(p.Life * 1.6 + p.Phase) * 22 * dt; break;
                        case "stars":
                            p.Vx *= 0.96; p.Vy *= 0.96; p.X += p.Vx * dt; p.Y += p.Vy * dt; p.Rot += p.Vr * dt; break;
                        default:
                            p.Vy += 900 * dt; p.X += p.Vx * dt; p.Y += p.Vy * dt; p.Rot += p.Vr * dt; break;
                    }
                }
                InvalidateVisual();
                if (age > _len)
                {
                    _t.Stop();
                    Done?.Invoke();
                }
            }

            protected override void OnRender(DrawingContext dc)
            {
                double age = (DateTime.UtcNow - _start).TotalSeconds;
                double fadeAll = age > _len - 0.6 ? Math.Max(0, (_len - age) / 0.6) : 1;   // в конце всё мягко гаснет
                foreach (var p in _p)
                {
                    if (p.Delay > 0) continue;
                    double a = fadeAll;
                    if (p.Spark || _kind == "stars") a *= Math.Max(0, 1 - p.Life / p.Max);
                    if (a <= 0.01) continue;
                    dc.PushOpacity(a);
                    if (p.Img != null)
                    {
                        double s = p.Size * (_kind == "stars" ? 0.6 + 0.6 * Math.Sin(Math.Min(1, p.Life / p.Max) * Math.PI) : 1);
                        dc.PushTransform(new RotateTransform(p.Rot, p.X, p.Y));
                        dc.DrawImage(p.Img, new Rect(p.X - s / 2, p.Y - s / 2, s, s));
                        dc.Pop();
                    }
                    else if (_kind == "confetti")
                    {
                        dc.PushTransform(new RotateTransform(p.Rot, p.X, p.Y));
                        double flip = Math.Abs(Math.Cos(p.Life * 6 + p.Phase));   // бумажка переворачивается в полёте
                        dc.DrawRoundedRectangle(new SolidColorBrush(p.Color), null, new Rect(p.X - p.Size / 2, p.Y - p.Size * 0.3 * flip, p.Size, Math.Max(1, p.Size * 0.6 * flip)), 1.5, 1.5);
                        dc.Pop();
                    }
                    else if (p.Spark)
                    {
                        var c = p.Color;
                        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(70, c.R, c.G, c.B)), null, new Point(p.X, p.Y), p.Size * 2.6, p.Size * 2.6);
                        dc.DrawEllipse(new SolidColorBrush(UI.Mix(c, Colors.White, 0.45)), null, new Point(p.X, p.Y), p.Size, p.Size);
                    }
                    else
                        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xE6, 255, 255, 255)), null, new Point(p.X, p.Y), p.Size / 2, p.Size / 2);
                    dc.Pop();
                }
            }
        }
    }
}
