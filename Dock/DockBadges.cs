// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace MizuEngine
{
    /// <summary>
    /// 0.12: красные цифры непрочитанного на значках дока, как в macOS.
    /// MizuEngine — из своих чатов. Остальные приложения (Telegram, Discord, браузер…) пишут число в заголовке окна:
    /// «Telegram (3)», «(2) Discord» — его и берём. Никаких лишних запросов: заголовки док и так читает.
    /// </summary>
    internal static class DockBadges
    {
        static int _mizu;
        static readonly string Self = SafeSelf();

        static readonly Regex Front = new Regex(@"^\((\d{1,4})\+?\)\s", RegexOptions.Compiled);
        static readonly Regex Back = new Regex(@"[\s—–-]\((\d{1,4})\+?\)$", RegexOptions.Compiled);

        static string SafeSelf()
        {
            try { return Path.GetFullPath(Environment.ProcessPath ?? ""); } catch { return ""; }
        }

        /// <summary>Непрочитанные в чатах MizuEngine (вызывается при изменении цифры на «Чатах»).</summary>
        public static void SetMizu(int n) => _mizu = Math.Max(0, n);

        /// <summary>Число для значка: по путям окна или по заголовкам его окон. 0 — без цифры.</summary>
        public static int For(DockItem it, Dictionary<IntPtr, string> titles, Settings s)
        {
            if (s != null && !s.DockBadges) return 0;
            string exe = it.Sample?.Exe ?? it.Launch;
            if (!string.IsNullOrEmpty(exe) && !string.IsNullOrEmpty(Self))
            {
                try { if (string.Equals(Path.GetFullPath(exe), Self, StringComparison.OrdinalIgnoreCase)) return _mizu; } catch { }
            }
            int best = 0;
            foreach (var h in it.Windows)
            {
                if (!titles.TryGetValue(h, out var t) || string.IsNullOrEmpty(t)) continue;
                var m = Front.Match(t);
                if (!m.Success) m = Back.Match(t);
                if (m.Success && int.TryParse(m.Groups[1].Value, out int n) && n > best) best = n;
            }
            return best;
        }
    }
}
