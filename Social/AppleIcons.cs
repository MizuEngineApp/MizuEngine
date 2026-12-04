// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MizuEngine
{
    /// <summary>
    /// 0.12.1 — «яблочные» глянцевые значки, как сердечко-реакция (Heart.Picture): тёмный ободок, объёмное тело,
    /// блик сверху и световое пятно. Реакции Plus (🔥 😂 👍 😮 😢 🎉 👏 💯) и значки-статусы у ника.
    /// Каждая картинка рисуется один раз на всё приложение (DrawingImage, заморожена) — память не растёт.
    /// </summary>
    internal static class AppleIcons
    {
        /// <summary>Реакции: ❤ — у всех, остальные — с Mizu Plus. Хранятся на сервере как эмодзи.</summary>
        public static readonly string[] Reactions = { "❤", "🔥", "😂", "👍", "😮", "😢", "🎉", "👏", "💯" };

        public static bool IsReaction(string e) => e != null && Array.IndexOf(Reactions, e) >= 0;

        static readonly Dictionary<string, ImageSource> Cache = new Dictionary<string, ImageSource>();

        static Color C(uint rgb, byte a = 255) => Color.FromArgb(a, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        static Geometry P(string d) => Geometry.Parse(d);

        /// <summary>Фигура в квадрате 24×24 → 100×100 (из неё же сделаны прежние значки-статусы).</summary>
        static Geometry S24(string d) => Flat(P(d), 100 / 24.0);

        static Geometry Flat(Geometry g, double k)
        {
            var pg = PathGeometry.CreateFromGeometry(g);
            pg.Transform = new ScaleTransform(k, k);
            return PathGeometry.CreateFromGeometry(pg.GetFlattenedPathGeometry(0.05, ToleranceType.Absolute));
        }

        static Geometry Widen(string d24, double thick)
        {
            var g = P(d24).GetWidenedPathGeometry(new Pen(Brushes.Black, thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
            return Flat(g, 100 / 24.0);
        }

        static Geometry Union(params Geometry[] gs)
        {
            Geometry r = gs[0];
            for (int i = 1; i < gs.Length; i++) r = Geometry.Combine(r, gs[i], GeometryCombineMode.Union, null);
            return r;
        }

        /// <summary>
        /// Глянцевая фигура: ободок (сама фигура), тело (фигура чуть меньше) с объёмным градиентом,
        /// блик на верхней половине и мягкое световое пятно слева сверху. over — детали поверх (лицо, конфетти…).
        /// </summary>
        static ImageSource Glossy(Geometry shape, Color light, Color dark, Color rim, Drawing over = null, double shrink = 0.9)
        {
            shape.Freeze();
            var b = shape.Bounds;
            double cx = b.X + b.Width / 2, cy = b.Y + b.Height / 2;
            var inner = shape.Clone();
            inner.Transform = new ScaleTransform(shrink, shrink, cx, cy);
            inner.Freeze();

            var rimBrush = new LinearGradientBrush(UI.Mix(rim, Colors.White, 0.12), UI.Mix(rim, Colors.Black, 0.18), new Point(0, 0), new Point(0, 1));
            var body = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.38), GradientOrigin = new Point(0.45, 0.3), RadiusX = 0.68, RadiusY = 0.68,
                GradientStops = { new GradientStop(light, 0), new GradientStop(UI.Mix(light, dark, 0.55), 0.6), new GradientStop(dark, 1) }
            };
            var gloss = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
                GradientStops = { new GradientStop(C(0xFFFFFF, 0x70), 0), new GradientStop(C(0xFFFFFF, 0x1C), 0.3), new GradientStop(C(0xFFFFFF, 0), 0.52) }
            };
            var shineBrush = new RadialGradientBrush { GradientStops = { new GradientStop(C(0xFFFFFF, 0x8C), 0), new GradientStop(C(0xFFFFFF, 0), 1) } };
            var shine = new EllipseGeometry(new Point(b.X + b.Width * 0.3, b.Y + b.Height * 0.22), b.Width * 0.15, b.Height * 0.085)
            { Transform = new RotateTransform(-28, b.X + b.Width * 0.3, b.Y + b.Height * 0.22) };

            var light1 = new DrawingGroup { ClipGeometry = inner };
            light1.Children.Add(new GeometryDrawing(gloss, null, new RectangleGeometry(b)));
            light1.Children.Add(new GeometryDrawing(shineBrush, null, shine));

            var all = new DrawingGroup();
            all.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 100, 100))));
            all.Children.Add(new GeometryDrawing(rimBrush, null, shape));
            all.Children.Add(new GeometryDrawing(body, null, inner));
            if (over != null) all.Children.Add(over);
            all.Children.Add(light1);
            var img = new DrawingImage(all);
            img.Freeze();
            return img;
        }

        static GeometryDrawing Fill(Brush br, string d) => new GeometryDrawing(br, null, P(d));
        static GeometryDrawing Fill(Brush br, Geometry g) => new GeometryDrawing(br, null, g);
        static GeometryDrawing Line(Brush br, double w, string d) =>
            new GeometryDrawing(null, new Pen(br, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, P(d));

        static Brush Lin(uint a, uint b) => new LinearGradientBrush(C(a), C(b), new Point(0, 0), new Point(0, 1));

        static readonly Brush Brown = new SolidColorBrush(C(0x5B3A12));
        static readonly Brush Tear = new LinearGradientBrush(C(0xB8E6FF), C(0x2F8FEA), new Point(0, 0), new Point(0, 1));

        // ================== реакции ==================

        /// <summary>Картинка реакции (❤ — то же сердце, что и раньше). Неизвестная реакция — null (покажем текстом).</summary>
        public static ImageSource Reaction(string emoji)
        {
            if (emoji == null) return null;
            if (emoji == "❤") return Heart.Picture;
            if (Cache.TryGetValue("r" + emoji, out var c)) return c;
            ImageSource img = emoji switch
            {
                "🔥" => Fire(),
                "😂" => Face(Group(
                        Line(Brown, 6, "M25,43 Q33,32 41,43 M59,43 Q67,32 75,43"),
                        Fill(Brown, "M23,55 Q50,61 77,55 Q74,86 50,86 Q26,86 23,55 Z"),
                        Fill(Brushes.White, "M26,56.6 Q50,61.6 74,56.6 L73,63 Q50,67 27,63 Z"),
                        Fill(new SolidColorBrush(C(0xFF5D7A)), "M38,80 Q50,70 62,80 Q56,86 50,86 Q44,86 38,80 Z"),
                        Fill(Tear, "M15,42 C8,52 6,61 13,65 C20,67 23,56 15,42 Z M85,42 C92,52 94,61 87,65 C80,67 77,56 85,42 Z"))),
                "😮" => Face(Group(
                        Line(Brown, 4.5, "M26,30 Q34,25 42,29 M58,29 Q66,25 74,30"),
                        Fill(Brown, new EllipseGeometry(new Point(35, 45), 5.5, 8)),
                        Fill(Brown, new EllipseGeometry(new Point(65, 45), 5.5, 8)),
                        Fill(Brown, new EllipseGeometry(new Point(50, 72), 10, 13)))),
                "😢" => Face(Group(
                        Line(Brown, 4.5, "M26,36 L41,31 M74,36 L59,31"),
                        Fill(Brown, new EllipseGeometry(new Point(36, 46), 5, 7)),
                        Fill(Brown, new EllipseGeometry(new Point(64, 46), 5, 7)),
                        Line(Brown, 5.5, "M36,76 Q50,65 64,76"),
                        Fill(Tear, "M33,55 C28,64 27,70 33,72 C39,70 38,64 33,55 Z"))),
                "👍" => Glossy(P("M30,46 L44,46 L52,19 C54.5,11 67,13 65,23 L61,41 L79,41 C87,41 89,51 83,55 C89,59 87,67 81,69 C86,73 83,81 77,82 C80,88 75,94 69,94 L38,94 C33.5,94 30,91 30,87 Z"),
                        C(0xFFE07A), C(0xF2A818), C(0xD08A00),
                        Group(Fill(Lin(0x6FB8FF, 0x2D74E0), "M12,46 C12,44 13,43 15,43 L27,43 L27,97 L15,97 C13,97 12,96 12,94 Z"),
                              Line(new SolidColorBrush(C(0xC98200, 0xB0)), 2.2, "M62,55 L81,55 M64,68.5 L80,68.5 M66,81.5 L76,81.5"))),
                "🎉" => Popper(),
                "👏" => Clap(),
                "💯" => Hundred(),
                _ => null
            };
            if (img != null) Cache["r" + emoji] = img;
            return img;
        }

        static DrawingGroup Group(params Drawing[] ds) { var g = new DrawingGroup(); foreach (var d in ds) g.Children.Add(d); return g; }

        static ImageSource Face(Drawing features) =>
            Glossy(new EllipseGeometry(new Point(50, 52), 43, 43), C(0xFFEC85), C(0xF6B10A), C(0xD98E00), features, 0.93);

        static ImageSource Fire() =>
            Glossy(P("M53,5 C57,24 79,33 81,58 C83,81 67,96 50,96 C31,96 17,83 19,62 C20,48 29,40 33,29 C39,37 42,46 41,54 C48,47 55,31 53,5 Z"),
                   C(0xFFB52E), C(0xEE3A12), C(0xC5280A),
                   Fill(Lin(0xFFF6B0, 0xFFC12E), "M50,51 C55,62 67,68 65,80 C64,89 58,95 50,95 C42,95 35,89 36,79 C37,70 46,66 50,51 Z"));

        static ImageSource Popper()
        {
            var cone = P("M10,92 L34,36 L64,66 Z");
            var bands = new DrawingGroup { ClipGeometry = cone };
            bands.Children.Add(Fill(new SolidColorBrush(C(0xFF4F7B, 0xD0)), "M10,60 L60,80 L60,86 L10,66 Z M10,40 L60,60 L60,66 L10,46 Z"));
            var conf = Group(
                Fill(new SolidColorBrush(C(0xFF4F7B)), new EllipseGeometry(new Point(70, 16), 5, 5)),
                Fill(new SolidColorBrush(C(0x4FC3FF)), new RectangleGeometry(new Rect(80, 34, 9, 9), 2, 2) { Transform = new RotateTransform(25, 84, 38) }),
                Fill(new SolidColorBrush(C(0x7CE38B)), new EllipseGeometry(new Point(88, 60), 4.5, 4.5)),
                Fill(new SolidColorBrush(C(0xB07CFF)), new RectangleGeometry(new Rect(50, 10, 8, 8), 2, 2) { Transform = new RotateTransform(-20, 54, 14) }),
                Fill(new SolidColorBrush(C(0xFFC93A)), new EllipseGeometry(new Point(90, 18), 3.5, 3.5)),
                Line(new SolidColorBrush(C(0x4FC3FF)), 4, "M44,28 C46,18 54,20 56,12"),
                Line(new SolidColorBrush(C(0xFF4F7B)), 4, "M70,52 C78,50 78,42 86,44"),
                Line(new SolidColorBrush(C(0x7CE38B)), 4, "M60,34 C66,26 72,30 78,24"));
            return Glossy(cone, C(0xFFDB5A), C(0xF29A00), C(0xC77700), Group(bands, conf), 0.86);
        }

        static ImageSource Clap()
        {
            Geometry Palm(double x, double angle)
            {
                var r = new RectangleGeometry(new Rect(x, 24, 30, 60), 15, 15);
                var thumb = new RectangleGeometry(new Rect(x - 9, 52, 14, 30), 7, 7) { Transform = new RotateTransform(-35, x - 2, 66) };
                var g = Geometry.Combine(r, thumb, GeometryCombineMode.Union, null);
                g.Transform = new RotateTransform(angle, x + 15, 60);
                return PathGeometry.CreateFromGeometry(g.GetFlattenedPathGeometry());
            }
            var back = Palm(42, 16);
            var front = Palm(30, -14);
            var shape = Geometry.Combine(back, front, GeometryCombineMode.Union, null);
            // Задняя ладонь чуть темнее, передняя обведена ободком и с прорезями пальцев — две ладони читаются даже в 20 px
            var backOnly = Geometry.Combine(back, front, GeometryCombineMode.Exclude, null);
            var fingers = new GeometryGroup { Children = { P("M37,26 L37,44 M45,24 L45,44 M53,26 L53,44") }, Transform = new RotateTransform(-14, 45, 60) };
            var over = Group(
                Fill(new SolidColorBrush(C(0xC98200, 0x60)), backOnly),
                new GeometryDrawing(null, new Pen(new SolidColorBrush(C(0xB87400)), 3.2) { LineJoin = PenLineJoin.Round }, front),
                new GeometryDrawing(null, new Pen(new SolidColorBrush(C(0xB87400, 0xC0)), 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, fingers),
                Line(new SolidColorBrush(C(0xF2A818)), 5, "M14,18 L22,29 M50,4 L50,16 M86,18 L78,29"));
            return Glossy(shape, C(0xFFE07A), C(0xF2A818), C(0xD08A00), over, 0.92);
        }

        static ImageSource Hundred()
        {
            var face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Italic, FontWeights.Black, FontStretches.Normal);
            var ft = new FormattedText("100", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 50, Brushes.Black, 1.0);
            var text = ft.BuildGeometry(new Point(50 - ft.Width / 2, 6));
            var lines = Union(P("M10,72 L92,64 L92,71 L10,79 Z"), P("M16,84 L86,77 L86,83 L16,90 Z"));
            return Glossy(Union(PathGeometry.CreateFromGeometry(text), lines), C(0xFF6A6A), C(0xD90F1B), C(0xA80A12), null, 0.94);
        }

        // ================== значки-статусы ==================

        /// <summary>Глянцевый значок-статус у ника (см. PlusLook.Statuses).</summary>
        public static ImageSource Status(string id)
        {
            if (id == null) return null;
            if (id == "heart") return Heart.Picture;
            if (id == "flame") return Reaction("🔥");
            if (Cache.TryGetValue("s" + id, out var c)) return c;
            ImageSource img = id switch
            {
                "star" => Glossy(S24("M12,2.4 L14.85,8.45 L21.5,9.25 L16.6,13.8 L17.9,20.4 L12,17.1 L6.1,20.4 L7.4,13.8 L2.5,9.25 L9.15,8.45 Z"), C(0xFFEE8F), C(0xF5A700), C(0xD18A00)),
                "bolt" => Glossy(S24("M13.6,2 L4.6,13.4 L11,13.4 L10,22 L19.4,10.2 L13,10.2 Z"), C(0xFFF59A), C(0xF7C600), C(0xD9A300), null, 0.86),
                "moon" => Glossy(S24("M20.4,14.6 A8.6,8.6 0 1 1 9.4,3.6 A6.9,6.9 0 0 0 20.4,14.6 Z"), C(0xFFF8D6), C(0xF2C94C), C(0xD4A72C)),
                "sun" => Glossy(Union(Flat(new EllipseGeometry(new Point(12, 12), 4.9, 4.9), 100 / 24.0),
                                      Widen("M12,2 L12,4.4 M12,19.6 L12,22 M2,12 L4.4,12 M19.6,12 L22,12 M4.9,4.9 L6.6,6.6 M17.4,17.4 L19.1,19.1 M4.9,19.1 L6.6,17.4 M17.4,6.6 L19.1,4.9", 2.3)),
                                C(0xFFE57A), C(0xFF9F0A), C(0xE07B00), null, 0.92),
                "crown" => Glossy(S24("M3,7.6 L7.6,11.8 L12,4.6 L16.4,11.8 L21,7.6 L19.4,17.6 L4.6,17.6 Z M4.6,19 L19.4,19 L19.4,21 L4.6,21 Z"),
                                C(0xFFE98A), C(0xF2A900), C(0xC98A00),
                                Group(Fill(new SolidColorBrush(C(0xFF4D6D)), new EllipseGeometry(new Point(50, 58), 6, 6)),
                                      Fill(new SolidColorBrush(C(0x4FC3FF)), new EllipseGeometry(new Point(30, 62), 4.5, 4.5)),
                                      Fill(new SolidColorBrush(C(0x4FC3FF)), new EllipseGeometry(new Point(70, 62), 4.5, 4.5)),
                                      Fill(new SolidColorBrush(C(0xFFF6C8)), new EllipseGeometry(new Point(12.5, 31.6), 3.6, 3.6)),
                                      Fill(new SolidColorBrush(C(0xFFF6C8)), new EllipseGeometry(new Point(50, 19), 3.6, 3.6)),
                                      Fill(new SolidColorBrush(C(0xFFF6C8)), new EllipseGeometry(new Point(87.5, 31.6), 3.6, 3.6)))),
                "music" => Glossy(S24("M10,5.2 L20,3 L20,16.2 A2.9,2.6 0 1 1 18,13.8 L18,7.1 L12,8.4 L12,18.2 A2.9,2.6 0 1 1 10,15.8 Z"), C(0xA6E3FF), C(0x2F7BF6), C(0x1E5ED0), null, 0.88),
                "game" => Glossy(S24("M7.2,7 L16.8,7 C19.8,7 21.8,9.8 22,13.6 C22.1,16.6 20.9,18.4 19.2,18.4 C17.7,18.4 16.8,16.9 15.9,15.4 L8.1,15.4 C7.2,16.9 6.3,18.4 4.8,18.4 C3.1,18.4 1.9,16.6 2,13.6 C2.2,9.8 4.2,7 7.2,7 Z"),
                                C(0xF4F4F8), C(0xA6A8B5), C(0x7B7E8C),
                                Group(Line(new SolidColorBrush(C(0x3B3E4A)), 5, "M30.4,41 L30.4,54 M24,47.5 L37,47.5"),
                                      Fill(new SolidColorBrush(C(0xFF4D6D)), new EllipseGeometry(new Point(70, 43), 4.2, 4.2)),
                                      Fill(new SolidColorBrush(C(0x4FC3FF)), new EllipseGeometry(new Point(62, 52), 4.2, 4.2)))),
                "snow" => Glossy(Widen("M12,2.5 L12,21.5 M3.8,7.25 L20.2,16.75 M3.8,16.75 L20.2,7.25 M9.6,3.9 L12,6.2 L14.4,3.9 M9.6,20.1 L12,17.8 L14.4,20.1 M4.1,10.4 L7.3,9.5 L6.4,6.3 M19.9,13.6 L16.7,14.5 L17.6,17.7 M4.1,13.6 L7.3,14.5 L6.4,17.7 M19.9,10.4 L16.7,9.5 L17.6,6.3", 2.3),
                                C(0xEAF8FF), C(0x6CC6FF), C(0x3BA4E6), null, 0.9),
                "diamond" => Glossy(S24("M7,3.2 L17,3.2 L21.6,9.1 L12,21.4 L2.4,9.1 Z"), C(0xDDFBFF), C(0x49C6F0), C(0x2499C9),
                                Line(new SolidColorBrush(C(0xFFFFFF, 0x99)), 2.2, "M11,37.9 L89,37.9 M38.3,14.2 L32.1,37.9 L50,85.8 L67.9,37.9 L61.7,14.2"), 0.92),
                "sparkle" => Glossy(S24("M12,2 C12.8,7.6 16.4,11.2 22,12 C16.4,12.8 12.8,16.4 12,22 C11.2,16.4 7.6,12.8 2,12 C7.6,11.2 11.2,7.6 12,2 Z M19,2.5 C19.3,4.3 19.9,4.9 21.5,5.2 C19.9,5.5 19.3,6.1 19,7.9 C18.7,6.1 18.1,5.5 16.5,5.2 C18.1,4.9 18.7,4.3 19,2.5 Z"),
                                C(0xFFF6B0), C(0xF7C21A), C(0xD9A000), null, 0.9),
                _ => null
            };
            if (img != null) Cache["s" + id] = img;
            return img;
        }

        /// <summary>Картинка нужного размера (высокое качество масштабирования).</summary>
        public static FrameworkElement View(ImageSource src, double size)
        {
            if (src == null) return null;
            var im = new Image { Source = src, Width = size, Height = size, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
            return im;
        }
    }
}
