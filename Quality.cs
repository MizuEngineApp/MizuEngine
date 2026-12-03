// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Media;
using Microsoft.Win32;

namespace MizuEngine
{
    /// <summary>Класс компьютера: от «картошки» до мощного. По нему MizuEngine сам выбирает качество.</summary>
    internal enum DeviceClass { Potato = 0, Low = 1, Medium = 2, High = 3 }

    /// <summary>
    /// 0.12: характеристики компьютера. Всё читается быстро (реестр и функции Windows, без WMI), один раз при запуске.
    /// </summary>
    internal static class DeviceProfile
    {
        public static string Cpu { get; private set; } = "?";
        public static int Threads { get; private set; } = Environment.ProcessorCount;
        public static long RamMb { get; private set; }
        public static string Gpu { get; private set; } = "?";
        public static long VramMb { get; private set; }
        public static bool IntegratedGpu { get; private set; }
        public static int RefreshHz { get; private set; } = 60;
        public static int RenderTier { get; private set; } = 2;   // WPF: 2 — видеокарта рисует всё, 1 — частично, 0 — процессор
        public static string Os { get; private set; } = "";
        public static bool Laptop => SystemInfoBattery.Present;
        public static DeviceClass Class { get; private set; } = DeviceClass.Medium;
        static bool _done;

        public static void Detect()
        {
            if (_done) return;
            _done = true;
            try { Cpu = Clean(Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "?") as string) ?? "?"; } catch { }
            try
            {
                var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
                if (GlobalMemoryStatusEx(ref m)) RamMb = (long)(m.ullTotalPhys >> 20);
            }
            catch { }
            try { RenderTier = RenderCapability.Tier >> 16; } catch { }
            try { RefreshHz = PrimaryRefresh(); } catch { }
            try { DetectGpu(); } catch { }
            try
            {
                var v = Environment.OSVersion.Version;
                Os = (v.Build >= 22000 ? "Windows 11" : "Windows 10") + $" ({v.Build})";
            }
            catch { }
            Class = Classify();
        }

        /// <summary>
        /// «Картошка»: до 4 ГБ памяти, 2 потока или Windows рисует окна процессором.
        /// Слабый: встроенная графика и до 8 ГБ, или до 4 потоков. Средний: остальная встроенная графика.
        /// Мощный: отдельная видеокарта от 2 ГБ, от 6 потоков и от 8 ГБ памяти.
        /// </summary>
        static DeviceClass Classify()
        {
            long ram = RamMb > 0 ? RamMb : 8192;
            if (ram <= 4700 || Threads <= 2 || RenderTier < 2) return DeviceClass.Potato;
            if (Threads <= 4 || (IntegratedGpu && ram <= 8700)) return DeviceClass.Low;
            if (IntegratedGpu || VramMb > 0 && VramMb < 1900 || ram < 7500) return DeviceClass.Medium;
            return Threads >= 6 ? DeviceClass.High : DeviceClass.Medium;
        }

        static string Clean(string s) => s == null ? null : System.Text.RegularExpressions.Regex.Replace(s.Trim(), @"\s+", " ");

        static void DetectGpu()
        {
            // Видеокарта, на которой главный монитор
            var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            string primary = null;
            for (uint i = 0; EnumDisplayDevices(null, i, ref dd, 0); i++)
            {
                if ((dd.StateFlags & 4) != 0) { primary = dd.DeviceString; break; }   // DISPLAY_DEVICE_PRIMARY_DEVICE
                dd.cb = Marshal.SizeOf<DISPLAY_DEVICE>();
            }
            // Память видеокарты — из драйвера в реестре (там же, где её видит «Диспетчер устройств»)
            long best = 0; string bestName = null;
            using (var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
            {
                if (cls != null)
                    foreach (var sub in cls.GetSubKeyNames())
                    {
                        if (sub.Length != 4) continue;
                        try
                        {
                            using var k = cls.OpenSubKey(sub);
                            string desc = k?.GetValue("DriverDesc") as string;
                            if (string.IsNullOrEmpty(desc)) continue;
                            long mem = 0;
                            object q = k.GetValue("HardwareInformation.qwMemorySize");
                            if (q is long l) mem = l;
                            else if (q is byte[] qb && qb.Length >= 8) mem = BitConverter.ToInt64(qb, 0);
                            if (mem <= 0)
                            {
                                object d = k.GetValue("HardwareInformation.MemorySize");
                                if (d is int di) mem = (uint)di;
                                else if (d is byte[] db && db.Length >= 4) mem = BitConverter.ToUInt32(db, 0);
                            }
                            bool isPrimary = primary != null && desc.Equals(primary, StringComparison.OrdinalIgnoreCase);
                            if (isPrimary || mem > best) { best = Math.Max(best, mem); if (isPrimary || bestName == null) bestName = desc; if (isPrimary) { best = mem; break; } }
                        }
                        catch { }
                    }
            }
            Gpu = Clean(primary ?? bestName) ?? "?";
            VramMb = best >> 20;
            IntegratedGpu = LooksIntegrated(Gpu, VramMb);
        }

        static bool LooksIntegrated(string g, long vram)
        {
            string s = g.ToLowerInvariant();
            if (s.Contains("intel") && !s.Contains("arc")) return true;                      // Intel HD/UHD/Iris
            if (s.Contains("radeon(tm) graphics") || s.Contains("radeon graphics") || s.Contains("vega") && !s.Contains("rx ")) return true;   // встройка Ryzen
            if (s.Contains("microsoft basic") || s.Contains("basic render")) return true;   // без драйвера — рисует процессор
            return vram > 0 && vram < 700;
        }

        static int PrimaryRefresh()
        {
            var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
            return EnumDisplaySettings(null, -1, ref dm) && dm.dmDisplayFrequency > 1 ? dm.dmDisplayFrequency : 60;   // ENUM_CURRENT_SETTINGS
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string device, uint num, ref DISPLAY_DEVICE dd, uint flags);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);
    }

    /// <summary>
    /// 0.12: качество графики. «Авто» — по классу компьютера; можно выбрать вручную и отдельно поменять кадры,
    /// количество частиц и размытие (Настройки → Производительность). Всё, что рисует MizuEngine
    /// (эффекты, искры, Dynamic Island, анимации окна), берёт цифры отсюда.
    /// </summary>
    internal static class Quality
    {
        static Settings _s;

        public static void Init(Settings s)
        {
            _s = s;
            DeviceProfile.Detect();
            Recalc();
        }

        /// <summary>Профиль, который сейчас действует (Авто → по компьютеру).</summary>
        public static DeviceClass Level { get; private set; } = DeviceClass.Medium;

        /// <summary>Кадров в секунду для эффектов, искр и Dynamic Island.</summary>
        public static int Fps { get; private set; } = 60;

        /// <summary>Множитель количества частиц (1 — как задумано).</summary>
        public static double Particles { get; private set; } = 1;

        /// <summary>Размытие стекла (Acrylic) и под доком.</summary>
        public static bool Blur { get; private set; } = true;

        /// <summary>Тяжёлые эффекты (сияние, «цифровой дождь», метель) рисуются через кадр.</summary>
        public static bool HalfRateHeavy => Level <= DeviceClass.Medium;

        /// <summary>Минимальный промежуток между кадрами (с учётом эко-режима: тогда не чаще 30).</summary>
        public static double MinFrame => 1.0 / (Eco.On ? Math.Min(30, Fps) : Fps) - 0.0008;

        public static event Action Changed;

        public static string Mode => _s?.QualityMode ?? "auto";

        public static void Recalc()
        {
            string mode = _s?.QualityMode ?? "auto";
            Level = mode switch
            {
                "max" => DeviceClass.High,
                "balanced" => DeviceClass.Medium,
                "light" => DeviceClass.Low,
                "potato" => DeviceClass.Potato,
                _ => DeviceProfile.Class,
            };
            int hz = Math.Max(30, DeviceProfile.RefreshHz);
            int auto = Level switch
            {
                DeviceClass.Potato => 30,
                DeviceClass.Low => 60,
                DeviceClass.Medium => 60,
                _ => Math.Min(hz, 120),   // мощный: плавнее, до 120 кадров (на 60 Гц мониторе — 60)
            };
            int want = _s?.FpsLimit ?? 0;
            Fps = want > 0 ? Math.Clamp(want, 20, 240) : auto;
            if (Fps > hz && want == 0) Fps = hz;

            int pct = _s?.ParticlesPct ?? 0;
            Particles = pct > 0 ? Math.Clamp(pct / 100.0, 0.2, 1.5) : Level switch
            {
                DeviceClass.Potato => 0.4,
                DeviceClass.Low => 0.65,
                DeviceClass.Medium => 0.85,
                _ => 1.0,
            };

            string blur = _s?.BlurMode ?? "auto";
            Blur = blur == "on" || blur != "off" && Level >= DeviceClass.Medium;
            try { Changed?.Invoke(); } catch (Exception e) { Settings.Log(e); }
        }

        /// <summary>
        /// Частота кадров анимаций интерфейса WPF (переходы страниц, кнопки). Ставится один раз при запуске —
        /// поэтому смена кадров для интерфейса действует после перезапуска (эффекты и Island — сразу).
        /// </summary>
        public static void ApplyUiFrameRate()
        {
            try
            {
                int fps = Math.Clamp(Fps, 30, 144);
                System.Windows.Media.Animation.Timeline.DesiredFrameRateProperty.OverrideMetadata(
                    typeof(System.Windows.Media.Animation.Timeline), new System.Windows.FrameworkPropertyMetadata { DefaultValue = fps });
            }
            catch (Exception e) { Settings.Log(e); }
        }
    }
}
