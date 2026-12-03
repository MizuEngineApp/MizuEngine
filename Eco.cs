// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace MizuEngine
{
    /// <summary>
    /// 0.12: эко-режим — MizuEngine легче. Эффекты не чаще 30 кадров в секунду, а в играх и на батарее ноутбука
    /// снег, частицы и живые обои встают на паузу. Одна галочка во вкладке «Настройки → Производительность».
    /// </summary>
    internal static class Eco
    {
        public static volatile bool On;

        /// <summary>Минимальный промежуток между кадрами эффектов: 1/30 с в эко-режиме, иначе ~1/75.</summary>
        public static double MinFrame => Quality.MinFrame;   // кадры из профиля качества (Настройки → Производительность); эко — не чаще 30

        /// <summary>Ноутбук работает от батареи (не на зарядке).</summary>
        public static bool OnBattery => SystemInfoBattery.Present && !SystemInfoBattery.Charging;

        /// <summary>Сейчас стоит поставить эффекты на паузу: эко-режим и (батарея или на переднем плане игра).</summary>
        public static bool ShouldPause => On && (OnBattery || GameInFront());

        static IntPtr _lastFg;
        static bool _lastGame;
        static readonly Dictionary<uint, bool> _byPid = new Dictionary<uint, bool>();

        /// <summary>
        /// Игра на переднем плане — даже в окне. Узнаём по папке: Steam (steamapps\common), Epic, Riot, Battle.net, Ubisoft,
        /// EA, Xbox (WindowsApps\…), плюс известные лаунчеры игр. Ответ для окна запоминаем, чтобы не спрашивать систему 12 раз в секунду.
        /// </summary>
        public static bool GameInFront()
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            if (fg == _lastFg) return _lastGame;
            _lastFg = fg;
            GetWindowThreadProcessId(fg, out uint pid);
            lock (_byPid)
            {
                if (!_byPid.TryGetValue(pid, out bool game))
                {
                    string exe = DockNative.ExePath(pid) ?? "";
                    game = IsGamePath(exe);
                    if (_byPid.Count > 200) _byPid.Clear();
                    _byPid[pid] = game;
                }
                _lastGame = game;
            }
            return _lastGame;
        }

        static readonly string[] GameDirs =
        {
            @"\steamapps\common\", @"\Epic Games\", @"\Riot Games\", @"\Battle.net\", @"\Ubisoft Game Launcher\games\",
            @"\EA Games\", @"\Origin Games\", @"\XboxGames\", @"\GOG Galaxy\Games\", @"\Games\"
        };

        static bool IsGamePath(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return false;
            foreach (var d in GameDirs) if (exe.IndexOf(d, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            string n = Path.GetFileNameWithoutExtension(exe);
            return n.Equals("javaw", StringComparison.OrdinalIgnoreCase) && exe.IndexOf("minecraft", StringComparison.OrdinalIgnoreCase) >= 0
                || n.Equals("RobloxPlayerBeta", StringComparison.OrdinalIgnoreCase) || n.Equals("cs2", StringComparison.OrdinalIgnoreCase)
                || n.Equals("FortniteClient-Win64-Shipping", StringComparison.OrdinalIgnoreCase) || n.Equals("VALORANT-Win64-Shipping", StringComparison.OrdinalIgnoreCase)
                || n.Equals("GTA5", StringComparison.OrdinalIgnoreCase) || n.Equals("dota2", StringComparison.OrdinalIgnoreCase);
        }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    }
}
