// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MizuEngine
{
    /// <summary>0.12: новое в окне Dynamic Island — громкость и яркость, устройства, скриншоты, таймер.</summary>
    internal sealed partial class IslandWindow
    {
        ScreenshotWatch _shots;
        static bool _audioHooked, _btHooked;
        int _brightSkip = 2;                  // первые уведомления о яркости Windows присылает сразу при подписке — их пропускаем
        int _lastBright = -1;

        static readonly Guid BrightnessNow = new Guid("8ffee2c6-2d01-46be-adb9-398addc5b4ff");     // GUID_VIDEO_CURRENT_MONITOR_BRIGHTNESS
        static readonly Guid BrightnessPolicy = new Guid("aded5e82-b909-4619-9949-f5d71dac0bcb");  // GUID_DEVICE_POWER_POLICY_VIDEO_BRIGHTNESS

        [DllImport("user32.dll")] static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid setting, int flags);

        /// <summary>Окно создано: скриншоты (буфер обмена и папка) и яркость экрана.</summary>
        void InitExtras()
        {
            _shots = new ScreenshotWatch(_s, Dispatcher, (img, path) => { if (_s.IslandOn && _s.IslandShots) _view.ShowShot(img, path); ApplyLayer(); });
            _shots.Attach(_h);
            try
            {
                var a = BrightnessNow; var b = BrightnessPolicy;
                RegisterPowerSettingNotification(_h, ref a, 0);
                RegisterPowerSettingNotification(_h, ref b, 0);
                HwndSource.FromHwnd(_h)?.AddHook(PowerHook);
                // Всё, что пришло в первые 2 секунды — это текущее значение, а не «пользователь поменял яркость»
                var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                t.Tick += (o, e) => { t.Stop(); _brightSkip = 0; };
                t.Start();
            }
            catch (Exception e) { Settings.Log(e); }
        }

        IntPtr PowerHook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg != 0x0218 || w.ToInt64() != 0x8013 || l == IntPtr.Zero) return IntPtr.Zero;   // WM_POWERBROADCAST / PBT_POWERSETTINGCHANGE
            try
            {
                var g = Marshal.PtrToStructure<Guid>(l);
                if (g != BrightnessNow && g != BrightnessPolicy) return IntPtr.Zero;
                int v = Marshal.ReadInt32(l, 20);
                if (v < 0 || v > 100) return IntPtr.Zero;
                bool first = _lastBright < 0;
                bool same = v == _lastBright;
                _lastBright = v;
                if (_brightSkip > 0 || first || same) return IntPtr.Zero;
                Hud("bright", v / 100.0, false);
            }
            catch { }
            return IntPtr.Zero;
        }

        /// <summary>Включить/выключить источники по настройкам (зовётся из Apply).</summary>
        void ApplyExtras()
        {
            bool on = _s.IslandOn;
            if (on && _s.IslandHud)
            {
                AudioVolume.Start();
                if (!_audioHooked) { _audioHooked = true; AudioVolume.Changed += (l, m) => Shell.Island?.Hud("vol", l, m); }
            }
            VolumeKeys.Set(on && _s.IslandHud && _s.IslandHideOsd);
            if (on && _s.IslandDevices)
            {
                BtWatch.Start();
                if (!_btHooked)
                {
                    _btHooked = true;
                    BtWatch.Connected += (name, kind) => Shell.Island?.Device(name, kind);
                    BtWatch.PodsBattery += p => Shell.Island?.Pods(p);
                    DeviceBattery.Changed += () => Shell.Island?.DevicesChanged();
                }
            }
        }

        // ================== вызовы из любого потока ==================

        DateTime _lastVolHud;
        double _lastVol = -1;
        bool _lastMuted;

        /// <summary>Громкость или яркость поменялась — полоска в островке.</summary>
        public void Hud(string kind, double level, bool muted)
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => Hud(kind, level, muted))); return; }
            if (!_s.IslandOn || !_s.IslandHud) return;
            if (kind == "vol")
            {
                // Некоторые программы «дёргают» громкость без изменения — такое не показываем
                if (Math.Abs(level - _lastVol) < 0.004 && muted == _lastMuted && (DateTime.UtcNow - _lastVolHud).TotalSeconds > 1.5 && !VolumeKeys.Running) { return; }
                _lastVol = level; _lastMuted = muted; _lastVolHud = DateTime.UtcNow;
            }
            _view.ShowHud(kind, level, muted);
            ApplyLayer();
        }

        public void Device(string name, string kind)
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => Device(name, kind))); return; }
            if (!_s.IslandOn || !_s.IslandDevices) return;
            _view.ShowDevice(name, kind);
            ApplyLayer();
        }

        public void Pods(BtWatch.Pods p)
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => Pods(p))); return; }
            _view.SetPods(p);
        }

        /// <summary>DeviceBattery обновил заряды — если карточка устройства открыта, подставляем процент.</summary>
        public void DevicesChanged()
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(DevicesChanged)); return; }
            _view.DevicesChanged();
        }

        /// <summary>Низкий заряд (наушники, мышь, клавиатура, ноутбук — всё, что садится).</summary>
        public void LowBattery(string name, string glyph, int pct, bool critical)
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => LowBattery(name, glyph, pct, critical))); return; }
            if (!_s.IslandOn) return;
            _view.ShowLow(name, glyph, pct, critical);
            ApplyLayer();
        }

        public void ShotSaved(string path)
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => ShotSaved(path))); return; }
            _view.SetShotPath(path);
        }

        /// <summary>Таймер: minutes > 0 — сразу запустить; 0 — открыть выбор минут (колёсико, клик — старт).</summary>
        public void Timer(int minutes)
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => Timer(minutes))); return; }
            if (!_s.IslandOn) return;
            if (minutes > 0) _view.StartTimer(minutes * 60); else _view.PickTimer();
            ApplyLayer();
        }

        public bool TimerRunning => _view.TimerRunning;
        public void StopTimer()
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(StopTimer)); return; }
            _view.StopTimer();
        }
    }

    internal sealed partial class IslandView
    {
        static readonly Brush Orange = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x9F, 0x0A)));
        static readonly Brush Green = Frozen(new SolidColorBrush(Color.FromRgb(0x30, 0xD1, 0x58)));
        static readonly Brush Red = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x45, 0x3A)));
        static readonly Brush CardBg = Frozen(new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255)));

        // ---------- громкость / яркость ----------
        string _hudKind;
        double _hudLevel, _hudShown;
        bool _hudMuted;
        DateTime _hudUntil = DateTime.MinValue;

        public void ShowHud(string kind, double level, bool muted)
        {
            bool fresh = DateTime.UtcNow >= _hudUntil || _hudKind != kind;
            _hudKind = kind;
            _hudLevel = Math.Clamp(level, 0, 1);
            _hudMuted = muted;
            if (fresh) _hudShown = _hudLevel;
            _hudUntil = DateTime.UtcNow.AddSeconds(1.6);
            Refresh();
            if (fresh) Kick(16, 5);
        }

        bool HudActive => DateTime.UtcNow < _hudUntil;

        bool ExtraShowing
        {
            get
            {
                var t = DateTime.UtcNow;
                return t < _hudUntil || t < _devUntil || t < _lowUntil || t < _shotUntil || _timerDone || _picking;
            }
        }

        // ---------- устройство подключено ----------
        string _devName, _devKind;
        int _devPct = -1;
        BtWatch.Pods _pods;
        DateTime _devUntil = DateTime.MinValue;

        public void ShowDevice(string name, string kind)
        {
            _devName = name;
            _devKind = kind;
            _pods = null;
            _devPct = FindPercent(name);
            _devUntil = DateTime.UtcNow.AddSeconds(5);
            Refresh();
            Kick(34, 10);
        }

        public void SetPods(BtWatch.Pods p)
        {
            if (DateTime.UtcNow >= _devUntil || _devName == null || _devName.IndexOf("AirPods", StringComparison.OrdinalIgnoreCase) < 0) return;
            _pods = p;
            _devUntil = DateTime.UtcNow.AddSeconds(Math.Max(3, (_devUntil - DateTime.UtcNow).TotalSeconds));
            InvalidateVisual();
        }

        public void DevicesChanged()
        {
            if (DateTime.UtcNow >= _devUntil || _devName == null) return;
            int p = FindPercent(_devName);
            if (p != _devPct) { _devPct = p; InvalidateVisual(); }
        }

        static int FindPercent(string name)
        {
            foreach (var d in DeviceBattery.All)
                if (d.Percent >= 0 && !string.IsNullOrEmpty(d.Name) &&
                    (d.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf(d.Name, StringComparison.OrdinalIgnoreCase) >= 0))
                    return d.Percent;
            return -1;
        }

        // ---------- низкий заряд ----------
        string _lowName, _lowGlyph;
        int _lowPct;
        bool _lowCrit;
        DateTime _lowUntil = DateTime.MinValue;

        public void ShowLow(string name, string glyph, int pct, bool critical)
        {
            _lowName = name;
            _lowGlyph = glyph;
            _lowPct = pct;
            _lowCrit = critical;
            _lowUntil = DateTime.UtcNow.AddSeconds(6);
            Refresh();
            Kick(40, 12);
        }

        // ---------- скриншот ----------
        BitmapSource _shot;
        string _shotPath;
        DateTime _shotUntil = DateTime.MinValue;

        public void ShowShot(BitmapSource img, string path)
        {
            _shot = img;
            _shotPath = path;
            _shotUntil = DateTime.UtcNow.AddSeconds(4.5);
            Refresh();
            Kick(30, 10);
        }

        public void SetShotPath(string path)
        {
            _shotPath = path;
            if (DateTime.UtcNow < _shotUntil) InvalidateVisual();
        }

        // ---------- таймер ----------
        bool _timerOn, _timerPaused, _timerDone, _picking;
        DateTime _timerEnd, _doneUntil, _pickUntil;
        TimeSpan _pausedLeft;
        double _timerTotal;
        int _pickMin = 5;

        public bool TimerRunning => _timerOn;

        TimeSpan TimerLeft => !_timerOn ? TimeSpan.Zero : _timerPaused ? _pausedLeft : (_timerEnd - DateTime.UtcNow);

        public void StartTimer(int seconds)
        {
            _picking = false;
            _timerDone = false;
            _timerOn = true;
            _timerPaused = false;
            _timerTotal = seconds;
            _timerEnd = DateTime.UtcNow.AddSeconds(seconds);
            _pickMin = Math.Max(1, seconds / 60);
            Refresh();
            Kick(26, 8);
        }

        public void PickTimer()
        {
            _picking = true;
            _pickUntil = DateTime.UtcNow.AddSeconds(6);
            Refresh();
            Kick(20, 6);
        }

        public void StopTimer()
        {
            _timerOn = false;
            _timerDone = false;
            _picking = false;
            Refresh();
        }

        void CheckTimer()
        {
            if (_timerOn && !_timerPaused && DateTime.UtcNow >= _timerEnd)
            {
                _timerOn = false;
                _timerDone = true;
                _doneUntil = DateTime.UtcNow.AddSeconds(30);
                if (_s.TimerSound) ChatSounds.Preview("chime", null);
                Kick(44, 14);
            }
            if (_timerDone && DateTime.UtcNow >= _doneUntil) _timerDone = false;
            if (_picking && DateTime.UtcNow >= _pickUntil && !_hover) _picking = false;
        }

        // ---------- выбор режима ----------

        /// <summary>Новые режимы по важности. null — ничего из нового сейчас не показываем.</summary>
        Mode? DecideExtra()
        {
            CheckTimer();
            var now = DateTime.UtcNow;
            if (_timerDone) return Mode.TimerDone;
            if (now < _hudUntil) return Mode.Hud;
            if (now < _lowUntil) return Mode.Low;
            if (now < _devUntil) return Mode.Device;
            if (now < _shotUntil) return Mode.Shot;
            if (_picking) return Mode.Pick;
            return null;
        }

        static (double w, double h)? SizeExtra(Mode m, double iw, double ih) => m switch
        {
            Mode.Hud => (Math.Max(300.0, iw + 170), Math.Max(36.0, ih + 4)),
            Mode.Device => (384.0, 96.0),
            Mode.Low => (384.0, 80.0),
            Mode.Shot => (384.0, 100.0),
            Mode.Pick => (Math.Max(290.0, iw + 160), Math.Max(42.0, ih + 10)),
            Mode.Timer => (Math.Max(196.0, iw + 70), ih),
            Mode.TimerDone => (384.0, 80.0),
            _ => null
        };

        bool LiveExtra => _content == Mode.Hud || _content == Mode.TimerDone || _content == Mode.Device || _content == Mode.Low || _content == Mode.Shot;

        /// <summary>Каждый кадр: истёкшие карточки закрываются, полоска громкости плавно доезжает.</summary>
        bool StepExtra(double dt)
        {
            var t = DateTime.UtcNow;
            bool expired = (_mode == Mode.Hud && t >= _hudUntil) || (_mode == Mode.Device && t >= _devUntil) ||
                           (_mode == Mode.Low && t >= _lowUntil) || (_mode == Mode.Shot && t >= _shotUntil) ||
                           (_mode == Mode.TimerDone && !_timerDone) || (_mode == Mode.Pick && !_picking);
            if (_mode == Mode.TimerDone || _mode == Mode.Pick) CheckTimer();
            if (expired || (_mode == Mode.TimerDone && !_timerDone)) Refresh();
            if (Math.Abs(_hudShown - _hudLevel) > 0.002) { _hudShown += (_hudLevel - _hudShown) * (1 - Math.Exp(-dt * 18)); return true; }
            return false;
        }

        // ---------- клики, колёсико, меню ----------

        bool ClickExtra(Point p)
        {
            switch (_mode)
            {
                case Mode.Hud: return true;
                case Mode.Device: _devUntil = DateTime.MinValue; Refresh(); return true;
                case Mode.Low: _lowUntil = DateTime.MinValue; Refresh(); return true;
                case Mode.Shot:
                    _shotUntil = DateTime.MinValue;
                    Refresh();
                    try
                    {
                        if (_shotPath != null && File.Exists(_shotPath)) Process.Start(new ProcessStartInfo(_shotPath) { UseShellExecute = true });
                        else Process.Start(new ProcessStartInfo(ScreenshotWatch.Folder) { UseShellExecute = true });
                    }
                    catch (Exception e) { Settings.Log(e); }
                    return true;
                case Mode.Pick: StartTimer(_pickMin * 60); return true;
                case Mode.Timer:
                    if (_timerPaused) { _timerEnd = DateTime.UtcNow + _pausedLeft; _timerPaused = false; }
                    else { _pausedLeft = _timerEnd - DateTime.UtcNow; _timerPaused = true; }
                    Kick(14, 4);
                    InvalidateVisual();
                    return true;
                case Mode.TimerDone: _timerDone = false; Refresh(); return true;
            }
            return false;
        }

        void OnWheel(MouseWheelEventArgs e)
        {
            if (!_s.TimerWheel) return;
            if (_mode == Mode.Idle || _mode == Mode.Hidden || _mode == Mode.Timer || _mode == Mode.Media)
            {
                if (!_picking) { _picking = true; if (_timerOn) _pickMin = Math.Max(1, (int)Math.Ceiling(TimerLeft.TotalMinutes)); }
            }
            if (!_picking) return;
            int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || _pickMin >= 30 ? 5 : 1;
            _pickMin = Math.Clamp(_pickMin + (e.Delta > 0 ? step : -step), 1, 240);
            if (_pickMin > 5 && _pickMin % step != 0 && step == 5) _pickMin -= _pickMin % 5;
            _pickUntil = DateTime.UtcNow.AddSeconds(6);
            e.Handled = true;
            Refresh();
            InvalidateVisual();
        }

        void AddTimerMenu(ContextMenu menu)
        {
            if (!_s.TimerMenu) return;
            foreach (int m in new[] { 1, 5, 10, 15, 25, 60 })
            {
                int mm = m;
                GlassMenu.Item(menu, string.Format(Loc.T("island.timer.min"), mm), () => StartTimer(mm * 60));
            }
            GlassMenu.Item(menu, Loc.T("island.timer.pick"), PickTimer);
            if (_timerOn) GlassMenu.Item(menu, Loc.T("island.timer.stop"), StopTimer);
            GlassMenu.Separator(menu);
        }

        // ================== отрисовка ==================

        void DrawExtra(DrawingContext dc, Rect pill, double dpi)
        {
            switch (_content)
            {
                case Mode.Hud: if (pill.Height > 16 && pill.Width > 120) DrawHud(dc, pill, dpi); break;
                case Mode.Device: if (pill.Height > 50) DrawDevice(dc, pill, dpi); break;
                case Mode.Low: if (pill.Height > 40) DrawLow(dc, pill, dpi); break;
                case Mode.Shot: if (pill.Height > 50) DrawShot(dc, pill, dpi); break;
                case Mode.Pick: if (pill.Height > 18 && pill.Width > 120) DrawPick(dc, pill, dpi); break;
                case Mode.Timer: if (pill.Height > 14 && pill.Width > 80) DrawTimerCompact(dc, pill, dpi); break;
                case Mode.TimerDone: if (pill.Height > 40) DrawTimerDone(dc, pill, dpi); break;
            }
        }

        void DrawHud(DrawingContext dc, Rect pill, double dpi)
        {
            bool vol = _hudKind != "bright";
            double lv = _hudMuted ? 0 : _hudShown;
            string glyph = !vol ? "\uE706" : _hudMuted || lv < 0.005 ? "\uE74F" : lv < 0.34 ? "\uE993" : lv < 0.67 ? "\uE994" : "\uE995";
            var g = Fmt(glyph, Glyphs, 15, White, dpi, 40);
            double cy = pill.Y + pill.Height / 2;
            dc.DrawText(g, new Point(pill.X + 16, cy - g.Height / 2));
            var pct = Fmt(((int)Math.Round(_hudMuted ? 0 : _hudLevel * 100)).ToString(), Text, 13, Gray, dpi, 50);
            double right = pill.Right - 16 - 30;
            dc.DrawText(pct, new Point(pill.Right - 16 - pct.Width, cy - pct.Height / 2));
            var bar = new Rect(pill.X + 46, cy - 3, Math.Max(10, right - (pill.X + 46)), 6);
            dc.DrawRoundedRectangle(Track, null, bar, 3, 3);
            if (lv > 0.003) dc.DrawRoundedRectangle(White, null, new Rect(bar.X, bar.Y, Math.Max(6, bar.Width * Math.Min(1, lv)), bar.Height), 3, 3);
        }

        static string DeviceGlyph(string kind) => kind switch
        {
            "headphones" => "\uE7F6", "mouse" => "\uE962", "keyboard" => "\uE92E", "gamepad" => "\uE7FC", _ => "\uE702"
        };

        void DrawDevice(DrawingContext dc, Rect pill, double dpi)
        {
            double s = 56;
            var c = new Point(pill.X + 18 + s / 2, pill.Y + pill.Height / 2);
            dc.DrawEllipse(CardBg, null, c, s / 2, s / 2);
            var g = Fmt(DeviceGlyph(_devKind), Glyphs, 24, White, dpi, 60);
            dc.DrawText(g, new Point(c.X - g.Width / 2, c.Y - g.Height / 2));

            // Справа — кольца заряда: у AirPods левый, правый и кейс; у остальных одно
            double ringsW = _pods != null ? 3 * 44 : _devPct >= 0 ? 44 : 0;
            double tx = c.X + s / 2 + 14, tw = pill.Right - 18 - ringsW - tx;
            var name = Fmt(_devName ?? "", Text, 15.5, White, dpi, tw);
            var st = Fmt(Loc.T("island.dev.connected"), Text, 12.5, Green, dpi, tw);
            double top = pill.Y + (pill.Height - name.Height - st.Height) / 2;
            dc.DrawText(name, new Point(tx, top));
            dc.DrawText(st, new Point(tx, top + name.Height + 1));

            double rx = pill.Right - 18 - 20, cy = pill.Y + pill.Height / 2 - 6;
            if (_pods != null)
            {
                RingWithLabel(dc, new Point(rx - 88, cy), _pods.Left, "L", _pods.LeftCharging, dpi);
                RingWithLabel(dc, new Point(rx - 44, cy), _pods.Right, "R", _pods.RightCharging, dpi);
                RingWithLabel(dc, new Point(rx, cy), _pods.Case, Loc.T("island.dev.case"), _pods.CaseCharging, dpi);
            }
            else if (_devPct >= 0) RingWithLabel(dc, new Point(rx, cy), _devPct, null, false, dpi);
        }

        void RingWithLabel(DrawingContext dc, Point c, int pct, string label, bool charging, double dpi)
        {
            double r = 16;
            Brush col = pct < 0 ? Track : pct <= 10 ? Red : pct <= 20 ? Orange : Green;
            Ring(dc, c, r, 3.2, pct < 0 ? 0 : pct / 100.0, col);
            var t = Fmt(pct < 0 ? "—" : pct.ToString(), Text, 11, White, dpi, 40);
            dc.DrawText(t, new Point(c.X - t.Width / 2, c.Y - t.Height / 2));
            string sub = label == null ? (charging ? "\u26A1" : "%") : label + (charging ? " \u26A1" : "");
            var l = Fmt(sub, TextReg, 10.5, Gray, dpi, 50);
            dc.DrawText(l, new Point(c.X - l.Width / 2, c.Y + r + 4));
        }

        static void Ring(DrawingContext dc, Point c, double r, double th, double frac, Brush color)
        {
            var track = new Pen(Track, th);
            track.Freeze();
            dc.DrawEllipse(null, track, c, r, r);
            frac = Math.Clamp(frac, 0, 1);
            if (frac <= 0.001) return;
            var pen = new Pen(color, th) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            if (frac >= 0.999) { dc.DrawEllipse(null, pen, c, r, r); return; }
            double a = frac * Math.PI * 2;
            var start = new Point(c.X, c.Y - r);
            var end = new Point(c.X + r * Math.Sin(a), c.Y - r * Math.Cos(a));
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(start, false, false);
                ctx.ArcTo(end, new Size(r, r), 0, frac > 0.5, SweepDirection.Clockwise, true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }

        void DrawLow(DrawingContext dc, Rect pill, double dpi)
        {
            double r = 24;
            var c = new Point(pill.X + 18 + r, pill.Y + pill.Height / 2);
            Brush col = _lowCrit ? Red : Orange;
            Ring(dc, c, r, 4, _lowPct / 100.0, col);
            var g = Fmt(_lowGlyph ?? "\uE7F6", Glyphs, 17, White, dpi, 40);
            dc.DrawText(g, new Point(c.X - g.Width / 2, c.Y - g.Height / 2));
            double tx = c.X + r + 14, tw = pill.Right - 18 - tx;
            var name = Fmt(_lowName ?? "", Text, 15, White, dpi, tw);
            var st = Fmt(string.Format(Loc.T(_lowCrit ? "island.low.crit" : "island.low.text"), _lowPct), Text, 12.5, col, dpi, tw);
            double top = pill.Y + (pill.Height - name.Height - st.Height) / 2;
            dc.DrawText(name, new Point(tx, top));
            dc.DrawText(st, new Point(tx, top + name.Height + 1));
        }

        void DrawShot(DrawingContext dc, Rect pill, double dpi)
        {
            double h = pill.Height - 24;
            double w = _shot != null ? Math.Min(130, h * _shot.PixelWidth / Math.Max(1.0, _shot.PixelHeight)) : h;
            var r = new Rect(pill.X + 14, pill.Y + 12, Math.Max(20, w), h);
            dc.DrawRoundedRectangle(CardBg, null, r, 10, 10);
            if (_shot != null)
            {
                dc.PushClip(new RectangleGeometry(r, 10, 10));
                dc.DrawImage(_shot, r);
                dc.Pop();
            }
            double tx = r.Right + 14, tw = pill.Right - 18 - tx;
            var t = Fmt(Loc.T(_shotPath != null ? "island.shot.saved" : "island.shot.copied"), Text, 15, White, dpi, tw);
            var st = Fmt(Loc.T(_shotPath != null ? "island.shot.open" : "island.shot.clip"), TextReg, 12.5, Gray, dpi, tw);
            double top = pill.Y + (pill.Height - t.Height - st.Height) / 2;
            dc.DrawText(t, new Point(tx, top));
            dc.DrawText(st, new Point(tx, top + t.Height + 2));
        }

        void DrawPick(DrawingContext dc, Rect pill, double dpi)
        {
            double cy = pill.Y + pill.Height / 2;
            var g = Fmt("\uE916", Glyphs, 16, Orange, dpi, 40);
            dc.DrawText(g, new Point(pill.X + 16, cy - g.Height / 2));
            var big = Fmt(string.Format(Loc.T("island.timer.minutes"), _pickMin), Text, 16, White, dpi, 120);
            dc.DrawText(big, new Point(pill.X + 44, cy - big.Height / 2));
            var hint = Fmt(Loc.T("island.timer.hint"), TextReg, 11.5, Gray, dpi, pill.Width - 60 - big.Width - 40);
            dc.DrawText(hint, new Point(pill.Right - 16 - hint.Width, cy - hint.Height / 2));
        }

        static string Clock(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            int sec = (int)Math.Ceiling(t.TotalSeconds);
            return sec >= 3600 ? $"{sec / 3600}:{sec / 60 % 60:00}:{sec % 60:00}" : $"{sec / 60}:{sec % 60:00}";
        }

        void DrawTimerCompact(DrawingContext dc, Rect pill, double dpi)
        {
            double cy = pill.Y + pill.Height / 2;
            Brush col = _timerPaused ? Gray : Orange;
            // Слева — маленькое кольцо оставшегося времени, справа — цифры
            double r = Math.Max(6, pill.Height / 2 - 8);
            double frac = _timerTotal > 0 ? TimerLeft.TotalSeconds / _timerTotal : 0;
            Ring(dc, new Point(pill.X + 12 + r, cy), r, 2.4, frac, col);
            DrawTimerText(dc, pill, dpi, col);
        }

        void DrawTimerText(DrawingContext dc, Rect pill, double dpi, Brush col)
        {
            double cy = pill.Y + pill.Height / 2;
            var t = Fmt(Clock(TimerLeft), Text, Math.Min(15, pill.Height * 0.48), col, dpi, 90);
            dc.DrawText(t, new Point(pill.Right - 14 - t.Width, cy - t.Height / 2));
        }

        void DrawTimerDone(DrawingContext dc, Rect pill, double dpi)
        {
            double r = 22;
            var c = new Point(pill.X + 18 + r, pill.Y + pill.Height / 2);
            double pulse = 0.5 + 0.5 * Math.Sin(_time * 6);
            var glow = new SolidColorBrush(Color.FromArgb((byte)(40 + 60 * pulse), 0xFF, 0x9F, 0x0A));
            glow.Freeze();
            dc.DrawEllipse(glow, null, c, r + 3 + 3 * pulse, r + 3 + 3 * pulse);
            dc.DrawEllipse(Orange, null, c, r, r);
            var g = Fmt("\uE916", Glyphs, 18, Black, dpi, 40);
            dc.DrawText(g, new Point(c.X - g.Width / 2, c.Y - g.Height / 2));
            double tx = c.X + r + 14, tw = pill.Right - 18 - tx;
            var t = Fmt(Loc.T("island.timer"), Text, 15, White, dpi, tw);
            var st = Fmt(Loc.T("island.timer.done"), Text, 12.5, Orange, dpi, tw);
            double top = pill.Y + (pill.Height - t.Height - st.Height) / 2;
            dc.DrawText(t, new Point(tx, top));
            dc.DrawText(st, new Point(tx, top + t.Height + 1));
        }
    }
}
