// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace MizuEngine
{
    /// <summary>Настройки, которые сохраняются между запусками (%AppData%\MizuEngine\settings.json).</summary>
    internal sealed class Settings
    {
        // Эффекты
        public bool EffectsOn { get; set; } = true;
        public string Weather { get; set; } = "snow";
        public int Flakes { get; set; } = 260;
        public bool SnowOnWindows { get; set; } = true;
        public bool GroundDrift { get; set; } = true;
        public bool CursorScrape { get; set; } = true;
        public bool CursorTrail { get; set; }
        public bool CursorReact { get; set; } = true;     // эффекты реагируют на курсор (листья, пузыри, бабочки, пыльца, гирлянда)
        public string CustomParticle { get; set; }       // своя картинка-частица для погоды «Свои частицы»

        // Приложение
        public string Theme { get; set; } = "blue";
        public string Language { get; set; } = "system";
        public bool FirstRunDone { get; set; }
        public string CustomThemeImage { get; set; }     // фон своей темы
        public string CustomAccent { get; set; } = "#FF4A97FF";

        // Док
        public bool DockEnabled { get; set; }
        public int DockSize { get; set; } = 46;
        public double DockMagnify { get; set; } = 1.6;
        public int DockTransparency { get; set; } = 40;
        public bool DockClock { get; set; } = true;
        public bool DockBlur { get; set; }                   // размытие под доком; у новых пользователей выключено (с 0.10.2)
        public bool DockAutohide { get; set; }
        public bool DockAnimations { get; set; } = true;
        public List<DockPin> DockPins { get; set; }          // закреплённые значки по порядку (null — ещё не переносили с панели задач Windows)
        public bool DockTray { get; set; } = true;           // значки трея внутри дока
        public bool DockAllMonitors { get; set; } = true;    // свой док на каждом мониторе (с 0.11); второй монитор подключили — док там сразу
        public List<string> DockMonitorsOff { get; set; } = new List<string>();   // мониторы (MonitorInfo.Id), где дока не нужно

        // Wallpaper Engine: на какой монитор ставить обои ("all" — на все, иначе MonitorInfo.Id) и что сейчас стоит на каждом (для схемы)
        public string WeTarget { get; set; } = "all";
        public Dictionary<string, string> WePreviews { get; set; } = new Dictionary<string, string>();
        public int SavedMinAnimate { get; set; } = -1;       // системная анимация сворачивания была включена (1) — вернуть при выходе

        // Dynamic Island
        public bool IslandOn { get; set; } = true;
        public bool IslandMedia { get; set; } = true;        // музыка из любого плеера
        public bool IslandNotify { get; set; } = true;       // сообщения MizuEngine
        public bool IslandHideIdle { get; set; }             // прятать, когда ничего не происходит
        public string IslandIconsAlign { get; set; } = "center";   // 0.12: значки свёрнутых окон в капсуле: left / center / right
        public string IslandFly { get; set; } = "up";        // up — плееры, таймеры и MizuEngine сворачиваются в Island; down — в док
        public int IslandWidth { get; set; } = 126;          // капсула в покое (вкладка «Dynamic Island», с 0.11.4)
        public int IslandHeight { get; set; } = 32;
        public int IslandRound { get; set; } = 100;          // скругление, % (100 — круглые края)
        public int IslandBounce { get; set; } = 35;          // сила подпрыгивания, % (0 — без прыжка)
        public int IslandSpring { get; set; } = 32;          // упругость пружины, % (больше — быстрее и жёстче)
        public string IslandLayer { get; set; } = "top";     // top — поверх окон, прячется в играх; always — всегда; desktop — на рабочем столе
        // 0.12: что ещё показывает островок
        public bool IslandHud { get; set; } = true;          // громкость и яркость
        public bool IslandHideOsd { get; set; }              // прятать стандартную плашку громкости Windows (клавиши громкости обрабатывает MizuEngine)
        public bool IslandDevices { get; set; } = true;      // «Наушники подключены» с зарядом
        public bool IslandShots { get; set; } = true;        // скриншоты
        public bool IslandShotsSave { get; set; } = true;    // снимки «Ножниц» из буфера сохранять в «Снимки экрана»
        public bool TimerMenu { get; set; } = true;          // таймер: правый клик по островку
        public bool TimerWheel { get; set; } = true;         // таймер: колёсико мыши над островком
        public bool TimerHotkey { get; set; } = true;        // таймер: Ctrl+Alt+T
        public bool TimerSound { get; set; } = true;         // звук, когда время вышло
        public bool EcoMode { get; set; }                    // 0.12: эко-режим (30 к/с, пауза эффектов в играх и на батарее)
        public bool NewYearMode { get; set; }                // 0.12: новогодний режим (снег, гирлянда и сугробы на доке и окнах)
        public bool OnboardingDone { get; set; }             // 0.12: знакомство с программой уже показали
        public bool TourDone { get; set; }                   // 0.12: новое обучение (приветствие, стиль, тур по разделам) пройдено или пропущено
        public bool FirstStepsHidden { get; set; }           // 0.12: «Первые шаги» на главной закрыты крестиком
        public string StyleChosen { get; set; } = "";        // 0.12: стиль, выбранный в обучении (mac, minimal, newyear, gamer, cozy, keep)
        public bool BattWarnMigrated { get; set; }           // 0.12: первое предупреждение о заряде теперь на 10% (а не 15%)

        // Заряд наушников, мыши и клавиатуры (с 0.11.4)
        public bool BattDock { get; set; } = true;           // в доке MizuEngine, рядом с часами
        public bool DockBadges { get; set; } = true;         // 0.12: красные цифры непрочитанного на значках дока
        public bool BattTray { get; set; }                   // значками в трее Windows (для обычной панели задач)
        public bool BattHeadphones { get; set; } = true;
        public bool BattMouse { get; set; } = true;
        public bool BattKeyboard { get; set; } = true;
        public bool BattWarn { get; set; } = true;           // предупреждать о низком заряде в Dynamic Island
        public int BattWarnAt { get; set; } = 10;            // первое предупреждение, % (с 0.12 — 10%)
        public int BattWarnLow { get; set; } = 5;            // второе, %
        public bool BattWarnSound { get; set; } = true;

        // Чаты: звуки и уведомления
        public bool MsgNotify { get; set; } = true;
        public bool MsgSounds { get; set; } = true;
        public string MsgSoundIn { get; set; } = "tg";
        public string MsgSoundOut { get; set; } = "swoosh";
        public string MsgCustomIn { get; set; }              // свой файл для входящих (.wav / .mp3)
        public string MsgCustomOut { get; set; }             // свой файл для отправки
        public int MsgVolume { get; set; } = 80;
        public Dictionary<string, long> GroupRead { get; set; } = new Dictionary<string, long>();   // группа → последнее прочитанное сообщение
        public List<string> ChatMuted { get; set; } = new List<string>();   // 0.11.6: чаты без уведомлений и звука: "<аккаунт>:u:<id>" / "<аккаунт>:g:<id>"
        public bool ChatInfoOpen { get; set; } = true;                      // 0.11.6: панель профиля справа в «Чатах» открыта
        // 0.12.1: «Призрак» (Mizu Plus), как в AyuGram
        public bool GhostOn { get; set; }                    // режим призрака включён
        public bool GhostNoRead { get; set; } = true;        // не отправлять «прочитано»
        public bool GhostNoOnline { get; set; } = true;      // не показывать «в сети»
        public bool GhostNoTyping { get; set; } = true;      // не показывать «печатает…»
        public bool GhostReadOnReply { get; set; } = true;   // отметить прочитанным, когда сам ответил в чат
        public List<ChatFolder> ChatFolders { get; set; } = new List<ChatFolder>();   // 0.12.1: свои папки чатов (Mizu Plus, до 4 на аккаунт)
        public bool NotifyPreview { get; set; } = true;      // показывать текст сообщения в уведомлении
        public bool NotifyDnd { get; set; }                  // «Не беспокоить»: без звука и всплывающих уведомлений

        // Окно
        public bool SafeRender { get; set; }                 // безопасный режим: окно без прозрачности (если интерфейс не виден)
        public bool CloseToTray { get; set; } = true;        // крестик прячет в трей (false — закрывает MizuEngine)
        // Анимации интерфейса
        public string UiAnim { get; set; } = "flight";      // flight, fade, slide, zoom, none
        public double UiAnimSpeed { get; set; } = 1.0;

        // Кастомизация
        public string CursorPack { get; set; } = "";         // "" — стандартные курсоры Windows
        public int CursorSize { get; set; } = 32;
        public string CustomCursor { get; set; }            // свой файл .cur / .ani / .png
        public bool FpsOn { get; set; }
        public bool FpsLocked { get; set; }                 // клики проходят сквозь счётчик
        public bool FpsDetailed { get; set; } = true;       // + загрузка процессора и видеокарты
        public string FpsPos { get; set; }                  // "x,y" на экране
        public bool WidgetSystem { get; set; }
        public bool WidgetClock { get; set; }
        public bool WidgetWeather { get; set; }
        public bool WidgetsOnTop { get; set; }
        public string WeatherCity { get; set; } = "";
        public string SystemPos { get; set; }
        public string ClockPos { get; set; }
        public string WeatherPos { get; set; }
        public string BorderMode { get; set; } = "off";      // off, accent, color, rainbow
        public string BorderColor { get; set; } = "#FF4A97FF";
        public string Corners { get; set; } = "default";     // default, round, square
        public bool Sounds { get; set; }
        public string SoundPack { get; set; } = "soft";      // один из UiSounds.Packs
        public int UiVolume { get; set; } = 70;              // громкость звуков интерфейса
        public bool Hotkeys { get; set; } = true;

        // Как была настроена панель задач Windows до дока (-1 — док её не трогал). Нужно, чтобы вернуть её даже после вылета.
        public int SavedTaskbarState { get; set; } = -1;

        // Mizu Plus
        public string VideoTheme { get; set; }               // MP4 — фон приложения (тема "video")
        public int VideoDim { get; set; } = 35;              // затемнение видео-фона, %
        public double LiveBgSpeed { get; set; } = 1.0;       // скорость живого фона окна (видео, GIF, готовые фоны)
        public string LiveWallpaper { get; set; }            // MP4 — живые обои на рабочем столе
        public bool LiveWallpaperOn { get; set; }
        public bool LiveAllMonitors { get; set; }
        public bool LivePauseFullscreen { get; set; } = true;
        public bool LiveSound { get; set; }                  // звук живых обоев (по умолчанию выключен)
        // Последний известный статус подписки — чтобы Plus работал и без интернета (сервер всё равно главный)
        public string PlusUser { get; set; }
        public bool PlusForever { get; set; }
        public DateTime PlusUntil { get; set; }
        public string PlusSeal { get; set; }                 // «печать» на статусе: без неё сохранённый Plus не включается
        public List<long> PlusSeen { get; set; } = new List<long>();   // выдачи Plus, с которыми уже поздравили (окно не открывается повторно)

        // Диагностика (0.11.7): «Журнал нагрузки» — раз в 10 с пишет в perf.log, сколько процессора берёт MizuEngine
        public bool PerfLogOn { get; set; }

        // 0.12: качество графики (Настройки → Производительность). «auto» — по характеристикам компьютера
        public string QualityMode { get; set; } = "auto";   // auto / max / balanced / light / potato
        public int FpsLimit { get; set; }                   // 0 — по профилю, иначе 30 / 60 / 90 / 120 / 144
        public int ParticlesPct { get; set; }               // 0 — по профилю, иначе 40 / 65 / 85 / 100
        public string BlurMode { get; set; } = "auto";      // auto / on / off — размытие стекла

        // Muzule (Claude внутри MizuEngine, только Mizu Plus; ключ Claude API хранится отдельно, зашифрованным — muzule\key.bin)
        public string MuzuleModel { get; set; } = "claude-sonnet-5-5";   // модель по умолчанию
        public string MuzuleAgent { get; set; } = "mizu";                // последний выбранный агент
        public bool MuzuleSpotlight { get; set; } = true;                // быстрое окно по Ctrl+Alt+M
        public bool MuzuleIsland { get; set; } = true;                   // «думает…» и готовый ответ в Dynamic Island
        public bool MuzuleTyping { get; set; } = true;                   // ответ плавно «печатается»

        // Launchpad и Spotlight (0.11.4)
        public bool LaunchpadOn { get; set; } = true;          // Ctrl+Alt+L
        public bool LaunchpadDock { get; set; } = true;        // значок в доке рядом с «Пуском»
        public bool LaunchpadCorner { get; set; } = true;      // мышь в левый нижний угол экрана
        public List<LaunchSlot> LaunchpadLayout { get; set; } = new List<LaunchSlot>();   // порядок значков и папки
        public bool SpotlightOn { get; set; } = true;          // Ctrl+Alt+Space
        public string SpotlightEngine { get; set; } = "google";   // поиск в интернете: google / bing / yandex / baidu / duckduckgo

        /// <summary>Все эффекты рабочего стола (custom — свои частицы из PNG).</summary>
        public static readonly string[] Weathers =
        {
            "snow", "rain", "sakura", "fireflies", "custom", "blizzard", "leaves", "roses", "confetti",
            "bubbles", "butterflies", "pollen", "embers", "stars", "aurora", "matrix", "garland",
            "hearts", "glitter", "crystals", "lanterns", "meteors", "fluff"
        };

        /// <summary>Эффекты только для Mizu Plus.</summary>
        public static readonly string[] PlusWeathers = { "hearts", "glitter", "crystals", "lanterns", "meteors", "fluff" };

        public static bool IsPlusWeather(string w) => Array.IndexOf(PlusWeathers, w) >= 0;

        static readonly object Lock = new object();   // сохраняют два потока: окно и эффекты

        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MizuEngine");
        static string FilePath => Path.Combine(Folder, "settings.json");

        public static Settings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
                    s.Clamp();
                    return s;
                }
            }
            catch { /* битый файл — берём настройки по умолчанию */ }
            return new Settings();
        }

        /// <summary>Значения из старых версий, сборок или испорченного файла приводим к допустимым.</summary>
        public void Clamp()
        {
            CursorPack = Legacy.FixCursorPack(CursorPack);
            DockSize = Math.Clamp(DockSize, 32, 80);
            DockMagnify = Math.Clamp(DockMagnify, 1.0, 2.2);
            DockTransparency = Math.Clamp(DockTransparency, 0, 100);
            DockMonitorsOff ??= new List<string>();
            WePreviews ??= new Dictionary<string, string>();
            LaunchpadLayout ??= new List<LaunchSlot>();
            LaunchpadLayout.RemoveAll(x => x == null || (string.IsNullOrEmpty(x.App) && (x.Apps == null || x.Apps.Count == 0)));
            if (SpotlightEngine != "google" && SpotlightEngine != "bing" && SpotlightEngine != "yandex" && SpotlightEngine != "baidu" && SpotlightEngine != "duckduckgo") SpotlightEngine = "google";
            if (string.IsNullOrEmpty(WeTarget)) WeTarget = "all";
            Flakes = Math.Clamp(Flakes, 50, 1500);
            if (Array.IndexOf(Weathers, Weather) < 0) Weather = "snow";
            if (Weather == "custom" && !File.Exists(CustomParticle)) Weather = "snow";
            if (Theme == "custom" && !File.Exists(CustomThemeImage)) Theme = "blue";
            if (Theme == "video" && !File.Exists(VideoTheme)) Theme = "blue";
            VideoDim = Math.Clamp(VideoDim, 0, 80);
            LiveBgSpeed = double.IsFinite(LiveBgSpeed) ? Math.Clamp(LiveBgSpeed, 0.25, 2.0) : 1.0;
            if (Array.IndexOf(Motion.Styles, UiAnim) < 0) UiAnim = "flight";
            UiAnimSpeed = Math.Clamp(UiAnimSpeed, 0.5, 2.0);
            if (CursorSize != 32 && CursorSize != 48 && CursorSize != 64) CursorSize = 32;
            if (BorderMode != "off" && BorderMode != "accent" && BorderMode != "color" && BorderMode != "rainbow") BorderMode = "off";
            if (Corners != "default" && Corners != "round" && Corners != "square") Corners = "default";
            SoundPack = UiSounds.Valid(SoundPack);
            UiVolume = Math.Clamp(UiVolume, 0, 100);
            if (IslandFly != "up" && IslandFly != "down") IslandFly = "up";
            if (IslandIconsAlign != "left" && IslandIconsAlign != "right") IslandIconsAlign = "center";
            IslandWidth = Math.Clamp(IslandWidth, 90, 260);
            IslandHeight = Math.Clamp(IslandHeight, 24, 56);
            IslandRound = Math.Clamp(IslandRound, 0, 100);
            IslandBounce = Math.Clamp(IslandBounce, 0, 100);
            IslandSpring = Math.Clamp(IslandSpring, 0, 100);
            if (IslandLayer != "top" && IslandLayer != "always" && IslandLayer != "desktop") IslandLayer = "top";
            if (FirstRunDone && !OnboardingDone) OnboardingDone = true;   // 0.12: знакомство — только новичкам, кто обновился — его не видит
            if (!BattWarnMigrated) { if (BattWarnAt == 15) BattWarnAt = 10; BattWarnMigrated = true; }
            BattWarnAt = Math.Clamp(BattWarnAt, 5, 50);
            BattWarnLow = Math.Clamp(BattWarnLow, 1, Math.Max(1, BattWarnAt - 1));
            MsgVolume = Math.Clamp(MsgVolume, 0, 100);
            if (!ChatSounds.IsValid(MsgSoundIn, true, MsgCustomIn)) MsgSoundIn = "tg";
            if (!ChatSounds.IsValid(MsgSoundOut, false, MsgCustomOut)) MsgSoundOut = "swoosh";
            GroupRead ??= new Dictionary<string, long>();
            ChatMuted ??= new List<string>();
            PlusSeen ??= new List<long>();
            if (PlusSeen.Count > 50) PlusSeen.RemoveRange(0, PlusSeen.Count - 50);
        }

        static bool _frozen;

        /// <summary>«Сбросить все настройки»: удаляем settings.json и больше ничего не записываем до перезапуска.</summary>
        public static void ResetAndFreeze()
        {
            lock (Lock)
            {
                _frozen = true;
                try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { }
            }
        }

        public void Save()
        {
            if (_frozen) return;
            lock (Lock)
            {
                try
                {
                    Directory.CreateDirectory(Folder);
                    File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
                }
                catch { }
            }
        }

        public void ApplyTo(SnowLayer layer)
        {
            bool ny = NewYearMode;
            Eco.On = EcoMode;
            // Новогодний режим: снега больше, сугробы на окнах и над доком, гирлянда вверху экрана
            layer.TargetFlakes = ny ? Math.Max(Flakes, 520) : Flakes;
            layer.SnowOnWindows = SnowOnWindows || ny;
            layer.GroundDrift = GroundDrift || ny;
            layer.NewYear = ny;
            layer.CursorScrape = CursorScrape;
            layer.CustomParticlePath = CustomParticle;
            // Эффект Plus без подписки не включается (настройка сохраняется — вернётся вместе с Plus)
            layer.Weather = ny ? (Weather == "blizzard" ? "blizzard" : "snow") : IsPlusWeather(Weather) && !Plus.IsActive ? "snow" : Weather;
            layer.Paused = !EffectsOn;
            layer.CursorTrail = CursorTrail;
            layer.CursorReact = CursorReact;
        }

        public static void Log(Exception ex)
        {
            try
            {
                lock (LogLock)   // пишут сразу несколько потоков — по очереди, иначе записи теряются
                {
                    Directory.CreateDirectory(Folder);
                    string file = Path.Combine(Folder, "error.log");
                    // Журнал не растёт бесконечно: больше 1 МБ — старый уходит в error.old.log
                    try { if (new FileInfo(file).Length > 1024 * 1024) File.Move(file, Path.Combine(Folder, "error.old.log"), true); } catch { }
                    File.AppendAllText(file, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
                }
            }
            catch { }
        }

        static readonly object LogLock = new object();
    }

    /// <summary>Место в Launchpad: программа (App) или папка (Folder + Apps).</summary>
    internal sealed class LaunchSlot
    {
        public string App { get; set; }
        public string Folder { get; set; }
        public List<string> Apps { get; set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public bool IsFolder => Apps != null;
    }

    /// <summary>0.12.1: своя папка чатов (Mizu Plus): название и ключи чатов "u:&lt;id&gt;" / "g:&lt;id&gt;".</summary>
    internal sealed class ChatFolder
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Account { get; set; }
        public string Name { get; set; }
        public List<string> Keys { get; set; } = new List<string>();
    }
}
