// MizuEngine © 2026 rainy (t.me/MrRainthisisme). Все права защищены. Копировать код и выпускать изменённые версии запрещено — см. LICENSE.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace MizuEngine
{
    /// <summary>Новое сообщение для уведомления.</summary>
    internal sealed class InboxMessage
    {
        public long Id, GroupId;
        public string FriendId, SenderId, Kind, Text, GroupName;
        public Profile Sender;
        public bool Mention;                 // 0.12: в сообщении упомянули меня (@ник) — уведомим даже в чате без звука
        public string Key => GroupId > 0 ? "g:" + GroupId : "u:" + FriendId;
    }

    /// <summary>
    /// Следит за новыми сообщениями, даже когда окно MizuEngine закрыто (программа в трее):
    /// раз в 6 секунд спрашивает сервер, считает непрочитанные (цифра на вкладке «Чаты») и сообщает о новых.
    /// Личные сообщения: «прочитано» хранит сервер. Группы: последнее прочитанное запоминаем в settings.json.
    /// </summary>
    internal static class Inbox
    {
        public static int Unread { get; private set; }
        /// <summary>Непрочитанные в «Запросах» (0.11.5) — они не входят в цифру на «Чатах» и не дают уведомлений.</summary>
        public static int RequestsUnread { get; private set; }
        public static event Action Changed;

        /// <summary>Кто сейчас в «Запросах» (незнакомые, которых ещё не приняли).</summary>
        public static HashSet<string> Requests { get; private set; } = new HashSet<string>();
        static DateTime _requestsAt = DateTime.MinValue;

        static Dictionary<long, int> _groupUnread = new Dictionary<long, int>();

        /// <summary>Сколько непрочитанных в группе (синяя точка у строки группы, 0.11.6).</summary>
        public static int GroupUnread(long gid) => _groupUnread.TryGetValue(gid, out int n) ? n : 0;

        static HashSet<long> _groupMention = new HashSet<long>();

        /// <summary>0.12: в непрочитанных группы есть упоминание меня — значок «@» у строки группы.</summary>
        public static bool GroupMentioned(long gid) => _groupMention.Contains(gid);

        /// <summary>0.12: есть ли в тексте @мой_ник.</summary>
        public static bool MentionsMe(string text)
        {
            string h = SocialApi.MyProfile?.Handle;
            if (string.IsNullOrEmpty(h) || string.IsNullOrEmpty(text) || text.IndexOf('@') < 0) return false;
            return System.Text.RegularExpressions.Regex.IsMatch(text, @"(?<![\w@])@" + System.Text.RegularExpressions.Regex.Escape(h) + @"(?![A-Za-z0-9_])",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        public static bool IsRequest(string id) => id != null && Requests.Contains(id);

        /// <summary>Запросы поменялись (приняли, удалили, заблокировали) — перечитать при следующей проверке.</summary>
        public static void RefreshRequests() { _requestsAt = DateTime.MinValue; Nudge(); }
        public static event Action<InboxMessage> Arrived;

        static Settings _s;
        static DispatcherTimer _timer;
        static bool _busy, _again;
        static string _me;                 // для какого аккаунта всё посчитано
        static long _lastPersonal = -1;    // самое новое личное сообщение, о котором уже знаем (-1 — ещё не спрашивали)
        static long _lastGroup = -1;
        static List<Group> _groups = new List<Group>();
        static DateTime _groupsAt = DateTime.MinValue;
        static readonly Dictionary<string, Profile> People = new Dictionary<string, Profile>();

        public static void Start(Settings s)
        {
            _s = s;
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            _timer.Tick += async (o, e) => await Poll();
            _timer.Start();
            Supa.SessionChanged += () => Application.Current?.Dispatcher.BeginInvoke(new Action(() => { _me = null; Nudge(); }));
            Nudge();
        }

        /// <summary>Проверить прямо сейчас (например, после прочтения чата).</summary>
        public static void Nudge()
        {
            if (_busy) { _again = true; return; }
            _ = Poll();
        }

        static string GroupKey(long gid) => _me + ":" + gid;

        // ---------- 0.11.6: уведомления отдельного чата (переключатель «Уведомления» в панели справа) ----------

        /// <summary>Настройки программы (для панели чата: открыта ли она, какие чаты без звука).</summary>
        public static Settings Prefs => _s;

        static string MuteKey(string chat) => (Supa.Me ?? "") + ":" + chat;

        /// <summary>chat — "u:&lt;id человека&gt;" или "g:&lt;id группы&gt;". Без уведомлений — ни звука, ни карточки, ни Island.</summary>
        public static bool IsMuted(string chat) => chat != null && _s != null && _s.ChatMuted.Contains(MuteKey(chat));

        public static void SetMuted(string chat, bool muted)
        {
            if (_s == null || chat == null) return;
            string k = MuteKey(chat);
            _s.ChatMuted.Remove(k);
            if (muted) _s.ChatMuted.Add(k);
            _s.Save();
        }

        static long ReadMark(long gid) => _s != null && _s.GroupRead.TryGetValue(GroupKey(gid), out long v) ? v : -1;

        /// <summary>Группу открыли и дочитали до этого сообщения.</summary>
        public static void MarkGroupRead(long gid, long lastId)
        {
            if (_s == null || _me == null || lastId <= 0 || ReadMark(gid) >= lastId) return;
            _s.GroupRead[GroupKey(gid)] = lastId;
            _s.Save();
            Nudge();
        }

        static void SetUnread(int n, int requests)
        {
            if (n == Unread && requests == RequestsUnread) return;
            Unread = n;
            RequestsUnread = requests;
            Changed?.Invoke();
        }

        static async Task Poll()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                if (!Supa.SignedIn) { _me = null; Requests = new HashSet<string>(); SetUnread(0, 0); return; }
                if (_me != Supa.Me)
                {
                    _me = Supa.Me;
                    _lastPersonal = _lastGroup = -1;   // новый аккаунт: старые сообщения не показываем уведомлениями
                    _groupsAt = DateTime.MinValue;
                    _requestsAt = DateTime.MinValue;
                }
                string account = _me, me = Supa.Q(_me);
                bool mentionsChanged = false;
                var fresh = new List<InboxMessage>();

                // 1) Личные: новые с прошлой проверки + сколько всего непрочитанных
                var rows = await Supa.Select(_lastPersonal < 0
                    ? $"messages?receiver=eq.{me}&select=id&order=id.desc&limit=1"
                    : $"messages?receiver=eq.{me}&id=gt.{_lastPersonal}&select=id,sender,kind,body&order=id.asc&limit=30");
                var unreadRows = await Supa.Select($"messages?receiver=eq.{me}&read=eq.false&select=id,sender&limit=999");
                if (account != Supa.Me) return;   // аккаунт сменили, пока ждали ответа
                // «Запросы» (незнакомые): раз в минуту и сразу, если написал кто-то новый
                bool newPerson = rows != null && _lastPersonal >= 0 && rows.Any(r => (long?)r["id"] > _lastPersonal && !People.ContainsKey((string)r["sender"] ?? ""));
                if (newPerson || (DateTime.UtcNow - _requestsAt).TotalSeconds > 60)
                {
                    var req = await SocialApi.DmRequests();
                    if (account != Supa.Me) return;
                    if (req != null) Requests = req;
                    _requestsAt = DateTime.UtcNow;
                }
                if (rows != null)
                {
                    if (_lastPersonal < 0) _lastPersonal = rows.Count > 0 ? (long?)rows[0]["id"] ?? 0 : 0;
                    else
                        foreach (var r in rows)
                        {
                            long id = (long?)r["id"] ?? 0;
                            if (id <= _lastPersonal) continue;
                            _lastPersonal = id;
                            if (IsRequest((string)r["sender"])) continue;   // запрос от незнакомого — без звука и карточки
                            fresh.Add(new InboxMessage { Id = id, FriendId = (string)r["sender"], SenderId = (string)r["sender"], Kind = (string)r["kind"] ?? "text", Text = (string)r["body"] ?? "" });
                        }
                }
                int unread = 0, requestsUnread = 0;
                foreach (var r in unreadRows ?? new System.Text.Json.Nodes.JsonArray())
                    if (IsRequest((string)r["sender"])) requestsUnread++; else unread++;

                // 2) Группы
                if ((DateTime.UtcNow - _groupsAt).TotalSeconds > 60)
                {
                    _groups = await SocialApi.MyGroups();
                    _groupsAt = DateTime.UtcNow;
                }
                if (_groups.Count > 0)
                {
                    // Группа, где мы ещё ни разу не были: вся старая история не считается непрочитанной
                    foreach (var g in _groups.Where(g => ReadMark(g.Id) < 0).ToList())
                    {
                        var last = await Supa.Select($"group_messages?group_id=eq.{g.Id}&select=id&order=id.desc&limit=1");
                        _s.GroupRead[GroupKey(g.Id)] = last != null && last.Count > 0 ? (long?)last[0]["id"] ?? 0 : 0;
                        _s.Save();
                    }
                    long from = _groups.Min(g => ReadMark(g.Id));
                    if (_lastGroup >= 0) from = Math.Min(from, _lastGroup);
                    string ids = string.Join(",", _groups.Select(g => g.Id));
                    var grows = await Supa.Select($"group_messages?group_id=in.({ids})&id=gt.{Math.Max(0, from)}&sender=neq.{me}&select=id,group_id,sender,kind,body&order=id.asc&limit=300");
                    if (account != Supa.Me) return;
                    long maxId = _lastGroup;
                    var perGroup = new Dictionary<long, int>();
                    var mentioned = new HashSet<long>();
                    foreach (var r in grows ?? new System.Text.Json.Nodes.JsonArray())
                    {
                        long id = (long?)r["id"] ?? 0, gid = (long?)r["group_id"] ?? 0;
                        bool mention = MentionsMe((string)r["body"]);
                        if (id > ReadMark(gid))
                        {
                            unread++;
                            perGroup[gid] = perGroup.TryGetValue(gid, out int c) ? c + 1 : 1;
                            if (mention) mentioned.Add(gid);
                        }
                        // Уведомляем только о том, что пришло после прошлой проверки И ещё не прочитано.
                        // Раньше после пустой первой проверки отметка становилась 0, и при следующем открытии
                        // программы старые сообщения групп снова приходили уведомлениями.
                        if (_lastGroup >= 0 && id > _lastGroup && id > ReadMark(gid))
                            fresh.Add(new InboxMessage
                            {
                                Id = id, GroupId = gid, SenderId = (string)r["sender"], Kind = (string)r["kind"] ?? "text", Text = (string)r["body"] ?? "", Mention = mention,
                                GroupName = _groups.FirstOrDefault(g => g.Id == gid)?.Name
                            });
                        maxId = Math.Max(maxId, id);
                    }
                    _groupUnread = perGroup;
                    if (!mentioned.SetEquals(_groupMention)) { _groupMention = mentioned; mentionsChanged = true; }
                    long newestRead = _groups.Max(g => ReadMark(g.Id));
                    _lastGroup = Math.Max(Math.Max(maxId, newestRead), Math.Max(0, _lastGroup));
                }
                else if (_lastGroup < 0) _lastGroup = 0;

                if (mentionsChanged && unread == Unread && requestsUnread == RequestsUnread) Changed?.Invoke();
                SetUnread(unread, requestsUnread);

                // 3) Уведомления: не больше трёх за раз (после долгого перерыва не засыпаем экран карточками)
                foreach (var m in fresh.Skip(Math.Max(0, fresh.Count - 3)))
                {
                    if (!m.Mention && IsMuted(m.GroupId > 0 ? "g:" + m.GroupId : "u:" + m.FriendId)) continue;   // чат без уведомлений (0.11.6); упоминание — всё равно

                    m.Sender = await Person(m.SenderId);
                    if (account != Supa.Me) return;
                    try { Arrived?.Invoke(m); } catch (Exception e) { Settings.Log(e); }
                }
            }
            catch (Exception e) { Settings.Log(e); }
            finally
            {
                _busy = false;
                // Нет связи с сервером — не стучимся каждые 6 секунд (каждая попытка — ожидание и ошибка), а раз в 30 с.
                // Связь вернулась — снова каждые 6 с
                if (_timer != null)
                {
                    var want = TimeSpan.FromSeconds(Supa.NetFails >= 2 ? 30 : 6);
                    if (_timer.Interval != want) _timer.Interval = want;
                }
                if (_again) { _again = false; _ = Poll(); }
            }
        }

        static async Task<Profile> Person(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (People.TryGetValue(id, out var p)) return p;
            p = await SocialApi.GetProfile(id);
            if (p != null) People[id] = p;
            return p;
        }
    }
}
