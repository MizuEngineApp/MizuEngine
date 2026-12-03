// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace MizuEngine
{
    /// <summary>
    /// 0.12: громкость Windows для Dynamic Island. Узнаём об изменении громкости мгновенно (через Core Audio, без опроса),
    /// а по настройке «Прятать громкость Windows» сами обрабатываем клавиши громкости — тогда стандартная плашка Windows
    /// не появляется вовсе, а громкость показывает только островок.
    /// </summary>
    internal static class AudioVolume
    {
        /// <summary>Громкость (0..1) и «без звука». Вызывается из фонового потока.</summary>
        public static event Action<float, bool> Changed;

        static IMMDeviceEnumerator _enum;
        static IAudioEndpointVolume _vol;
        static VolumeCallback _cb;
        static DeviceCallback _devCb;
        static readonly object Lock = new object();
        static int _started;
        static Guid _ctx = Guid.NewGuid();

        public static bool Ready { get { lock (Lock) return _vol != null; } }

        public static void Start()
        {
            if (Interlocked.Exchange(ref _started, 1) == 1) return;
            // Всё про звук — в потоках пула (MTA): так объекты Core Audio можно звать из любого потока
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    _enum = (IMMDeviceEnumerator)new MMDeviceEnumeratorCo();
                    _devCb = new DeviceCallback();
                    _enum.RegisterEndpointNotificationCallback(_devCb);
                    Attach();
                }
                catch (Exception e) { Settings.Log(e); }
            });
        }

        /// <summary>Подписаться на громкость устройства вывода по умолчанию (и заново — когда его сменили, например подключили наушники).</summary>
        static void Attach()
        {
            lock (Lock)
            {
                try
                {
                    if (_vol != null && _cb != null) { try { _vol.UnregisterControlChangeNotify(_cb); } catch { } }
                    _vol = null;
                    if (_enum == null || _enum.GetDefaultAudioEndpoint(0, 1, out var dev) != 0 || dev == null) return;   // eRender, eMultimedia
                    var iid = typeof(IAudioEndpointVolume).GUID;
                    if (dev.Activate(ref iid, 0x17, IntPtr.Zero, out object o) != 0 || o is not IAudioEndpointVolume v) return;   // CLSCTX_ALL
                    _cb ??= new VolumeCallback();
                    v.RegisterControlChangeNotify(_cb);
                    _vol = v;
                }
                catch (Exception e) { Settings.Log(e); _vol = null; }
            }
        }

        public static (float level, bool muted) Get()
        {
            lock (Lock)
            {
                if (_vol == null) return (0, false);
                try { _vol.GetMasterVolumeLevelScalar(out float l); _vol.GetMute(out bool m); return (l, m); }
                catch { return (0, false); }
            }
        }

        /// <summary>Клавиши громкости (когда плашку Windows прячем): шаг 2%, как у Windows. Громче — снимает «без звука».</summary>
        public static void Step(int dir)
        {
            lock (Lock)
            {
                if (_vol == null) return;
                try
                {
                    _vol.GetMasterVolumeLevelScalar(out float l);
                    float n = Math.Clamp((float)Math.Round((l + dir * 0.02f) * 50) / 50f, 0f, 1f);
                    if (dir > 0) { _vol.GetMute(out bool m); if (m) _vol.SetMute(false, ref _ctx); }
                    _vol.SetMasterVolumeLevelScalar(n, ref _ctx);
                    if (Math.Abs(n - l) < 0.001f) Changed?.Invoke(n, false);   // упёрлись в 0 или 100 — островок всё равно покажем
                }
                catch (Exception e) { Settings.Log(e); }
            }
        }

        public static void ToggleMute()
        {
            lock (Lock)
            {
                if (_vol == null) return;
                try { _vol.GetMute(out bool m); _vol.SetMute(!m, ref _ctx); }
                catch (Exception e) { Settings.Log(e); }
            }
        }

        static void Fire(IntPtr data)
        {
            try
            {
                if (data == IntPtr.Zero) return;
                bool muted = Marshal.ReadInt32(data, 16) != 0;
                float level = BitConverter.Int32BitsToSingle(Marshal.ReadInt32(data, 20));
                Changed?.Invoke(level, muted);
            }
            catch (Exception e) { Settings.Log(e); }
        }

        // ================== Core Audio ==================

        [ComVisible(true)]
        sealed class VolumeCallback : IAudioEndpointVolumeCallback
        {
            public int OnNotify(IntPtr data) { Fire(data); return 0; }
        }

        [ComVisible(true)]
        sealed class DeviceCallback : IMMNotificationClient
        {
            public int OnDeviceStateChanged(string id, int state) => 0;
            public int OnDeviceAdded(string id) => 0;
            public int OnDeviceRemoved(string id) => 0;
            public int OnDefaultDeviceChanged(int flow, int role, string id)
            {
                if (flow == 0 && role == 1) ThreadPool.QueueUserWorkItem(_ => Attach());
                return 0;
            }
            public int OnPropertyValueChanged(string id, PropKey key) => 0;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct PropKey { public Guid Fmt; public int Pid; }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class MMDeviceEnumeratorCo { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr prm, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
            [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out int state);
        }

        [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IMMNotificationClient
        {
            [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, int state);
            [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PropKey key);
        }

        [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IAudioEndpointVolumeCallback
        {
            [PreserveSig] int OnNotify(IntPtr data);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback cb);
            [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback cb);
            [PreserveSig] int GetChannelCount(out uint n);
            [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
            [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
            [PreserveSig] int GetMasterVolumeLevel(out float db);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
            [PreserveSig] int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
            [PreserveSig] int GetChannelVolumeLevel(uint ch, out float db);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
            [PreserveSig] int GetVolumeStepInfo(out uint step, out uint count);
            [PreserveSig] int VolumeStepUp(ref Guid ctx);
            [PreserveSig] int VolumeStepDown(ref Guid ctx);
            [PreserveSig] int QueryHardwareSupport(out uint mask);
            [PreserveSig] int GetVolumeRange(out float min, out float max, out float inc);
        }
    }

    /// <summary>
    /// 0.12: «Прятать громкость Windows». Клавиши громкости перехватываем в своём маленьком потоке (как хук мыши в Shell)
    /// и меняем громкость сами — Windows свою плашку не показывает, громкость видна только в островке.
    /// Если звук почему-то недоступен — клавиши пропускаем дальше, как будто нас нет.
    /// </summary>
    internal static class VolumeKeys
    {
        delegate IntPtr LowLevelKeyboardProc(int code, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct KBDLLHOOKSTRUCT { public uint vk, scan, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y, priv; }
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, LowLevelKeyboardProc fn, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread, uint msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        static LowLevelKeyboardProc _proc;
        static Thread _thread;
        static uint _tid;

        public static bool Running => _thread != null;

        public static void Set(bool on)
        {
            if (on) Start(); else Stop();
        }

        static void Start()
        {
            if (_thread != null) return;
            AudioVolume.Start();
            _proc ??= OnKey;
            var th = new Thread(() =>
            {
                _tid = GetCurrentThreadId();
                IntPtr hook = SetWindowsHookEx(13, _proc, GetModuleHandle(null), 0);   // WH_KEYBOARD_LL
                if (hook == IntPtr.Zero) return;
                while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
                UnhookWindowsHookEx(hook);
            })
            { IsBackground = true, Name = "MizuEngine volume keys", Priority = ThreadPriority.AboveNormal };
            _thread = th;
            th.Start();
        }

        static void Stop()
        {
            if (_thread == null) return;
            PostThreadMessage(_tid, 0x0012, IntPtr.Zero, IntPtr.Zero);   // WM_QUIT
            _thread = null;
        }

        static IntPtr OnKey(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0 && AudioVolume.Ready)
            {
                try
                {
                    uint vk = (uint)Marshal.ReadInt32(l);
                    if (vk == 0xAD || vk == 0xAE || vk == 0xAF)   // VK_VOLUME_MUTE / DOWN / UP
                    {
                        int msg = (int)w.ToInt64();
                        if (msg == 0x0100 || msg == 0x0104)   // WM_KEYDOWN / WM_SYSKEYDOWN (с автоповтором — громкость едет, пока держишь)
                        {
                            if (vk == 0xAD) ThreadPool.QueueUserWorkItem(_ => AudioVolume.ToggleMute());
                            else { int dir = vk == 0xAF ? 1 : -1; ThreadPool.QueueUserWorkItem(_ => AudioVolume.Step(dir)); }
                        }
                        return new IntPtr(1);   // Windows эту клавишу не видит — и свою плашку не показывает
                    }
                }
                catch { }
            }
            return CallNextHookEx(IntPtr.Zero, code, w, l);
        }
    }
}
