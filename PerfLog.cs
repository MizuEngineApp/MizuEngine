// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MizuEngine
{
    /// <summary>
    /// «Журнал нагрузки» (Настройки → Данные). Раз в 10 секунд пишет в %AppData%\MizuEngine\perf.log:
    /// сколько процессора за эти 10 с взяли MizuEngine, сторож и вся система; какие наши потоки были заняты;
    /// сколько кадров нарисовали эффекты и Dynamic Island; сколько событий мыши прошло через хук; память и сборки мусора.
    /// Если вся система загружена на 60%+ — ещё и 5 самых прожорливых программ (видно, MizuEngine это или кто-то другой).
    /// Отдельно (всегда, даже когда журнал выключен — это редкие строки) пишутся запуски программы и причины,
    /// по которым открывалось главное окно, — чтобы найти, кто забирает фокус.
    /// Работает в фоновом потоке таймера и почти ничего не стоит.
    /// </summary>
    internal static class PerfLog
    {
        // Счётчики за 10 секунд (увеличиваются в своих потоках, обнуляются при записи; точность ±1 не важна)
        public static int SnowFrames, IslandFrames, MouseEvents;

        /// <summary>PID процесса-сторожа (ставит Watchdog.Start).</summary>
        public static int WatchdogPid;

        /// <summary>Состояние окна для журнала: «трей», «окно активно», «окно в фоне», «свёрнуто» (ставит Program).</summary>
        public static volatile string WindowState = "трей";

        public static bool Enabled => _s?.PerfLogOn == true;

        static readonly ConcurrentDictionary<int, string> Names = new ConcurrentDictionary<int, string>();
        static readonly object FileLock = new object();
        static Settings _s;
        static Timer _timer;
        static int _busy;

        // Предыдущий замер
        static long _wall;
        static TimeSpan _cpu, _wdCpu;
        static long _sysIdle, _sysKernel, _sysUser;
        static int _gc0, _gc1, _gc2;
        static Dictionary<int, TimeSpan> _threads = new Dictionary<int, TimeSpan>();

        static string FilePath => Path.Combine(Settings.Folder, "perf.log");
        public static string LogPath => FilePath;

        /// <summary>Подписать текущий поток (вызывать из самого потока): в журнале будет его имя, а не номер.</summary>
        public static void NameThread(string name)
        {
            try { Names[(int)GetCurrentThreadId()] = name; } catch { }
        }

        public static void Start(Settings s)
        {
            _s = s;
            Apply();
        }

        /// <summary>Включить/выключить по настройке (после переключателя в «Настройки → Данные»).</summary>
        public static void Apply()
        {
            bool on = Enabled;
            if (on && _timer == null)
            {
                Baseline();
                _timer = new Timer(_ => Sample(), null, 10000, 10000);
                Event($"журнал нагрузки включён · MizuEngine {Updater.Current} · {Environment.ProcessorCount} потоков ЦП");
            }
            else if (!on && _timer != null)
            {
                _timer.Dispose();
                _timer = null;
                Event("журнал нагрузки выключен");
            }
        }

        /// <summary>Редкое событие (запуск, открытие окна) — пишется всегда.</summary>
        public static void Event(string text) => Write($"{DateTime.Now:dd.MM HH:mm:ss}  • {text}");

        // ================== замер ==================

        static void Baseline()
        {
            try
            {
                using var p = Process.GetCurrentProcess();
                _wall = Stopwatch.GetTimestamp();
                _cpu = p.TotalProcessorTime;
                _threads = ThreadTimes(p);
                _wdCpu = WatchdogCpu();
                GetSystemTimes(out _sysIdle, out _sysKernel, out _sysUser);
                _gc0 = GC.CollectionCount(0); _gc1 = GC.CollectionCount(1); _gc2 = GC.CollectionCount(2);
            }
            catch { }
        }

        static void Sample()
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            try
            {
                using var p = Process.GetCurrentProcess();
                long wall = Stopwatch.GetTimestamp();
                double sec = Math.Max(0.001, (wall - _wall) / (double)Stopwatch.Frequency);
                TimeSpan cpu = p.TotalProcessorTime, wd = WatchdogCpu();
                var threads = ThreadTimes(p);
                GetSystemTimes(out long idle, out long kernel, out long user);
                int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
                int cores = Environment.ProcessorCount;

                double used = (cpu - _cpu).TotalSeconds;
                double wdUsed = Math.Max(0, (wd - _wdCpu).TotalSeconds);
                long dIdle = idle - _sysIdle, dTotal = (kernel - _sysKernel) + (user - _sysUser);   // kernel уже включает idle
                double sysPct = dTotal > 0 ? 100.0 * (dTotal - dIdle) / dTotal : 0;

                // По потокам: наши (с именами) отдельно, остальные (пул .NET, сборщик мусора, отрисовка WPF) — вместе
                var named = new Dictionary<string, double>();
                double other = 0;
                foreach (var kv in threads)
                {
                    _threads.TryGetValue(kv.Key, out var before);
                    double d = Math.Max(0, (kv.Value - before).TotalSeconds);
                    if (Names.TryGetValue(kv.Key, out string n)) named[n] = (named.TryGetValue(n, out double x) ? x : 0) + d;
                    else other += d;
                }

                int snow = Interlocked.Exchange(ref SnowFrames, 0);
                int island = Interlocked.Exchange(ref IslandFrames, 0);
                int mouse = Interlocked.Exchange(ref MouseEvents, 0);
                long silent = HangWatch.SilentMs;

                var sb = new StringBuilder();
                double pct = 100.0 * used / (sec * cores);
                sb.Append($"{DateTime.Now:dd.MM HH:mm:ss}  {(pct >= 5 ? "⚠ " : "")}{WindowState,-12} ");
                sb.Append($"ЦП: MizuEngine {pct:0.0}% ({used:0.00} с за {sec:0} с = {100 * used / sec:0}% одного ядра)");
                if (WatchdogPid > 0) sb.Append($" · сторож {100.0 * wdUsed / (sec * cores):0.0}%");
                sb.Append($" · вся система {sysPct:0}%");
                sb.Append(" | потоки: ");
                sb.Append(string.Join(" · ", named.OrderByDescending(x => x.Value).Select(x => $"{x.Key} {x.Value:0.00} с")));
                sb.Append($"{(named.Count > 0 ? " · " : "")}прочие {other:0.00} с");
                sb.Append($" | кадры: эффекты {snow}, Island {island} · хук мыши {mouse} соб.");
                sb.Append($" | память {p.WorkingSet64 >> 20} МБ (своя {p.PrivateMemorySize64 >> 20} МБ) · куча {GC.GetTotalMemory(false) >> 20} МБ · GC {g0 - _gc0}/{g1 - _gc1}/{g2 - _gc2}");
                if (silent > 1500) sb.Append($" | главный поток не отвечает {silent / 1000.0:0.0} с");
                Write(sb.ToString());

                _wall = wall; _cpu = cpu; _wdCpu = wd; _threads = threads;
                _sysIdle = idle; _sysKernel = kernel; _sysUser = user;
                _gc0 = g0; _gc1 = g1; _gc2 = g2;

                // Вся система загружена — кто именно? (замер 1 с в этом же фоновом потоке)
                if (sysPct >= 60) Write("    ↳ больше всех ЦП сейчас: " + TopProcesses(cores));
            }
            catch (Exception e) { Write("    ошибка замера: " + e.Message); }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }

        static Dictionary<int, TimeSpan> ThreadTimes(Process p)
        {
            var d = new Dictionary<int, TimeSpan>();
            try
            {
                foreach (ProcessThread t in p.Threads)
                {
                    try { d[t.Id] = t.TotalProcessorTime; } catch { }   // поток мог уже завершиться
                    finally { t.Dispose(); }
                }
            }
            catch { }
            return d;
        }

        static TimeSpan WatchdogCpu()
        {
            if (WatchdogPid <= 0) return TimeSpan.Zero;
            try { using var w = Process.GetProcessById(WatchdogPid); return w.TotalProcessorTime; }
            catch { return TimeSpan.Zero; }
        }

        /// <summary>5 программ, которые за 1 секунду взяли больше всего процессора (в % от всего ЦП).</summary>
        static string TopProcesses(int cores)
        {
            var before = Snapshot();
            Thread.Sleep(1000);
            var after = Snapshot();
            var top = after.Select(kv =>
                {
                    before.TryGetValue(kv.Key, out var b);
                    return (name: kv.Value.name, d: b.name == kv.Value.name ? (kv.Value.cpu - b.cpu).TotalSeconds : 0);
                })
                .GroupBy(x => x.name).Select(g => (name: g.Key, d: g.Sum(x => x.d)))
                .Where(x => x.d > 0.01).OrderByDescending(x => x.d).Take(5)
                .Select(x => $"{x.name} {100 * x.d / cores:0}%");
            string s = string.Join(", ", top);
            return s.Length == 0 ? "(не удалось узнать — нет прав)" : s;
        }

        static Dictionary<int, (string name, TimeSpan cpu)> Snapshot()
        {
            var d = new Dictionary<int, (string, TimeSpan)>();
            foreach (var p in Process.GetProcesses())
            {
                try { d[p.Id] = (p.ProcessName, p.TotalProcessorTime); } catch { }   // системные процессы без прав — пропускаем
                finally { p.Dispose(); }
            }
            return d;
        }

        // ================== файл ==================

        static void Write(string line)
        {
            try
            {
                lock (FileLock)
                {
                    Directory.CreateDirectory(Settings.Folder);
                    // Не растёт бесконечно: больше 1 МБ — старый уходит в perf.old.log
                    try { if (System.IO.File.Exists(FilePath) && new FileInfo(FilePath).Length > 1024 * 1024) System.IO.File.Move(FilePath, Path.Combine(Settings.Folder, "perf.old.log"), true); } catch { }
                    System.IO.File.AppendAllText(FilePath, line + "\n");
                }
            }
            catch { }
        }

        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    }
}
