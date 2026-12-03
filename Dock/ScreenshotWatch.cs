// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MizuEngine
{
    /// <summary>
    /// 0.12: скриншоты в Dynamic Island. Два источника:
    /// 1) файл появился в «Изображения → Снимки экрана» (Win+PrtScn, «Ножницы» с автосохранением);
    /// 2) «Ножницы» (Win+Shift+S) положили снимок в буфер обмена — по настройке сами сохраняем его в ту же папку.
    /// Чужие картинки в буфере (скопировал фото в браузере) не трогаем: смотрим, какая программа положила снимок.
    /// Всё живёт в потоке островка.
    /// </summary>
    internal sealed class ScreenshotWatch
    {
        readonly Settings _s;
        readonly Action<BitmapSource, string> _show;
        readonly Dispatcher _d;
        FileSystemWatcher _fsw;
        HwndSource _src;
        DateTime _lastFile = DateTime.MinValue, _lastClip = DateTime.MinValue;
        string _lastPath;

        static readonly HashSet<string> Snippers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SnippingTool", "ScreenClippingHost", "ScreenSketch", "ShareX", "Lightshot", "Greenshot", "Flameshot", "PicPick"
        };

        public ScreenshotWatch(Settings s, Dispatcher d, Action<BitmapSource, string> show)
        {
            _s = s;
            _d = d;
            _show = show;
        }

        public static string Folder
        {
            get
            {
                try
                {
                    if (SHGetKnownFolderPath(new Guid("b7bede81-df94-4682-a7d8-57a52620b86f"), 0, IntPtr.Zero, out IntPtr p) == 0)
                    {
                        string path = Marshal.PtrToStringUni(p);
                        Marshal.FreeCoTaskMem(p);
                        if (!string.IsNullOrEmpty(path)) return path;
                    }
                }
                catch { }
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
            }
        }

        public void Attach(IntPtr hwnd)
        {
            try
            {
                string dir = Folder;
                Directory.CreateDirectory(dir);
                _fsw = new FileSystemWatcher(dir) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName };
                _fsw.Filters.Add("*.png");
                _fsw.Filters.Add("*.jpg");
                _fsw.Created += (o, e) => _d.BeginInvoke(new Action(() => OnFile(e.FullPath)));
                _fsw.EnableRaisingEvents = true;
            }
            catch (Exception e) { Settings.Log(e); }
            try
            {
                _src = HwndSource.FromHwnd(hwnd);
                _src?.AddHook(Hook);
                AddClipboardFormatListener(hwnd);
            }
            catch (Exception e) { Settings.Log(e); }
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x031D) _d.BeginInvoke(new Action(OnClipboard), DispatcherPriority.Background);   // WM_CLIPBOARDUPDATE
            return IntPtr.Zero;
        }

        void OnFile(string path)
        {
            if (!_s.IslandShots) return;
            if (path == _lastPath) return;
            _lastPath = path;
            _lastFile = DateTime.UtcNow;
            // Снимок, который мы только что показали из буфера, «Ножницы» сохранили сами — просто запоминаем путь
            if ((DateTime.UtcNow - _lastClip).TotalSeconds < 4) { _pendingPath = path; return; }
            LoadAndShow(path, 0);
        }

        string _pendingPath;

        void LoadAndShow(string path, int attempt)
        {
            try
            {
                var bmp = new BitmapImage();
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 320;
                    bmp.StreamSource = fs;
                    bmp.EndInit();
                }
                bmp.Freeze();
                _show(bmp, path);
            }
            catch (IOException) when (attempt < 6)
            {
                // Файл ещё пишется — пробуем чуть позже
                var t = new DispatcherTimer(DispatcherPriority.Background, _d) { Interval = TimeSpan.FromMilliseconds(250) };
                t.Tick += (o, e) => { t.Stop(); LoadAndShow(path, attempt + 1); };
                t.Start();
            }
            catch (Exception e) { Settings.Log(e); }
        }

        void OnClipboard()
        {
            if (!_s.IslandShots) return;
            try
            {
                if (!FromSnipper() || !Clipboard.ContainsImage()) return;
                var img = Clipboard.GetImage();
                if (img == null) return;
                // Файл от того же снимка уже показали (Win+PrtScn сохраняет и кладёт в буфер одновременно)
                if ((DateTime.UtcNow - _lastFile).TotalSeconds < 3) return;
                _lastClip = DateTime.UtcNow;
                _pendingPath = null;
                var thumb = Thumb(img);
                _show(thumb, null);
                if (!_s.IslandShotsSave) return;
                // Даём «Ножницам» пару секунд сохранить снимок самим; не сохранили — сохраняем мы
                var t = new DispatcherTimer(DispatcherPriority.Background, _d) { Interval = TimeSpan.FromSeconds(2.5) };
                t.Tick += (o, e) =>
                {
                    t.Stop();
                    string path = _pendingPath ?? Save(img);
                    if (path != null) Shell.Island?.ShotSaved(path);
                };
                t.Start();
            }
            catch (Exception e) { Settings.Log(e); }
        }

        static BitmapSource Thumb(BitmapSource img)
        {
            double k = Math.Min(1, 320.0 / Math.Max(1, img.PixelWidth));
            BitmapSource t = k < 1 ? new TransformedBitmap(img, new System.Windows.Media.ScaleTransform(k, k)) : img;
            var w = new WriteableBitmap(t);
            w.Freeze();
            return w;
        }

        string Save(BitmapSource img)
        {
            try
            {
                string dir = Folder;
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "MizuEngine " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".png");
                _lastPath = path;   // наш же файл не покажем второй раз
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(img));
                using var fs = File.Create(path);
                enc.Save(fs);
                return path;
            }
            catch (Exception e) { Settings.Log(e); return null; }
        }

        /// <summary>Картинку в буфер положили «Ножницы» или другая программа для скриншотов.</summary>
        static bool FromSnipper()
        {
            IntPtr owner = GetClipboardOwner();
            if (owner == IntPtr.Zero) return false;
            DockNative.GetWindowThreadProcessId(owner, out uint pid);
            string exe = DockNative.ExePath(pid);
            if (string.IsNullOrEmpty(exe)) return false;
            return Snippers.Contains(Path.GetFileNameWithoutExtension(exe));
        }

        [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
    }
}
