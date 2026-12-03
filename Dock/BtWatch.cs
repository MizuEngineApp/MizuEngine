// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Enumeration;

namespace MizuEngine
{
    /// <summary>
    /// 0.12: «Наушники подключены» в Dynamic Island. Следим за сопряжёнными Bluetooth-устройствами: как только какое-то
    /// подключилось — островок показывает карточку с названием и зарядом. У AirPods заряд каждого наушника и кейса
    /// берём из их Bluetooth-объявлений (как это делает iPhone) — только пока карточка на экране, потом слушать перестаём.
    /// </summary>
    internal static class BtWatch
    {
        public sealed class Pods { public int Left = -1, Right = -1, Case = -1; public bool LeftCharging, RightCharging, CaseCharging; }

        /// <summary>Устройство подключилось: имя и тип (headphones / mouse / keyboard / other). Из фонового потока.</summary>
        public static event Action<string, string> Connected;
        /// <summary>Пришли заряды AirPods (левый, правый, кейс). Из фонового потока.</summary>
        public static event Action<Pods> PodsBattery;

        static DeviceWatcher _watcher;
        static readonly Dictionary<string, bool> _state = new Dictionary<string, bool>();
        static readonly Dictionary<string, string> _names = new Dictionary<string, string>();
        static bool _ready;
        static int _started;

        public static void Start()
        {
            if (Interlocked.Exchange(ref _started, 1) == 1) return;
            try
            {
                string sel = BluetoothDevice.GetDeviceSelectorFromPairingState(true);
                _watcher = DeviceInformation.CreateWatcher(sel, new[] { "System.Devices.Aep.IsConnected" }, DeviceInformationKind.AssociationEndpoint);
                _watcher.Added += (w, d) => Track(d.Id, d.Name, d.Properties);
                _watcher.Updated += (w, u) => Track(u.Id, null, u.Properties);
                _watcher.Removed += (w, u) => { lock (_state) _state.Remove(u.Id); };
                _watcher.EnumerationCompleted += (w, o) => { _ready = true; };
                _watcher.Start();
            }
            catch (Exception e) { Settings.Log(e); }
        }

        static void Track(string id, string name, IReadOnlyDictionary<string, object> props)
        {
            try
            {
                if (props == null || !props.TryGetValue("System.Devices.Aep.IsConnected", out var v) || v is not bool now) return;
                bool was;
                lock (_state)
                {
                    if (!string.IsNullOrEmpty(name)) _names[id] = name;
                    was = _state.TryGetValue(id, out bool w) && w;
                    _state[id] = now;
                }
                // Сразу после запуска программы — это не «подключили», а «уже было подключено»
                if (!now || was || !_ready) return;
                _ = Announce(id);
            }
            catch (Exception e) { Settings.Log(e); }
        }

        static async Task Announce(string id)
        {
            string name;
            lock (_state) _names.TryGetValue(id, out name);
            string kind = "other";
            try
            {
                using var dev = await BluetoothDevice.FromIdAsync(id);
                if (dev != null)
                {
                    if (string.IsNullOrEmpty(name)) name = dev.Name;
                    var major = dev.ClassOfDevice.MajorClass;
                    if (major == BluetoothMajorClass.AudioVideo) kind = "headphones";
                    else if (major == BluetoothMajorClass.Peripheral)
                    {
                        // Клавиатура и мышь в Bluetooth записаны отдельными битами класса устройства (6 и 7)
                        uint raw = dev.ClassOfDevice.RawValue;
                        uint kp = raw & 0xC0, sub = (raw >> 2) & 0x0F;
                        kind = kp == 0x40 ? "keyboard" : kp == 0x80 || kp == 0xC0 ? "mouse"
                             : sub == 0x01 || sub == 0x02 ? "gamepad" : "other";
                    }
                }
            }
            catch { }
            if (string.IsNullOrEmpty(name)) return;
            if (kind == "other" && LooksLikeHeadphones(name)) kind = "headphones";
            Connected?.Invoke(name, kind);
            DeviceBattery.PollSoon();
            if (kind == "headphones" && name.IndexOf("AirPods", StringComparison.OrdinalIgnoreCase) >= 0) ListenPods(TimeSpan.FromSeconds(15));
        }

        static bool LooksLikeHeadphones(string n) =>
            new[] { "buds", "pods", "headphone", "headset", "wh-", "wf-", "earphone", "наушник", "jbl", "beats", "galaxy buds", "freebuds", "airdots" }
                .Any(k => n.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0);

        // ================== AirPods: заряд каждого наушника и кейса ==================

        static BluetoothLEAdvertisementWatcher _ble;
        static Timer _bleStop;

        /// <summary>Послушать объявления AirPods (они рассылают заряд каждые ~100 мс, пока кейс открыт или наушники в ушах).</summary>
        public static void ListenPods(TimeSpan time)
        {
            try
            {
                if (_ble == null)
                {
                    _ble = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Passive };
                    _ble.Received += OnAdvert;
                }
                if (_ble.Status != BluetoothLEAdvertisementWatcherStatus.Started) _ble.Start();
                _bleStop?.Dispose();
                _bleStop = new Timer(_ => { try { _ble?.Stop(); } catch { } }, null, time, Timeout.InfiniteTimeSpan);
            }
            catch (Exception e) { Settings.Log(e); }
        }

        static DateTime _lastPods;

        static void OnAdvert(BluetoothLEAdvertisementWatcher w, BluetoothLEAdvertisementReceivedEventArgs a)
        {
            try
            {
                if (a.RawSignalStrengthInDBm < -65) return;   // чужие AirPods в соседней комнате — мимо
                foreach (var md in a.Advertisement.ManufacturerData)
                {
                    if (md.CompanyId != 0x004C) continue;    // Apple
                    var b = new byte[md.Data.Length];
                    using (var r = Windows.Storage.Streams.DataReader.FromBuffer(md.Data)) r.ReadBytes(b);
                    var p = Parse(b);
                    if (p == null) continue;
                    if ((DateTime.UtcNow - _lastPods).TotalMilliseconds < 800) return;
                    _lastPods = DateTime.UtcNow;
                    PodsBattery?.Invoke(p);
                    return;
                }
            }
            catch { }
        }

        /// <summary>Сообщение «proximity pairing» (тип 0x07): в нём заряд левого, правого наушника и кейса по 10%.</summary>
        static Pods Parse(byte[] d)
        {
            if (d.Length < 9 || d[0] != 0x07 || d[1] < 0x09) return null;
            int status = d[5];
            bool flip = (status & 0x20) == 0;                 // какой наушник «первый» — зависит от того, какой сейчас главный
            int hi = d[6] >> 4, lo = d[6] & 0x0F;
            int left = flip ? hi : lo, right = flip ? lo : hi;
            int caseB = d[7] & 0x0F, chg = d[7] >> 4;
            int Pct(int v) => v <= 10 ? v * 10 : -1;         // 15 — нет данных (наушник в кейсе с закрытой крышкой и т. п.)
            var p = new Pods
            {
                Left = Pct(left), Right = Pct(right), Case = Pct(caseB),
                LeftCharging = (chg & (flip ? 0x02 : 0x01)) != 0,
                RightCharging = (chg & (flip ? 0x01 : 0x02)) != 0,
                CaseCharging = (chg & 0x04) != 0
            };
            if (p.Left < 0 && p.Right < 0 && p.Case < 0) return null;
            return p;
        }
    }
}
