using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace MoonlitTails.Gameplay.Reactions
{
    /// <summary>
    /// Customer reaction lines from the reaction model, without ever making the game wait.
    ///
    /// Two sources:
    /// - <b>Live:</b> the team's reaction gateway (a small server on one of our PCs, reached through a tunnel URL).
    ///   Lines are fetched in the background while a customer walks in, so they're ready before they're needed.
    /// - <b>Shipped:</b> <c>Resources/Reactions/reaction_bank.json</c>, a few pre-made lines for every character and
    ///   event, built into the game. Used whenever no live line is ready (offline, server off, slow network).
    ///
    /// Server settings come from <c>Resources/Reactions/server.json</c> (not in git: it holds the key):
    /// <c>{"urls":["https://….trycloudflare.com"],"key":"…"}</c>. Without it the game just uses the shipped lines.
    /// <see cref="Line"/> returns null only for a character or tag the model doesn't know: callers keep their own line.
    /// </summary>
    public class ReactionService : MonoBehaviour
    {
        public const string BankResource = "Reactions/reaction_bank";
        public const string ServerResource = "Reactions/server";

        [Serializable] class BankEntry { public string c; public string t; public string[] l; }
        [Serializable] class Bank { public string model; public BankEntry[] entries; }
        [Serializable] public class ServerConfig { public string[] urls; public string key; }
        [Serializable] class Health { public bool ok; public bool llama; }
        [Serializable] class Request { public string character; public string tag; public int n; }
        [Serializable] class Reply { public string[] lines; public int ms; }

        public static ReactionService Instance { get; private set; }

        [Tooltip("Live lines kept ready per character and event.")]
        [SerializeField] int readyPerTag = 2;
        [Tooltip("Seconds a request may take before the shipped lines are used instead.")]
        [SerializeField] int requestTimeout = 15;
        [Tooltip("While no server answers, how often to look again (seconds).")]
        [SerializeField] float recheckSeconds = 60f;

        readonly Dictionary<string, string[]> shipped = new Dictionary<string, string[]>();
        readonly Dictionary<string, Queue<string>> live = new Dictionary<string, Queue<string>>();
        readonly Dictionary<string, string> lastSaid = new Dictionary<string, string>();
        readonly List<(string character, string tag)> wanted = new List<(string, string)>();
        readonly HashSet<string> queued = new HashSet<string>();
        ServerConfig config;
        bool working;
        float nextCheck, nextFetch;
        System.Random rng = new System.Random();

        /// <summary>The server in use, or null when only shipped lines are available.</summary>
        public string Server { get; private set; }
        public bool Online => Server != null;
        public int ShippedCount { get; private set; }
        public int LiveServed { get; private set; }
        public int ShippedServed { get; private set; }
        public int LiveFetched { get; private set; }
        public int FailedRequests { get; private set; }
        /// <summary>Milliseconds the last successful request took, end to end (network + model).</summary>
        public int LastRequestMs { get; private set; }
        /// <summary>True once the first server check is finished (online or not).</summary>
        public bool Checked { get; private set; }

        /// <summary>The service, made on first use (no scene setup needed).</summary>
        public static ReactionService Ensure()
        {
            if (Instance) return Instance;
            var go = new GameObject("Reaction Service");
            DontDestroyOnLoad(go);
            return go.AddComponent<ReactionService>();
        }

        static string Key(string character, string tag) => character + "|" + tag;

        /// <summary>
        /// The name the model knows this character's voice by. The twins were trained the other way round from the story
        /// (the model's "Haon" is bubbly, its "Hajun" smooth), so they swap here until the model is retrained.
        /// </summary>
        public static string ModelName(string character)
            => string.Equals(character, "Haon", StringComparison.OrdinalIgnoreCase) ? "Hajun"
             : string.Equals(character, "Hajun", StringComparison.OrdinalIgnoreCase) ? "Haon"
             : character;

        void Awake()
        {
            if (Instance && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            LoadShipped();
            string json = ServerFileNextToGame();
            if (json == null) { var cfg = Resources.Load<TextAsset>(ServerResource); if (cfg) json = cfg.text; }
            if (json != null) UseServers(JsonUtility.FromJson<ServerConfig>(json));
            else Checked = true;
        }

        /// <summary>
        /// On Windows (and other desktop builds): a server.json next to the game's .exe wins over the one built in, so a
        /// new tunnel address only needs the file swapped, not a new build. Null when there's none (or on the Quest).
        /// </summary>
        static string ServerFileNextToGame()
        {
            if (Application.isEditor || Application.platform == RuntimePlatform.Android) return null;
            try
            {
                string path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath) ?? "", "server.json");
                if (!System.IO.File.Exists(path)) return null;
                Debug.Log("[Moonlit] Reactions: using the server.json next to the game");
                return System.IO.File.ReadAllText(path);
            }
            catch (Exception e) { Debug.LogWarning("[Moonlit] Reactions: couldn't read the server.json next to the game: " + e.Message); return null; }
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void LoadShipped()
        {
            var text = Resources.Load<TextAsset>(BankResource);
            if (!text) { Debug.LogWarning("[Moonlit] Reactions: no shipped line bank in Resources/" + BankResource); return; }
            var bank = JsonUtility.FromJson<Bank>(text.text);
            foreach (var e in bank.entries)
                if (e.l != null && e.l.Length > 0) { shipped[Key(e.c, e.t)] = e.l; ShippedCount += e.l.Length; }
            Debug.Log($"[Moonlit] Reactions: {ShippedCount} shipped lines for {shipped.Count} character/event pairs");
        }

        /// <summary>Points the service at these servers (first that answers wins). Tests use it too.</summary>
        public void UseServers(ServerConfig cfg)
        {
            config = cfg;
            Server = null;
            Checked = false;
            nextCheck = 0f;
        }

        /// <summary>True if the shipped bank (or a live line) can voice this character and event.</summary>
        public bool Knows(string character, string tag) => shipped.ContainsKey(Key(ModelName(character), tag));

        /// <summary>
        /// A line for this character and event: a live one if ready, otherwise a shipped one (never the same as
        /// last time). Asks the server to refill in the background. Null if the model doesn't know them.
        /// </summary>
        public string Line(string character, string tag)
        {
            character = ModelName(character);
            string k = Key(character, tag);
            string line = null;
            if (live.TryGetValue(k, out var q) && q.Count > 0) { line = q.Dequeue(); LiveServed++; }
            else if (shipped.TryGetValue(k, out var options))
            {
                lastSaid.TryGetValue(k, out var last);
                line = options[rng.Next(options.Length)];
                if (options.Length > 1 && line == last) line = options[(Array.IndexOf(options, line) + 1) % options.Length];
                ShippedServed++;
            }
            if (line != null) lastSaid[k] = line;
            if (shipped.ContainsKey(k)) Want(character, tag);   // character is already the model's name here
            return line;
        }

        /// <summary>Starts fetching live lines for these events in the background (call it when a customer arrives).</summary>
        public void Prefetch(string character, IEnumerable<string> tags)
        {
            string voice = ModelName(character);
            foreach (var t in tags) if (Knows(character, t)) Want(voice, t);
        }

        void Want(string character, string tag)
        {
            if (config == null || config.urls == null || config.urls.Length == 0) return;
            string k = Key(character, tag);
            if (live.TryGetValue(k, out var q) && q.Count >= readyPerTag) return;
            if (queued.Add(k)) wanted.Add((character, tag));
        }

        void Update()
        {
            if (working || config == null || config.urls == null || config.urls.Length == 0) return;
            if (!Online)
            {
                if (Time.unscaledTime >= nextCheck) StartCoroutine(FindServer());
                return;
            }
            if (wanted.Count > 0 && Time.unscaledTime >= nextFetch)
            {
                var next = wanted[0];
                wanted.RemoveAt(0);
                StartCoroutine(Fetch(next.character, next.tag));
            }
        }

        IEnumerator FindServer()
        {
            working = true;
            foreach (var url in config.urls)
            {
                if (string.IsNullOrWhiteSpace(url)) continue;
                using var www = UnityWebRequest.Get(url.TrimEnd('/') + "/health");
                www.timeout = 8;
                yield return www.SendWebRequest();
                if (www.result != UnityWebRequest.Result.Success) continue;
                var h = JsonUtility.FromJson<Health>(www.downloadHandler.text);
                if (h != null && h.ok && h.llama)
                {
                    Server = url.TrimEnd('/');
                    Debug.Log("[Moonlit] Reactions: live lines from " + Server);
                    break;
                }
            }
            if (!Online)
            {
                // a brand-new tunnel address can take a minute before the headset can look it up: try more often at first
                nextCheck = Time.unscaledTime + (Time.unscaledTime < 120f ? Mathf.Min(15f, recheckSeconds) : recheckSeconds);
                if (!Checked) Debug.Log("[Moonlit] Reactions: no server answered, using the shipped lines");
            }
            Checked = true;
            working = false;
        }

        IEnumerator Fetch(string character, string tag)
        {
            working = true;
            if (config == null) { working = false; yield break; }
            string k = Key(character, tag);
            if (!live.TryGetValue(k, out var q)) live[k] = q = new Queue<string>();
            int need = Mathf.Clamp(readyPerTag - q.Count, 1, 3);
            var body = JsonUtility.ToJson(new Request { character = character, tag = tag, n = need });
            float t0 = Time.realtimeSinceStartup;
            using (var www = new UnityWebRequest(Server + "/reaction", "POST"))
            {
                www.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                www.downloadHandler = new DownloadHandlerBuffer();
                www.SetRequestHeader("Content-Type", "application/json");
                www.SetRequestHeader("X-Moonlit-Key", config.key ?? "");
                www.timeout = requestTimeout;
                yield return www.SendWebRequest();
                if (www.result == UnityWebRequest.Result.Success)
                {
                    var reply = JsonUtility.FromJson<Reply>(www.downloadHandler.text);
                    if (reply?.lines != null) foreach (var l in reply.lines) if (!string.IsNullOrWhiteSpace(l)) { q.Enqueue(l); LiveFetched++; }
                    LastRequestMs = Mathf.RoundToInt((Time.realtimeSinceStartup - t0) * 1000f);
                }
                else
                {
                    FailedRequests++;
                    nextFetch = Time.unscaledTime + 5f;   // back off a little (busy server, rate limit, bad network)
                    if (www.responseCode == 401)
                    {
                        Debug.LogWarning("[Moonlit] Reactions: the server refused our key (server.json), using the shipped lines");
                        config = null;
                        Server = null;
                    }
                    // the server went away (or the network did): shipped lines until it's back
                    if (www.result == UnityWebRequest.Result.ConnectionError || www.responseCode >= 500)
                    {
                        Debug.Log($"[Moonlit] Reactions: {Server} stopped answering ({www.error}), using the shipped lines");
                        Server = null;
                        nextCheck = Time.unscaledTime + recheckSeconds;
                    }
                }
            }
            queued.Remove(k);
            working = false;
        }
    }
}
