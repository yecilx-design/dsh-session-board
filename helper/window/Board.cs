using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Threading;

namespace SessionBoard
{
    enum Group { Waiting, Failed, Done, Running, Stopped }

    sealed class Row
    {
        public string Id;
        public string Title;
        public string Project;
        public string Mark;
        public string Link;
        public bool IsRunning;
        /// <summary>插件写快照时记下的关注状态，只在 stars.json 还不存在时使用。</summary>
        public bool SnapshotStarred;
        /// <summary>当前生效的关注状态：单 ID 覆盖文件优先于旧基线。</summary>
        public bool Starred;
        public long LastActivityAt;
        public Group Group;

        // 下面几项来自会话自己的插件写的 peers/<id>.json；没装新版插件的会话都是默认值。

        /// <summary>这个会话的插件 30 秒内写过动态，说明它还开着、能接停止请求。</summary>
        public bool PeerAlive;
        /// <summary>插件说主循环的这一轮还在跑。</summary>
        public bool TurnRunning;
        /// <summary>新版插件公布的当前轮次；旧 peer 没有轮次身份，不能安全停止。</summary>
        public string TurnId;
        /// <summary>这一轮正在做什么：“正在思考”“已搜索“…””，或模型刚说的一句话。</summary>
        public string Activity = "";
        /// <summary>最近一轮回复的第一行。</summary>
        public string Answer = "";
        /// <summary>已经从窗口发出停止请求，插件还没报告这一轮结束。</summary>
        public bool Stopping;

        public bool CanStop
        {
            get { return PeerAlive && TurnRunning && !string.IsNullOrEmpty(TurnId) && !Stopping; }
        }
    }

    /// <summary>peers/<id>.json 的内容，见插件的 PeerSnapshot。</summary>
    sealed class Peer
    {
        public long At;
        public bool Running;
        public string TurnId;
        public string Activity;
        public string Answer;
    }

    sealed class Snapshot
    {
        public bool Exists;
        /// <summary>最后一次读到会话列表的时间。</summary>
        public long WrittenAt;
        /// <summary>成功请求的开始时间；用于排序，和 writtenAt 的成功完成时间不同。</summary>
        public long RequestedAt;
        /// <summary>最后一次有会话去读的时间（读失败也算）。</summary>
        public long CheckedAt;
        /// <summary>最后一次读失败的原因。</summary>
        public string Error;
        public List<Row> Rows = new List<Row>();

        /// <summary>数据过期时说明为什么：有会话在读但读不到，写原因；否则是没有开着的会话在更新。</summary>
        public string StaleReason(long now)
        {
            if (!Exists || WrittenAt == 0) return "还没有会话数据。新开或重新打开一个 Claude 会话后就有了";
            string head = "数据停在 " + TimeText.Ago(WrittenAt, now);
            if (!string.IsNullOrEmpty(Error) && now - CheckedAt < 60000) return head + "，读不到会话列表：" + Error;
            return head + "，现在没有开着的 Claude 会话在更新";
        }
    }

    static class Clock
    {
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static long Now()
        {
            return (long)(DateTime.UtcNow - Epoch).TotalMilliseconds;
        }
    }

    /// <summary>
    /// 读写这几个小 JSON 文件。对象读成 Dictionary&lt;string, object&gt;，数组读成 List&lt;object&gt;，
    /// 数字读成 double，其余是 string、bool 和 null；格式不对时抛 FormatException。
    /// </summary>
    static class Json
    {
        public static object Parse(string text)
        {
            int i = 0;
            object value = Value(text, ref i);
            Space(text, ref i);
            if (i != text.Length) throw new FormatException("JSON 末尾有多余内容");
            return value;
        }

        public static IDictionary<string, object> ParseObject(string text)
        {
            return Parse(text) as IDictionary<string, object>;
        }

        static void Space(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
        }

        static object Value(string s, ref int i)
        {
            Space(s, ref i);
            if (i >= s.Length) throw new FormatException("JSON 不完整");
            char c = s[i];
            switch (c)
            {
                case '{':
                {
                    Dictionary<string, object> obj = new Dictionary<string, object>();
                    i++;
                    Space(s, ref i);
                    if (i < s.Length && s[i] == '}') { i++; return obj; }
                    while (true)
                    {
                        Space(s, ref i);
                        if (i >= s.Length || s[i] != '"') throw new FormatException("JSON 对象的键不是字符串");
                        string key = Text(s, ref i);
                        Space(s, ref i);
                        if (i >= s.Length || s[i] != ':') throw new FormatException("JSON 对象缺少冒号");
                        i++;
                        obj[key] = Value(s, ref i);
                        Space(s, ref i);
                        if (i < s.Length && s[i] == ',') { i++; continue; }
                        if (i < s.Length && s[i] == '}') { i++; return obj; }
                        throw new FormatException("JSON 对象没有结束");
                    }
                }
                case '[':
                {
                    List<object> list = new List<object>();
                    i++;
                    Space(s, ref i);
                    if (i < s.Length && s[i] == ']') { i++; return list; }
                    while (true)
                    {
                        list.Add(Value(s, ref i));
                        Space(s, ref i);
                        if (i < s.Length && s[i] == ',') { i++; continue; }
                        if (i < s.Length && s[i] == ']') { i++; return list; }
                        throw new FormatException("JSON 数组没有结束");
                    }
                }
                case '"':
                    return Text(s, ref i);
                case 't':
                    Word(s, ref i, "true");
                    return true;
                case 'f':
                    Word(s, ref i, "false");
                    return false;
                case 'n':
                    Word(s, ref i, "null");
                    return null;
                default:
                {
                    int start = i;
                    while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
                    double number;
                    if (i == start || !double.TryParse(s.Substring(start, i - start), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out number))
                    {
                        throw new FormatException("JSON 里有读不懂的值");
                    }
                    return number;
                }
            }
        }

        static void Word(string s, ref int i, string word)
        {
            if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) throw new FormatException("JSON 里有读不懂的值");
            i += word.Length;
        }

        static string Text(string s, ref int i)
        {
            i++;
            StringBuilder sb = null;
            int run = i;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '"')
                {
                    string tail = s.Substring(run, i - run);
                    i++;
                    return sb == null ? tail : sb.Append(tail).ToString();
                }
                if (c != '\\')
                {
                    i++;
                    continue;
                }
                if (sb == null) sb = new StringBuilder();
                sb.Append(s, run, i - run);
                if (i + 1 >= s.Length) break;
                char e = s[i + 1];
                i += 2;
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("JSON 字符串里的 \\u 不完整");
                        sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                        i += 4;
                        break;
                    default: throw new FormatException("JSON 字符串里有读不懂的转义");
                }
                run = i;
            }
            throw new FormatException("JSON 字符串没有结束");
        }

        /// <summary>写成紧凑的 JSON：字典、字符串列表、字符串、布尔、数字。</summary>
        public static string Write(object value)
        {
            StringBuilder sb = new StringBuilder();
            Write(sb, value);
            return sb.ToString();
        }

        static void Write(StringBuilder sb, object value)
        {
            if (value == null) { sb.Append("null"); return; }
            string text = value as string;
            if (text != null) { Quote(sb, text); return; }
            if (value is bool) { sb.Append((bool)value ? "true" : "false"); return; }
            if (value is double || value is int || value is long)
            {
                sb.Append(Convert.ToDouble(value).ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                return;
            }
            IDictionary<string, object> obj = value as IDictionary<string, object>;
            if (obj != null)
            {
                sb.Append('{');
                bool first = true;
                foreach (KeyValuePair<string, object> pair in obj)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    Quote(sb, pair.Key);
                    sb.Append(':');
                    Write(sb, pair.Value);
                }
                sb.Append('}');
                return;
            }
            System.Collections.IEnumerable list = value as System.Collections.IEnumerable;
            if (list != null)
            {
                sb.Append('[');
                bool first = true;
                foreach (object item in list)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    Write(sb, item);
                }
                sb.Append(']');
                return;
            }
            throw new ArgumentException("写不成 JSON 的值：" + value.GetType().Name);
        }

        static void Quote(StringBuilder sb, string text)
        {
            sb.Append('"');
            foreach (char c in text)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        public static string Str(IDictionary<string, object> d, string key)
        {
            object v;
            return d.TryGetValue(key, out v) && v is string ? (string)v : null;
        }

        public static bool Bool(IDictionary<string, object> d, string key)
        {
            object v;
            return d.TryGetValue(key, out v) && v is bool && (bool)v;
        }

        public static long Long(IDictionary<string, object> d, string key)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return 0;
            try { return Convert.ToInt64(v); } catch { return 0; }
        }

        public static double Num(IDictionary<string, object> d, string key, double fallback)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            try { return Convert.ToDouble(v); } catch { return fallback; }
        }

        /// <summary>
        /// 读文件时允许别人同时删除或替换它：插件用改名的方式覆盖 board.json，
        /// 只要这边开着文件且没给删除共享，那边的改名就会失败。
        /// </summary>
        public static string ReadShared(string path)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (StreamReader reader = new StreamReader(fs, new UTF8Encoding(false), true))
                    {
                        return reader.ReadToEnd();
                    }
                }
                catch (FileNotFoundException) { return null; }
                catch (DirectoryNotFoundException) { return null; }
                catch (IOException)
                {
                    if (attempt >= 3) return null;
                    Thread.Sleep(30);
                }
                catch (UnauthorizedAccessException)
                {
                    if (attempt >= 3) return null;
                    Thread.Sleep(30);
                }
            }
        }

        // 别的进程正开着目标文件时整体替换会被拒绝（5 拒绝访问，32 共享冲突）；对方读完就放开，稍等再试。
        static readonly int[] ReplaceRetryMs = { 20, 40, 80, 160, 300 };

        /// <summary>先写临时文件再整体替换，读的一方永远看到完整内容。</summary>
        public static void WriteAtomic(string path, string text)
        {
            string dir = Path.GetDirectoryName(path);
            Directory.CreateDirectory(dir);
            string temp = Path.Combine(dir, Path.GetFileNameWithoutExtension(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllText(temp, text, new UTF8Encoding(false));
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    Native.ReplaceFile(temp, path);
                    return;
                }
                catch (System.ComponentModel.Win32Exception e)
                {
                    bool busy = e.NativeErrorCode == 5 || e.NativeErrorCode == 32;
                    if (busy && attempt < ReplaceRetryMs.Length)
                    {
                        Thread.Sleep(ReplaceRetryMs[attempt]);
                        continue;
                    }
                    try { File.Delete(temp); } catch { }
                    throw;
                }
            }
        }
    }

    /// <summary>
    /// 合并 snapshots/、stars/、peers/，并兼容旧 board.json 与 stars.json；变了才通知界面。
    /// 停止请求写到 requests-v2/<会话键>/<轮次键>.stop，只由指定轮次消费。
    /// 每个文件记着上次读到时的修改时间和大小，只重读变了的文件；合并后界面要显示的内容没变就不通知。
    /// </summary>
    sealed class BoardStore : IDisposable
    {
        // 插件每 10 秒写一次；超过一分钟没写，说明没有开着的 Claude 会话在更新它。
        const long StaleAfterMs = 60000;
        // 插件每次刷新（10 秒）都重写自己的 peers 文件；30 秒没写就当它不在了。
        const long PeerAliveMs = 30000;
        // 插件 10 秒内没取走的停止请求会作废，按钮也就不再显示“正在停止”。
        const long StopPendingMs = 10000;

        /// <summary>一个 peers 文件上次读到的内容；Peer 为 null 表示文件内容读不懂，文件不变就不再读。</summary>
        sealed class PeerFile
        {
            public string Stamp;
            public string Id;
            public Peer Peer;
        }

        public readonly string Dir;
        readonly string boardPath;
        readonly string starsPath;
        readonly string starsDir;
        readonly string snapshotsDir;
        readonly string peersDir;
        readonly string requestsDir;
        readonly Dispatcher dispatcher;
        FileSystemWatcher watcher;
        DispatcherTimer poll;
        DispatcherTimer debounce;
        string starsStamp = "";
        HashSet<string> stars;
        sealed class SnapshotFile
        {
            public string Stamp;
            public Snapshot Snapshot;
        }
        readonly Dictionary<string, SnapshotFile> snapshots = new Dictionary<string, SnapshotFile>(StringComparer.Ordinal);
        readonly Dictionary<string, PeerFile> peerFiles = new Dictionary<string, PeerFile>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, Peer> peers = new Dictionary<string, Peer>();
        sealed class PendingStop
        {
            public long At;
            public string TurnId;
        }
        readonly Dictionary<string, PendingStop> stopping = new Dictionary<string, PendingStop>();
        /// <summary>上次通知界面时，界面要显示的内容的摘要。</summary>
        string shown = "";

        public Snapshot Snapshot { get; private set; }
        public event EventHandler Changed;

        public BoardStore(string dir, Dispatcher dispatcher)
        {
            Dir = dir;
            this.dispatcher = dispatcher;
            boardPath = Path.Combine(dir, "board.json");
            starsPath = Path.Combine(dir, "stars.json");
            starsDir = Path.Combine(dir, "stars");
            snapshotsDir = Path.Combine(dir, "snapshots");
            peersDir = Path.Combine(dir, "peers");
            requestsDir = Path.Combine(dir, "requests-v2");
            Snapshot = new Snapshot();
            Load(Clock.Now());
            shown = Summary(Clock.Now());
        }

        public void Start()
        {
            debounce = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
            debounce.Interval = TimeSpan.FromMilliseconds(120);
            debounce.Tick += delegate { debounce.Stop(); CheckForChanges(); };

            // 文件监视偶尔会漏事件（尤其是改名替换），所以再加一个两秒的轮询兜底。
            // 轮询只看文件的修改时间和大小，没变就不读文件。
            poll = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, delegate { CheckForChanges(); }, dispatcher);

            try
            {
                Directory.CreateDirectory(Dir);
                watcher = new FileSystemWatcher(Dir, "*.json");
                // peers/ 在子目录里。
                watcher.IncludeSubdirectories = true;
                watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size;
                FileSystemEventHandler handler = delegate { dispatcher.BeginInvoke(new Action(Nudge)); };
                watcher.Changed += handler;
                watcher.Created += handler;
                watcher.Deleted += handler;
                watcher.Renamed += delegate { dispatcher.BeginInvoke(new Action(Nudge)); };
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception)
            {
                watcher = null;
            }
        }

        /// <summary>文件刚变：等这一阵写完再看，一次替换带来的几个事件只处理一次。</summary>
        void Nudge()
        {
            debounce.Stop();
            debounce.Start();
        }

        public bool IsStale(long now)
        {
            return Snapshot.Exists && now - Snapshot.WrittenAt > StaleAfterMs;
        }

        public void ToggleStar(string id)
        {
            HashSet<string> current = ReadStars();
            if (current == null)
            {
                current = stars != null ? new HashSet<string>(stars) : new HashSet<string>(Snapshot.Rows.Where(r => r.SnapshotStarred).Select(r => r.Id));
            }
            if (!current.Remove(id)) current.Add(id);
            Dictionary<string, object> value = new Dictionary<string, object>();
            value["version"] = 1;
            value["id"] = id;
            value["starred"] = current.Contains(id);
            Json.WriteAtomic(Path.Combine(starsDir, IdentityKey(id) + ".json"), Json.Write(value));
            stars = current;
            starsStamp = "";
            ApplyStars();
            Publish(Clock.Now());
        }

        /// <summary>
        /// 请那个会话停下正在跑的这一轮。只有它的插件还在、这一轮还在跑时才写请求；
        /// 写成功后按钮显示“正在停止”，直到插件报告这一轮结束或请求作废。
        /// </summary>
        public bool RequestStop(Row row)
        {
            if (row == null || !row.CanStop) return false;
            long now = Clock.Now();
            Dictionary<string, object> request = new Dictionary<string, object>();
            request["version"] = 2;
            request["at"] = now;
            request["turnId"] = row.TurnId;
            Json.WriteAtomic(Path.Combine(requestsDir, IdentityKey(row.Id), IdentityKey(row.TurnId) + ".stop"), Json.Write(request));
            stopping[row.Id] = new PendingStop { At = now, TurnId = row.TurnId };
            ApplyPeers(now);
            Publish(now);
            return true;
        }

        /// <summary>会话 id 用作文件名时的写法，和插件的 fileKey 一致。</summary>
        public static string FileKey(string id)
        {
            StringBuilder sb = new StringBuilder(id.Length);
            foreach (char c in id)
            {
                bool plain = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
                sb.Append(plain ? c : '_');
            }
            return sb.ToString();
        }

        /// <summary>和插件 identityKey 相同；转义大写和特殊字符，避免 Windows 文件名碰撞。</summary>
        public static string IdentityKey(string id)
        {
            StringBuilder sb = new StringBuilder("id-");
            foreach (char c in id)
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-') sb.Append(c);
                else sb.Append('_').Append(((int)c).ToString("x4"));
            }
            return sb.ToString();
        }

        /// <summary>
        /// 重读变了的文件，再按时间重算插件是否还在、停止请求是否作废（这些只随时间变）；
        /// 界面要显示的内容和上次通知时不同才通知。
        /// </summary>
        void CheckForChanges()
        {
            long now = Clock.Now();
            Load(now);
            string next = Summary(now);
            if (next == shown) return;
            shown = next;
            Raise();
        }

        void Publish(long now)
        {
            shown = Summary(now);
            Raise();
        }

        void Raise()
        {
            EventHandler handler = Changed;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        void Load(long now)
        {
            LoadBoards();
            string star = StarsStamp();
            if (star != starsStamp)
            {
                HashSet<string> next = ReadStars();
                if (next != null)
                {
                    stars = next;
                    starsStamp = star;
                }
            }
            ApplyStars();
            LoadPeers();
            ApplyPeers(now);
        }

        /// <summary>写者各占一个文件；只在这里选择最新成功列表，失败绝不能覆盖别人的列表。</summary>
        void LoadBoards()
        {
            List<string> files = new List<string>();
            try
            {
                if (File.Exists(boardPath)) files.Add(boardPath);
                if (Directory.Exists(snapshotsDir)) files.AddRange(Directory.GetFiles(snapshotsDir, "*.json"));
            }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
            bool changed = false;
            foreach (string file in files)
            {
                string stamp = Stamp(file);
                SnapshotFile previous;
                if (snapshots.TryGetValue(file, out previous) && previous.Stamp == stamp) continue;
                Snapshot next = ReadBoard(file);
                if (next == null) continue;
                snapshots[file] = new SnapshotFile { Stamp = stamp, Snapshot = next };
                changed = true;
            }
            foreach (string file in snapshots.Keys.Where(file => !files.Contains(file)).ToList())
            {
                snapshots.Remove(file);
                changed = true;
            }
            if (!changed) return;
            // 同请求开始时间按写者文件名 ordinal 排序，避免目录枚举顺序改变结果。
            KeyValuePair<string, SnapshotFile>[] ordered = snapshots.OrderByDescending(pair => pair.Value.Snapshot.RequestedAt)
                .ThenBy(pair => Path.GetFileName(pair.Key), StringComparer.Ordinal).ToArray();
            if (ordered.Length == 0) Snapshot = new Snapshot();
            else
            {
                Snapshot best = ordered[0].Value.Snapshot;
                Snapshot = new Snapshot { Exists = true, RequestedAt = best.RequestedAt, WrittenAt = best.WrittenAt, CheckedAt = best.WrittenAt, Rows = best.Rows };
                Snapshot failure = snapshots.Values.Select(file => file.Snapshot)
                    .Where(value => !string.IsNullOrEmpty(value.Error) && value.CheckedAt >= best.WrittenAt + 20000)
                    .OrderByDescending(value => value.CheckedAt).FirstOrDefault();
                if (failure != null) { Snapshot.CheckedAt = failure.CheckedAt; Snapshot.Error = failure.Error; }
            }
            starsStamp = "";
        }

        string StarsStamp()
        {
            try
            {
                IEnumerable<string> files = new[] { starsPath };
                if (Directory.Exists(starsDir)) files = files.Concat(Directory.GetFiles(starsDir, "*.json"));
                return string.Join("|", files.OrderBy(path => path, StringComparer.Ordinal).Select(path => path + ":" + Stamp(path)));
            }
            catch (IOException) { return "error"; }
            catch (UnauthorizedAccessException) { return "error"; }
        }

        /// <summary>只读新出现或变了的 peers 文件，删掉的文件就忘掉。</summary>
        void LoadPeers()
        {
            FileInfo[] files;
            try
            {
                files = Directory.Exists(peersDir) ? new DirectoryInfo(peersDir).GetFiles("*.json") : new FileInfo[0];
            }
            catch (Exception)
            {
                return;
            }
            bool changed = false;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (FileInfo f in files)
            {
                seen.Add(f.FullName);
                string stamp = f.LastWriteTimeUtc.Ticks + ":" + f.Length;
                PeerFile known;
                if (peerFiles.TryGetValue(f.FullName, out known) && known.Stamp == stamp) continue;
                PeerFile next = ReadPeer(f.FullName, stamp);
                // 正被替换、暂时打不开：保留上次读到的，下次再读。
                if (next == null) continue;
                peerFiles[f.FullName] = next;
                changed = true;
            }
            foreach (string path in peerFiles.Keys.Where(k => !seen.Contains(k)).ToList())
            {
                peerFiles.Remove(path);
                changed = true;
            }
            if (!changed) return;
            Dictionary<string, Peer> result = new Dictionary<string, Peer>();
            foreach (PeerFile pf in peerFiles.Values)
            {
                if (pf.Peer == null) continue;
                Peer other;
                if (!result.TryGetValue(pf.Id, out other) || other.At < pf.Peer.At) result[pf.Id] = pf.Peer;
            }
            peers = result;
        }

        static PeerFile ReadPeer(string file, string stamp)
        {
            string text = Json.ReadShared(file);
            if (text == null) return null;
            PeerFile pf = new PeerFile();
            pf.Stamp = stamp;
            IDictionary<string, object> d;
            try { d = Json.ParseObject(text); }
            catch (Exception) { return pf; }
            string id = d != null ? Json.Str(d, "id") : null;
            if (string.IsNullOrEmpty(id)) return pf;
            pf.Id = id;
            pf.Peer = new Peer();
            pf.Peer.At = Json.Long(d, "at");
            pf.Peer.Running = Json.Bool(d, "running");
            pf.Peer.TurnId = Json.Long(d, "version") == 2 ? Json.Str(d, "turnId") : null;
            pf.Peer.Activity = Json.Str(d, "activity") ?? "";
            pf.Peer.Answer = Json.Str(d, "answer") ?? "";
            return pf;
        }

        /// <summary>
        /// 把各会话的实时动态合进行里。插件说这一轮在跑、快照却还记着已完成或已停下时，
        /// 以插件为准（快照最多晚 10 秒）。
        /// </summary>
        void ApplyPeers(long now)
        {
            if (stopping.Count > 0)
            {
                foreach (string id in stopping.Keys.ToList())
                {
                    Peer peer;
                    bool running = peers.TryGetValue(id, out peer) && peer.Running && now - peer.At <= PeerAliveMs;
                    if (!running || peer.TurnId != stopping[id].TurnId || now - stopping[id].At > StopPendingMs) stopping.Remove(id);
                }
            }
            foreach (Row row in Snapshot.Rows)
            {
                Peer peer;
                bool known = peers.TryGetValue(row.Id, out peer);
                row.PeerAlive = known && now - peer.At <= PeerAliveMs;
                row.TurnRunning = row.PeerAlive && peer.Running;
                row.TurnId = row.TurnRunning ? peer.TurnId : null;
                row.Activity = row.TurnRunning ? peer.Activity ?? "" : "";
                row.Answer = known ? peer.Answer ?? "" : "";
                row.Stopping = row.TurnRunning && stopping.ContainsKey(row.Id);
                Group group = GroupOf(row.Mark, row.IsRunning);
                if (row.TurnRunning && (group == Group.Done || group == Group.Stopped)) group = Group.Running;
                row.Group = group;
            }
        }

        /// <summary>
        /// 界面要显示的内容的摘要。数据没过期时，写入、检查的时间和报错都不显示，
        /// 所以不算进来：各会话每 10 秒更新自己的快照，只要内容没变就不用重画。
        /// </summary>
        string Summary(long now)
        {
            Snapshot snap = Snapshot;
            StringBuilder sb = new StringBuilder(64 + snap.Rows.Count * 96);
            bool stale = IsStale(now);
            sb.Append(snap.Exists).Append('|').Append(stale).Append('|');
            if (!snap.Exists || stale) sb.Append(snap.WrittenAt).Append('|').Append(snap.CheckedAt).Append('|').Append(snap.Error);
            sb.Append('\n');
            foreach (Row row in snap.Rows)
            {
                sb.Append(row.Id).Append('|').Append(row.Title).Append('|').Append(row.Project).Append('|')
                  .Append(row.Mark).Append('|').Append(row.Link).Append('|').Append(row.IsRunning).Append(row.Starred)
                  .Append(row.PeerAlive).Append(row.TurnRunning).Append(row.Stopping).Append((int)row.Group).Append('|').Append(row.TurnId).Append('|')
                  .Append(row.LastActivityAt).Append('|').Append(row.Activity).Append('|').Append(row.Answer).Append('\n');
            }
            return sb.ToString();
        }

        void ApplyStars()
        {
            foreach (Row row in Snapshot.Rows)
            {
                row.Starred = stars != null ? stars.Contains(row.Id) : row.SnapshotStarred;
            }
        }

        static string Stamp(string path)
        {
            try
            {
                FileInfo info = new FileInfo(path);
                if (!info.Exists) return "missing";
                return info.LastWriteTimeUtc.Ticks + ":" + info.Length;
            }
            catch (Exception)
            {
                return "error";
            }
        }

        Snapshot ReadBoard(string path)
        {
            string text = Json.ReadShared(path);
            if (text == null) return null;
            IDictionary<string, object> root;
            try
            {
                root = Json.ParseObject(text);
            }
            catch (Exception)
            {
                return null;
            }
            if (root == null) return null;

            Snapshot snap = new Snapshot();
            snap.Exists = true;
            snap.WrittenAt = Json.Long(root, "writtenAt");
            snap.RequestedAt = root.ContainsKey("requestedAt") ? Json.Long(root, "requestedAt") : snap.WrittenAt;
            snap.CheckedAt = root.ContainsKey("checkedAt") ? Json.Long(root, "checkedAt") : snap.WrittenAt;
            snap.Error = Json.Str(root, "error");
            object rowsValue;
            List<object> list = root.TryGetValue("rows", out rowsValue) ? rowsValue as List<object> : null;
            if (list == null) return snap;
            foreach (object item in list)
            {
                IDictionary<string, object> d = item as IDictionary<string, object>;
                if (d == null) continue;
                Row row = new Row();
                row.Id = Json.Str(d, "id");
                if (string.IsNullOrEmpty(row.Id)) continue;
                row.Title = Json.Str(d, "title") ?? "未命名会话";
                row.Project = Json.Str(d, "project") ?? "";
                row.Mark = Json.Str(d, "mark");
                row.Link = Json.Str(d, "link");
                row.IsRunning = Json.Bool(d, "isRunning");
                row.SnapshotStarred = Json.Bool(d, "starred");
                row.LastActivityAt = Json.Long(d, "lastActivityAt");
                row.Group = GroupOf(row.Mark, row.IsRunning);
                snap.Rows.Add(row);
            }
            return snap;
        }

        HashSet<string> ReadStars()
        {
            try
            {
                HashSet<string> current;
                if (File.Exists(starsPath))
                {
                    string text = Json.ReadShared(starsPath);
                    if (text == null) return null;
                    List<object> list = Json.Parse(text) as List<object>;
                    if (list == null) return null;
                    current = new HashSet<string>(list.OfType<string>());
                }
                else current = new HashSet<string>(Snapshot.Rows.Where(row => row.SnapshotStarred).Select(row => row.Id));
                if (Directory.Exists(starsDir))
                {
                    foreach (string file in Directory.GetFiles(starsDir, "*.json"))
                    {
                        string text = Json.ReadShared(file);
                        if (text == null) return null;
                        IDictionary<string, object> value = Json.ParseObject(text);
                        if (value == null || Json.Long(value, "version") != 1) return null;
                        string id = Json.Str(value, "id");
                        object desired;
                        if (id == null || Path.GetFileName(file) != IdentityKey(id) + ".json" || !value.TryGetValue("starred", out desired) || !(desired is bool)) return null;
                        if ((bool)desired) current.Add(id);
                        else current.Remove(id);
                    }
                }
                return current;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>和插件的 groupOf 保持一致。</summary>
        public static Group GroupOf(string mark, bool isRunning)
        {
            switch (mark)
            {
                case "needs_input": return Group.Waiting;
                case "failed": return Group.Failed;
                case "working": return Group.Running;
                case "unread": return Group.Done;
                case "idle": return Group.Stopped;
                default: return isRunning ? Group.Running : Group.Stopped;
            }
        }

        public void Dispose()
        {
            if (watcher != null) watcher.Dispose();
            if (poll != null) poll.Stop();
            if (debounce != null) debounce.Stop();
        }
    }

    /// <summary>界面要显示的分组结果。</summary>
    sealed class BoardView
    {
        const long RecentMs = 24L * 60 * 60 * 1000;

        public readonly List<Row> Waiting = new List<Row>();
        public readonly List<Row> Failed = new List<Row>();
        public readonly List<Row> Done = new List<Row>();
        public readonly List<Row> Running = new List<Row>();
        public readonly List<Row> Stopped = new List<Row>();
        /// <summary>筛选之前快照里一共有几行。</summary>
        public int TotalRows;

        public int Visible
        {
            get { return Waiting.Count + Failed.Count + Done.Count + Running.Count + Stopped.Count; }
        }

        public static BoardView Build(Snapshot snapshot, bool starredOnly, long now)
        {
            BoardView view = new BoardView();
            view.TotalRows = snapshot.Rows.Count;
            foreach (Row row in snapshot.Rows)
            {
                if (starredOnly && !row.Starred) continue;
                switch (row.Group)
                {
                    case Group.Waiting: view.Waiting.Add(row); break;
                    case Group.Failed: view.Failed.Add(row); break;
                    case Group.Done: view.Done.Add(row); break;
                    case Group.Running: view.Running.Add(row); break;
                    default:
                        // “全部”只列 24 小时内停下的；“关注”列出所有关注的会话。
                        if (starredOnly || now - row.LastActivityAt <= RecentMs) view.Stopped.Add(row);
                        break;
                }
            }
            foreach (List<Row> list in new[] { view.Waiting, view.Failed, view.Done, view.Running, view.Stopped })
            {
                list.Sort((a, b) => b.LastActivityAt.CompareTo(a.LastActivityAt));
            }
            return view;
        }
    }

    static class TimeText
    {
        static long Seconds(long at, long now)
        {
            return Math.Max(0, (now - at) / 1000);
        }

        static string Span(long s)
        {
            if (s < 3600) return Math.Max(1, s / 60) + " 分钟";
            if (s < 86400) return (s / 3600) + " 小时";
            return (s / 86400) + " 天";
        }

        /// <summary>“刚刚”“8 分钟前”“3 天前”。</summary>
        public static string Ago(long at, long now)
        {
            long s = Seconds(at, now);
            return s < 60 ? "刚刚" : Span(s) + "前";
        }

        /// <summary>浮窗卡片右侧的时间：“刚刚”“14 分钟”。</summary>
        public static string Short(long at, long now)
        {
            long s = Seconds(at, now);
            return s < 60 ? "刚刚" : Span(s);
        }

        public static string Waited(long at, long now)
        {
            long s = Seconds(at, now);
            return s < 60 ? "刚开始等" : "等了 " + Span(s);
        }
    }

    /// <summary>窗口自己的偏好，存在数据目录的 window.json 里。</summary>
    sealed class Settings
    {
        public string Mode = "full";
        public string View = "all";
        public bool Pinned;
        public bool IdleOpen;
        public bool IslandStarred;
        /// <summary>浮窗吸在哪条屏幕边上：平时缩成边上的一小块，指针移上去再展开。</summary>
        public DockEdge IslandDock;
        /// <summary>
        /// 窗口位置存物理像素：几块显示器缩放比例不同时，DIP 坐标说不清落在哪块屏上。大小存 DIP，换到哪块屏上看着都一样大。
        /// </summary>
        public double FullX = double.NaN;
        public double FullY = double.NaN;
        public double FullWidth = 360;
        public double FullHeight = 560;
        /// <summary>浮窗窗口左上角（物理像素）。为了让卡片放得下临时往上挪时，存的是本来的位置。</summary>
        public double IslandX = double.NaN;
        public double IslandY = double.NaN;

        string path;

        public static Settings Load(string dir)
        {
            Settings s = new Settings();
            s.path = Path.Combine(dir, "window.json");
            string text = Json.ReadShared(s.path);
            if (text == null) return s;
            try
            {
                IDictionary<string, object> d = Json.ParseObject(text);
                if (d == null) return s;
                s.Mode = Json.Str(d, "mode") == "island" ? "island" : "full";
                s.View = Json.Str(d, "view") == "starred" ? "starred" : "all";
                s.Pinned = Json.Bool(d, "pinned");
                s.IdleOpen = Json.Bool(d, "idleOpen");
                s.IslandStarred = Json.Bool(d, "islandStarred");
                switch (Json.Str(d, "islandDock"))
                {
                    case "top": s.IslandDock = DockEdge.Top; break;
                    case "left": s.IslandDock = DockEdge.Left; break;
                    case "right": s.IslandDock = DockEdge.Right; break;
                    default:
                        // 只能吸顶边时存的是 islandDocked。
                        s.IslandDock = Json.Bool(d, "islandDocked") ? DockEdge.Top : DockEdge.None;
                        break;
                }
                s.FullWidth = Math.Max(320, Json.Num(d, "fullWidth", 360));
                s.FullHeight = Math.Max(360, Json.Num(d, "fullHeight", 560));
                // 以前的版本存的是 DIP（物理像素除以系统缩放比例），读到旧键就换算过来，下次存成新键。
                double legacy = Native.SystemScale();
                s.FullX = Json.Num(d, "fullX", Json.Num(d, "fullLeft", double.NaN) * legacy);
                s.FullY = Json.Num(d, "fullY", Json.Num(d, "fullTop", double.NaN) * legacy);
                s.IslandX = Json.Num(d, "islandX", Json.Num(d, "islandLeft", double.NaN) * legacy);
                s.IslandY = Json.Num(d, "islandY", Json.Num(d, "islandTop", double.NaN) * legacy);
            }
            catch (Exception) { }
            return s;
        }

        public void Save()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["mode"] = Mode;
            d["view"] = View;
            d["pinned"] = Pinned;
            d["idleOpen"] = IdleOpen;
            d["islandStarred"] = IslandStarred;
            if (IslandDock != DockEdge.None) d["islandDock"] = IslandDock.ToString().ToLowerInvariant();
            if (!double.IsNaN(FullX)) d["fullX"] = Math.Round(FullX);
            if (!double.IsNaN(FullY)) d["fullY"] = Math.Round(FullY);
            d["fullWidth"] = Math.Round(FullWidth);
            d["fullHeight"] = Math.Round(FullHeight);
            if (!double.IsNaN(IslandX)) d["islandX"] = Math.Round(IslandX);
            if (!double.IsNaN(IslandY)) d["islandY"] = Math.Round(IslandY);
            try { Json.WriteAtomic(path, Json.Write(d)); } catch (Exception) { }
        }
    }
}

