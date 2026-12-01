using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MoonlitTails.Drinks;
using MoonlitTails.Gameplay;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;

namespace MoonlitTails.EditorTools
{
    /// <summary>
    /// The script for the editor's DemoVideoRecorder (editor only: it sits outside DevTools/Editor because Unity can't
    /// add a component from an Editor folder): a camera that eases between shots, props moved by an invisible
    /// hand through the real game rules (pouring, shaking, stirring, ice, garnish, serving, reset), and every frame
    /// piped into ffmpeg. Game time runs at exactly 1/30 s per frame, so the video plays at real speed however slow
    /// the rendering is. Captions are burned in at the end.
    /// </summary>
    [DefaultExecutionOrder(10000)]   // after the floating labels have turned to face the camera
    public class DemoDirector : MonoBehaviour
    {
        public const int Fps = 30;
        public int width = 1920, height = 1080;
        public Action<bool> Done;

        // output
        Camera cam;
        RenderTexture rt;
        Texture2D frame;
        Process ffmpeg;
        readonly System.Text.StringBuilder ffmpegErrors = new System.Text.StringBuilder();
        byte[] frameBytes;
        Stream pipe;
        int frames;
        string dir, rawPath, finalPath;
        bool failed;
        float Now => frames / (float)Fps;

        // camera: eases toward the goal shot
        Vector3 camPos, camLook, goalPos, goalLook;
        float camFov = 60f, goalFov = 60f, ease = 2.2f;

        // captions
        readonly List<(float start, float end, string text)> captions = new List<(float, float, string)>();
        string captionText;
        float captionStart;

        // the bar
        Vector3 serve, player, eye, fwd, right;
        DrinkGame game;
        ServeStation station;
        readonly Dictionary<Transform, Quaternion> upright = new Dictionary<Transform, Quaternion>();

        // ------------------------------------------------------------------ setup and capture
        void Start()
        {
            Time.captureDeltaTime = 1f / Fps;
            dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Captures", "Demo"));
            Directory.CreateDirectory(dir);
            rawPath = Path.Combine(dir, "demo_raw.mp4");
            finalPath = Path.Combine(dir, "moonlit_tails_milestone4.mp4");

            // the simulator would move the rig and hands around; Play mode changes are thrown away afterwards
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                if (mb && mb.GetType().Name.Contains("Simulator")) mb.gameObject.SetActive(false);

            game = FindFirstObjectByType<DrinkGame>();
            if (!game || !game.Station || !game.PlayerSpot)
                throw new InvalidOperationException("the bar scene has no ready Drink Game (with its serve station and player spot)");
            station = game.Station;
            serve = station.ServeSpot.position;
            player = game.PlayerSpot.position;
            fwd = serve - player; fwd.y = 0; fwd.Normalize();
            right = Vector3.Cross(Vector3.up, fwd);
            eye = player + Vector3.up * 1.6f;
            foreach (var p in PropRespawn.All) upright[p.transform] = p.transform.rotation;

            foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None)) c.enabled = false;
            cam = new GameObject("Demo Camera").AddComponent<Camera>();
            cam.enabled = false;   // rendered by hand below, once per frame
            cam.nearClipPlane = 0.02f; cam.farClipPlane = 80f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.05f, 0.06f, 0.14f);
            var data = cam.GetUniversalAdditionalCameraData();
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            cam.targetTexture = rt;
            cam.aspect = (float)width / height;
            frame = new Texture2D(width, height, TextureFormat.RGB24, false);

            StartFfmpeg();
            StartCoroutine(Safe(Script()));
        }

        /// <summary>Runs the script (and the steps it waits on) so that an exception ends the video instead of hanging it.</summary>
        IEnumerator Safe(IEnumerator root)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                bool moved;
                try { moved = stack.Peek().MoveNext(); }
                catch (Exception e) { Debug.LogException(e); failed = true; Finish(); yield break; }
                if (!moved) { stack.Pop(); continue; }
                if (stack.Peek().Current is IEnumerator inner) { stack.Push(inner); continue; }
                yield return stack.Peek().Current;
            }
        }

        void StartFfmpeg()
        {
            var info = new ProcessStartInfo("ffmpeg",
                $"-y -loglevel error -f rawvideo -pix_fmt rgb24 -s {width}x{height} -r {Fps} -i - " +
                $"-vf vflip -c:v libx264 -preset veryfast -crf 18 -pix_fmt yuv420p \"{rawPath}\"")
            {
                UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true, CreateNoWindow = true,
            };
            ffmpeg = Process.Start(info);
            // read stderr as it comes, so a chatty ffmpeg can't fill the pipe and block both sides
            ffmpeg.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (ffmpegErrors) ffmpegErrors.AppendLine(e.Data); };
            ffmpeg.BeginErrorReadLine();
            pipe = ffmpeg.StandardInput.BaseStream;
        }

        void LateUpdate()
        {
            if (cam == null || pipe == null) return;
            float k = 1f - Mathf.Exp(-ease * Time.deltaTime);
            camPos = Vector3.Lerp(camPos, goalPos, k);
            camLook = Vector3.Lerp(camLook, goalLook, k);
            camFov = Mathf.Lerp(camFov, goalFov, k);
            cam.transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(camLook - camPos, Vector3.up));
            cam.fieldOfView = camFov;

            // labels face whatever camera they last saw: make them face this one, every frame
            foreach (var l in FindObjectsByType<FloatingLabel>(FindObjectsSortMode.None))
            {
                l.ViewCamera = cam;
                Vector3 away = l.transform.position - camPos;
                if (away.sqrMagnitude > 1e-6f) l.transform.rotation = Quaternion.LookRotation(away, Vector3.up);
            }

            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            frame.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            RenderTexture.active = prev;
            var bytes = frame.GetRawTextureData<byte>();
            if (frameBytes == null || frameBytes.Length != bytes.Length) frameBytes = new byte[bytes.Length];
            bytes.CopyTo(frameBytes);
            try { pipe.Write(frameBytes, 0, frameBytes.Length); }
            catch (Exception e) { Debug.LogError("[Moonlit] Demo: ffmpeg stopped taking frames: " + e.Message); failed = true; Finish(); return; }
            frames++;
        }

        void Finish()
        {
            if (pipe == null) return;
            Caption(null);
            try { pipe.Close(); } catch { }
            pipe = null;
            ffmpeg.WaitForExit();
            string err;
            lock (ffmpegErrors) err = ffmpegErrors.ToString();
            if (ffmpeg.ExitCode != 0) { Debug.LogError("[Moonlit] Demo: ffmpeg failed: " + err); failed = true; }
            ffmpeg.Dispose();
            ffmpeg = null;
            Time.captureDeltaTime = 0;

            if (!failed)
            {
                string srt = Path.Combine(dir, "captions.srt");
                File.WriteAllText(srt, Srt());
                // burn the captions in: a soft box along the bottom
                string style = "FontName=DejaVu Sans,FontSize=15,PrimaryColour=&H00F5F8FF,OutlineColour=&H90140E10,BorderStyle=3,Outline=7,Shadow=0,MarginV=22";
                using var burn = Process.Start(new ProcessStartInfo("ffmpeg",
                    $"-y -loglevel error -i \"{rawPath}\" -vf \"subtitles=captions.srt:force_style='{style}'\" " +
                    $"-c:v libx264 -preset medium -crf 20 -pix_fmt yuv420p -movflags +faststart \"{finalPath}\"")
                { UseShellExecute = false, RedirectStandardError = true, WorkingDirectory = dir, CreateNoWindow = true });
                string burnErr = burn.StandardError.ReadToEnd();
                burn.WaitForExit();
                if (burn.ExitCode != 0) { Debug.LogError("[Moonlit] Demo: burning captions failed: " + burnErr); failed = true; }
            }
            Debug.Log(failed ? "[Moonlit] Demo: failed" : $"[Moonlit] Demo: {frames} frames ({Now:F1} s) -> {finalPath}");
            Done?.Invoke(!failed);
        }

        void OnDestroy()
        {
            if (cam) cam.targetTexture = null;
            if (rt) { rt.Release(); Destroy(rt); }
            if (frame) Destroy(frame);
            if (ffmpeg != null) { try { if (!ffmpeg.HasExited) ffmpeg.Kill(); } catch { } ffmpeg.Dispose(); ffmpeg = null; }
            Time.captureDeltaTime = 0;
        }

        // ------------------------------------------------------------------ captions
        void Caption(string text)
        {
            if (captionText != null && Now > captionStart) captions.Add((captionStart, Now, captionText));
            captionText = text;
            captionStart = Now;
        }

        string Srt()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < captions.Count; i++)
            {
                var (s, e, t) = captions[i];
                sb.AppendLine((i + 1).ToString());
                sb.AppendLine($"{Stamp(s)} --> {Stamp(e)}");
                sb.AppendLine(t);
                sb.AppendLine();
            }
            return sb.ToString();
        }

        static string Stamp(float t)
        {
            var ts = TimeSpan.FromSeconds(t);
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00},{3:000}", (int)ts.TotalHours, ts.Minutes, ts.Seconds, ts.Milliseconds);
        }

        // ------------------------------------------------------------------ camera
        void Shot(Vector3 pos, Vector3 look, float fov = 60f, float speed = 2.2f)
        {
            goalPos = pos; goalLook = look; goalFov = fov; ease = speed;
        }

        void Cut(Vector3 pos, Vector3 look, float fov = 60f)
        {
            camPos = goalPos = pos; camLook = goalLook = look; camFov = goalFov = fov;
        }

        /// <summary>From the player's eye, zoomed so the bounds fill most of the frame.</summary>
        void FromEye(Bounds b, float fill = 0.75f, Vector3? from = null)
        {
            Vector3 p = from ?? eye;
            float d = Mathf.Max(0.3f, Vector3.Distance(p, b.center));
            float fov = Mathf.Clamp(2f * Mathf.Atan(b.extents.magnitude / fill / d) * Mathf.Rad2Deg, 8f, 70f);
            Shot(p, b.center, fov);
        }

        /// <summary>A close look at the counter around a point, from the player's side, slightly above.</summary>
        void CounterShot(Vector3 at, float back = 0.5f, float up = 0.62f, float side = 0f, float fov = 50f)
        {
            Shot(at - fwd * back + Vector3.up * up + right * side, at + Vector3.up * 0.06f, fov);
        }

        // ------------------------------------------------------------------ props
        DrinkContainer Vessel(ContainerKind k) => DrinkContainer.All.First(c => c.kind == k);
        DrinkContainer GlassOf(string v) => DrinkContainer.All
            .Where(c => c.IsGlass && c.variant == v)
            .OrderBy(c => Vector3.Distance(c.transform.position, player)).First();
        IngredientSource Source(Ingredient i) => FindObjectsByType<IngredientSource>(FindObjectsSortMode.None)
            .Where(s => s.Ingredient == i)
            .OrderBy(s => Vector3.Distance(s.transform.position, player)).First();
        Garnish GarnishOf(string color) => FindObjectsByType<Garnish>(FindObjectsSortMode.None)
            .Where(g => g.color == color)
            .OrderBy(g => Vector3.Distance(g.transform.position, serve)).First();

        Quaternion Upright(Component c) => upright.TryGetValue(c.transform, out var q) ? q : c.transform.rotation;

        static void Hold(Component c)
        {
            if (!c.TryGetComponent<Rigidbody>(out var rb)) return;
            if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            rb.isKinematic = true;
        }

        static void SetPose(Component c, Vector3 pos, Quaternion rot)
        {
            c.transform.SetPositionAndRotation(pos, rot);
            if (c.TryGetComponent<Rigidbody>(out var rb)) { rb.position = pos; rb.rotation = rot; }
            Physics.SyncTransforms();
        }

        /// <summary>Where to put a prop, upright, so its base stands on the counter at a point.</summary>
        Vector3 OnCounter(Component c, Vector3 at)
        {
            var keep = (c.transform.position, c.transform.rotation);
            c.transform.rotation = Upright(c);
            var b = MeshBounds(c.transform);
            Vector3 pos = c.transform.position + new Vector3(at.x - b.center.x, serve.y + 0.002f - b.min.y, at.z - b.center.z);
            c.transform.SetPositionAndRotation(keep.position, keep.rotation);
            return pos;
        }

        /// <summary>Bounds of the visible meshes only (a prop's hidden pour stream sits at the world origin).</summary>
        static Bounds MeshBounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).ToArray();
            if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>Carry a prop to a pose, lifted a little on the way like a hand would.</summary>
        IEnumerator Move(Component c, Vector3 to, Quaternion rot, float seconds, float lift = 0.08f)
        {
            Hold(c);
            Vector3 from = c.transform.position; Quaternion r0 = c.transform.rotation;
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                float u = Mathf.SmoothStep(0, 1, t / seconds);
                SetPose(c, Vector3.Lerp(from, to, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * lift, Quaternion.Slerp(r0, rot, u));
                yield return null;
            }
            SetPose(c, to, rot);
        }

        IEnumerator SetDown(Component c, Vector3 at, float seconds = 0.8f) => Move(c, OnCounter(c, at), Upright(c), seconds);

        /// <summary>Bring a bottle or cup over a container, tip it until one pour lands, then tilt it back.</summary>
        IEnumerator Pour(Component c, DrinkContainer into, int pours = 1)
        {
            var spout = c.GetComponent<Pourer>();
            Quaternion up = Upright(c);
            // tip toward the container, seen side-on from the player
            Vector3 toward = into.OpeningWorld - c.transform.position; toward.y = 0;
            Vector3 axis = Vector3.Cross(Vector3.up, toward.sqrMagnitude > 1e-4f ? toward.normalized : right);
            Vector3 mouth = into.OpeningWorld + Vector3.up * 0.1f;

            Hold(c);
            SetPose(c, c.transform.position, c.transform.rotation);
            var keep = c.transform.rotation; c.transform.rotation = up;
            Vector3 over = c.transform.position + (mouth + Vector3.up * 0.06f - spout.SpoutWorld);
            c.transform.rotation = keep;
            yield return Move(c, over, up, 0.9f, 0.1f);

            for (int n = 0; n < pours; n++)
            {
                yield return Tilt(c, spout, axis, mouth, 0f, 130f, 0.7f);
                yield return Wait(1.0f);   // a pour takes half a second past 100 degrees
                yield return Tilt(c, spout, axis, mouth, 130f, n < pours - 1 ? 40f : 0f, 0.5f);
                if (n < pours - 1) yield return Wait(0.3f);
            }
        }

        IEnumerator Tilt(Component c, Pourer spout, Vector3 axis, Vector3 mouth, float a0, float a1, float seconds)
        {
            Quaternion up = Upright(c);
            for (float t = 0; t <= seconds; t += Time.deltaTime)
            {
                float a = Mathf.Lerp(a0, a1, Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / seconds)));
                c.transform.rotation = Quaternion.AngleAxis(a, axis) * up;
                // keep the mouth over the container while turning, a little higher when upright
                Vector3 target = mouth + Vector3.up * 0.06f * (1f - Mathf.Clamp01(a / 100f));
                SetPose(c, c.transform.position + (target - spout.SpoutWorld), c.transform.rotation);
                yield return null;
            }
        }

        static IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        IEnumerator Shake(DrinkContainer shaker, float seconds = 1.8f)
        {
            Hold(shaker);
            Vector3 home = shaker.transform.position + Vector3.up * 0.12f;
            Quaternion up = Upright(shaker);
            yield return Move(shaker, home, up, 0.4f, 0f);
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                float s = Mathf.Sin(t * Mathf.PI * 2f * 3.5f);
                SetPose(shaker, home + (Vector3.up * 0.07f + fwd * 0.03f) * s, Quaternion.AngleAxis(12f * s, right) * up);
                yield return null;
            }
            SetPose(shaker, home, up);
            // the shake gesture needs a real hand holding the tin; this is the same mix it triggers
            shaker.TryMix(MixMethod.Shake);
        }

        IEnumerator Stir(DrinkContainer cup, float seconds = 2.6f)
        {
            var spoon = FindFirstObjectByType<StirTool>();
            Hold(spoon);
            var t = spoon.transform;
            var b = GameVisuals.LocalBounds(spoon.gameObject);
            Vector3 e = b.extents;
            Vector3 axis = e.x >= e.y && e.x >= e.z ? Vector3.right : e.y >= e.z ? Vector3.up : Vector3.forward;
            float half = GameVisuals.Extent(b, axis) * 0.9f;

            // the spoon stood up straight, its lower end at a point on a small circle inside the cup
            UnityEngine.Pose PoseAt(float angle, float depth)
            {
                var keep = (t.position, t.rotation);
                Quaternion rot = Quaternion.FromToRotation(Upright(spoon) * axis, Vector3.up) * Upright(spoon);
                t.rotation = rot;
                Vector3 a = t.TransformPoint(b.center + axis * half), z = t.TransformPoint(b.center - axis * half);
                Vector3 low = a.y < z.y ? a : z;
                Vector3 c = cup.OpeningWorld + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * cup.OpeningRadiusWorld * 0.5f - Vector3.up * depth;
                Vector3 pos = t.position + (c - low);
                t.SetPositionAndRotation(keep.position, keep.rotation);
                return new UnityEngine.Pose(pos, rot);
            }

            var above = PoseAt(0, -0.12f);
            yield return Move(spoon, above.position, above.rotation, 0.9f);
            var inCup = PoseAt(0, 0.03f);
            yield return Move(spoon, inCup.position, inCup.rotation, 0.4f, 0f);
            for (float s = 0; s < seconds && cup.PartCount > 1; s += Time.deltaTime)
            {
                var p = PoseAt(s * Mathf.PI * 2f * 1.4f, 0.03f);
                SetPose(spoon, p.position, p.rotation);
                yield return null;
            }
            yield return Wait(0.3f);
            var lift = PoseAt(0, -0.12f);
            yield return Move(spoon, lift.position, lift.rotation, 0.4f, 0f);
            yield return Home(spoon);
        }

        IEnumerator Home(Component c, float seconds = 0.9f)
        {
            var home = c.GetComponent<PropRespawn>();
            if (!home) yield break;
            yield return Move(c, home.HomePosition, Upright(c), seconds);
        }

        IEnumerator Ring()
        {
            var bell = station.Bell;
            if (!bell) { station.Serve(); yield break; }
            Vector3 p = bell.position;
            for (float t = 0; t < 0.25f; t += Time.deltaTime)
            {
                bell.position = p + Vector3.down * 0.008f * Mathf.Sin(t / 0.25f * Mathf.PI);
                yield return null;
            }
            bell.position = p;
            station.Serve();
        }

        /// <summary>The order book picks random orders; for the video, the first two ask for the drinks made below.</summary>
        void SetOrder(int customer, DrinkOrder order) => game.SetOrder(customer, order);

        void Greet(int seat)
        {
            var lines = game.Seats[seat].Profile ? game.Seats[seat].Profile.greetings : null;
            if (lines == null || lines.Length == 0) return;
            game.Say(seat, lines[0], GameVisuals.Ink, 6f);
        }

        Bounds HeadOf(DrinkGame.SeatState c)
        {
            var anim = c.Body.GetComponentInChildren<Animator>();
            var head = anim && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            var all = GameVisuals.WorldBounds(c.Body);
            Vector3 centre = head ? head.position : new Vector3(all.center.x, all.max.y - 0.15f, all.center.z);
            Vector3 bubble = c.Bubble ? c.Bubble.transform.position : centre + Vector3.up * 0.35f;
            float tall = Mathf.Abs(bubble.y - centre.y) + 0.35f;
            return new Bounds((centre + bubble) * 0.5f, new Vector3(0.75f, Mathf.Max(0.65f, tall), 0.35f));
        }

        IEnumerator CapOn(ContainerCap cap, DrinkContainer vessel)
        {
            if (!cap) yield break;
            yield return Move(cap, vessel.OpeningWorld + Vector3.up * 0.08f, Upright(cap), 0.55f, 0.06f);
            yield return Move(cap, vessel.OpeningWorld + Vector3.up * 0.01f, Upright(cap), 0.25f, 0f);
            cap.PutOn(vessel);
        }

        IEnumerator CapOff(ContainerCap cap)
        {
            if (!cap) yield break;
            Vector3 up = cap.transform.position + Vector3.up * 0.1f;
            cap.TakeOff();
            Hold(cap);
            yield return Move(cap, up, Upright(cap), 0.25f, 0f);
            yield return Home(cap, 0.55f);
        }

        IEnumerator WaitForCustomerAtBar(int avoidSeat = -1, float timeout = 25f)
        {
            float end = Time.time + timeout;
            while (Time.time < end)
            {
                if (game.Phase == DrinkGame.Visit.AtBar && game.Current >= 0 && game.Current != avoidSeat && game.CurrentOrder != null)
                    yield break;
                yield return null;
            }
            throw new InvalidOperationException($"timed out waiting for a customer at the bar (phase={game.Phase}, current={game.Current})");
        }

        void LookAtBoard(Transform board, float distance, float upOffset = 0.03f, float fov = 46f, float speed = 2.0f)
        {
            Vector3 dirToEye = eye - board.position;
            dirToEye.y = 0f;
            if (dirToEye.sqrMagnitude < 1e-4f) dirToEye = -fwd;
            dirToEye.Normalize();
            Vector3 from = board.position + dirToEye * distance + Vector3.up * upOffset;
            Shot(from, board.position, fov, speed);
        }

        // ------------------------------------------------------------------ the video
        IEnumerator Script()
        {
            var shaker = Vessel(ContainerKind.ShakeMixer);
            var cup = Vessel(ContainerKind.StirCup);
            var cap = FindFirstObjectByType<ContainerCap>();
            var cat = FindFirstObjectByType<DrinkCatalogue>();
            var rocks = GlassOf("Rocks");
            var highball = GlassOf("Highball");
            var whiskey = Source(Ingredients.Whiskey);
            var bourbon = Source(Ingredients.Bourbon);
            var cola = Source(Ingredients.Cola);
            var tonic = Source(Ingredients.TonicWater);
            var orangePeel = Source(Ingredients.OrangePeel);
            var sourMix = Source(Ingredients.SourMix);
            var scoop = FindFirstObjectByType<IceScoop>();
            var cherry = GarnishOf("Cherry");
            var customers = game.Seats;

            // Keep both mixing vessels anchored upright so kinematic bottles never bump them over
            Hold(shaker);
            Hold(cup);

            // Open counter spot forward-left of the Serve Coaster (clear of the Stir Cup)
            Vector3 fillSpot = serve - right * 0.16f + fwd * 0.10f;
            Vector3 standsCentre = (whiskey.transform.position + sourMix.transform.position) * 0.5f;

            Debug.Log($"[Moonlit] Demo layout: serve {serve} player {player} fwd {fwd} right {right} fillSpot {fillSpot}");

            // ---- 1. Opening: Day 1 start, compact bar, and Flavour Stands
            Cut(eye - fwd * 0.12f, serve + fwd * 0.8f + Vector3.up * 0.18f, 62f);
            Shot(eye, serve + fwd * 0.6f + Vector3.up * 0.15f, 60f, 1.0f);
            Caption("Moonlit Tails · Milestone 4\nRecorded in Unity without a headset; a script moves the real props");
            yield return Wait(3.4f);

            // Pan right to showcase the four colour-coded staircase Flavour Stands & floating Serve Panel
            Caption("Four colour-coded staircase stands (Base, Bitter, Sweet, Sour); bottle height shows density");
            Shot(eye - right * 0.12f + Vector3.up * 0.08f, standsCentre + Vector3.down * 0.12f, 62f, 1.8f);
            yield return Wait(4.0f);

            // ---- 2. Customer 1 arrives on Day 1 + back-counter Drink Catalogue
            yield return WaitForCustomerAtBar();
            int c1 = game.Current;
            var colaLantern = Recipes.All.First(r => r.Name == "Cola Lantern");
            SetOrder(c1, colaLantern.ToOrder(12));
            game.Say(c1, "Evening! I'd like a <color=#FFE699><b>Cola Lantern</b></color>.", GameVisuals.Ink, 7f);

            Caption("Day 1: each customer orders one of today's named drinks from the 99-recipe catalogue");
            FromEye(HeadOf(customers[c1]), 0.85f);
            yield return Wait(2.8f);
            if (customers[c1].TicketSpot)
            {
                var ticketAt = customers[c1].TicketSpot.position;
                FromEye(new Bounds(ticketAt + Vector3.up * 0.08f, new Vector3(0.32f, 0.28f, 0.1f)), 0.78f);
                yield return Wait(2.8f);
            }

            if (cat)
            {
                Caption("Turn around to the paged Drink Catalogue — press Order to jump straight to their recipe");
                LookAtBoard(cat.transform, 0.95f, 0.16f, 52f, 2.2f);
                yield return Wait(1.8f);
                cat.NextSection();
                yield return Wait(1.0f);
                LookAtBoard(cat.transform, 0.68f, 0.02f, 44f, 2.2f);
                yield return Wait(0.8f);
                cat.JumpToCurrentOrder();
                yield return Wait(3.0f);
            }

            // ---- 3. Customer 1: Cola Lantern (Whiskey + Cola, capped shake, ice, cherry -> 0 penalties, 100% tip)
            Caption("Cola Lantern: pour Whiskey + Cola into the Shake Mixer");
            CounterShot((shaker.CenterWorld + fillSpot) * 0.5f, 0.55f, 0.62f, 0.06f, 52f);
            yield return SetDown(rocks, fillSpot, 0.65f);
            yield return Pour(whiskey, shaker);
            yield return Home(whiskey, 0.55f);
            yield return Pour(cola, shaker);
            yield return Home(cola, 0.55f);

            Caption("Snap the cap onto the Shake Mixer and shake");
            CounterShot(shaker.CenterWorld, 0.45f, 0.48f, 0.04f, 46f);
            yield return CapOn(cap, shaker);
            yield return Wait(0.35f);
            yield return Shake(shaker, 1.4f);
            yield return Home(shaker, 0.35f);
            yield return CapOff(cap);

            Caption("Pour the mixed drink into the Rocks glass, add ice and a Cherry garnish");
            CounterShot((shaker.CenterWorld + rocks.CenterWorld) * 0.5f, 0.5f, 0.55f, 0f, 48f);
            yield return Pour(shaker, rocks);
            yield return Home(shaker, 0.5f);

            var well = GameVisuals.WorldBounds(scoop.IceWell);
            Vector3 ScoopTo(Vector3 p) => scoop.transform.position + (p - scoop.GetComponent<Renderer>().bounds.center);
            CounterShot((well.center + rocks.CenterWorld) * 0.5f, 0.52f, 0.65f, -0.05f, 52f);
            yield return Move(scoop, ScoopTo(well.center + Vector3.up * 0.12f), scoop.transform.rotation, 0.6f);
            yield return Move(scoop, ScoopTo(well.center), scoop.transform.rotation, 0.3f, 0f);
            yield return Wait(0.45f);
            yield return Move(scoop, ScoopTo(well.center + Vector3.up * 0.14f), scoop.transform.rotation, 0.3f, 0f);
            yield return Move(scoop, ScoopTo(rocks.OpeningWorld + Vector3.up * 0.03f), scoop.transform.rotation, 0.7f);
            yield return Wait(0.7f);
            yield return Home(scoop, 0.55f);

            yield return Move(cherry, rocks.OpeningWorld + Vector3.up * 0.04f, cherry.transform.rotation, 0.7f);
            rocks.AttachGarnish(cherry);
            yield return Wait(0.7f);

            Caption("Snap onto the coaster, check the Serve Panel, and ring the bell to serve");
            var panel = station.Panel;
            CounterShot((serve + (panel ? panel.position : serve)) * 0.5f, 0.58f, 0.45f, 0.08f, 52f);
            yield return Move(rocks, serve + Vector3.up * 0.1f, Upright(rocks), 0.75f);
            station.TrySnap(rocks);
            yield return Wait(1.5f);
            yield return Ring();
            yield return Wait(0.4f);
            Debug.Log($"[Moonlit] Demo c1 after serve: served={game.ServedCount} money={game.Money}");
            Caption("0 penalties pays 100% of the tip (+12 coins) and advances their story");
            FromEye(HeadOf(customers[c1]), 0.8f);
            yield return Wait(4.2f);

            // ---- 4. Customer 2: Layered drink, refusal (3+ penalties), additive layering, and 1-penalty 75% pay
            Caption("Next customer walks in on Day 1");
            Shot(eye, serve + fwd * 1.1f + Vector3.up * 0.25f, 60f, 1.4f);
            yield return WaitForCustomerAtBar(avoidSeat: c1);
            int c2 = game.Current;
            var bourbonBloom = Recipes.All.First(r => r.Name == "Bourbon Bloom");
            SetOrder(c2, bourbonBloom.ToOrder(12));
            game.Say(c2, "Hello! Could I get a <color=#FFE699><b>Bourbon Bloom</b></color>?", GameVisuals.Ink, 7f);

            Caption("Layered order: Bourbon Bloom — two distinct layers add their stats together");
            FromEye(HeadOf(customers[c2]), 0.85f);
            yield return Wait(2.4f);
            if (customers[c2].TicketSpot)
            {
                var ticketAt = customers[c2].TicketSpot.position;
                FromEye(new Bounds(ticketAt + Vector3.up * 0.08f, new Vector3(0.32f, 0.28f, 0.1f)), 0.78f);
                yield return Wait(2.4f);
            }

            Caption("Layer 1: Bourbon + Tonic Water (same density -> stir with the bar spoon)");
            CounterShot((cup.CenterWorld + fillSpot) * 0.5f, 0.52f, 0.58f, -0.04f, 50f);
            yield return SetDown(highball, fillSpot, 0.65f);
            yield return Pour(bourbon, cup);
            yield return Home(bourbon, 0.5f);
            yield return Pour(tonic, cup);
            yield return Home(tonic, 0.5f);
            yield return Stir(cup, 2.0f);

            Caption("Pouring the same drink twice adds no extra stats — each unique drink counts once");
            CounterShot((cup.CenterWorld + highball.CenterWorld) * 0.5f, 0.48f, 0.52f, -0.02f, 48f);
            yield return Pour(cup, highball, 2);
            yield return Home(cup, 0.5f);

            Caption("Serve too early (3+ penalties): the customer refuses it, pays 0, and gives a tip");
            CounterShot(serve, 0.55f, 0.48f, 0.06f, 50f);
            yield return Move(highball, serve + Vector3.up * 0.1f, Upright(highball), 0.7f);
            station.TrySnap(highball);
            yield return Wait(0.8f);
            yield return Ring();
            yield return Wait(0.4f);
            Debug.Log($"[Moonlit] Demo c2 after early serve (expect refused): served={game.ServedCount} money={game.Money}");
            FromEye(HeadOf(customers[c2]), 0.8f);
            yield return Wait(3.4f);

            Caption("Layer 2: Bourbon + Orange Peel (shaken in the Stir Cup) sums on top for +3 / +2 / +1");
            CounterShot((cup.CenterWorld + serve) * 0.5f, 0.54f, 0.58f, 0.02f, 52f);
            yield return Pour(bourbon, cup);
            yield return Home(bourbon, 0.5f);
            yield return Pour(orangePeel, cup);
            yield return Home(orangePeel, 0.5f);
            yield return Shake(cup, 1.2f);
            yield return Pour(cup, highball, 1);
            yield return Home(cup, 0.5f);

            Caption("Add Ice, skip the Lemon garnish (1 penalty), and check the Serve Panel");
            CounterShot((well.center + serve) * 0.5f, 0.54f, 0.62f, -0.04f, 52f);
            yield return Move(scoop, ScoopTo(well.center + Vector3.up * 0.12f), scoop.transform.rotation, 0.55f);
            yield return Move(scoop, ScoopTo(well.center), scoop.transform.rotation, 0.28f, 0f);
            yield return Wait(0.4f);
            yield return Move(scoop, ScoopTo(well.center + Vector3.up * 0.14f), scoop.transform.rotation, 0.28f, 0f);
            yield return Move(scoop, ScoopTo(highball.OpeningWorld + Vector3.up * 0.03f), scoop.transform.rotation, 0.65f);
            yield return Wait(0.6f);
            yield return Home(scoop, 0.5f);

            if (panel)
            {
                LookAtBoard(panel, 0.62f, 0.04f, 44f, 2.0f);
                yield return Wait(1.5f);
            }
            yield return Ring();
            yield return Wait(0.4f);
            Debug.Log($"[Moonlit] Demo c2 after 1-penalty serve (expect +9 -> 21): served={game.ServedCount} money={game.Money}");

            Caption("1 penalty still passes and pays 75% of the tip (+9 coins)");
            FromEye(HeadOf(customers[c2]), 0.8f);
            yield return Wait(3.8f);

            if (panel)
            {
                Caption("Serve Panel tracks the Day, Coins, and Drinks Served with crisp TMP icons");
                LookAtBoard(panel, 0.58f, 0.03f, 42f, 2.0f);
                yield return Wait(3.0f);
            }

            // ---- 5. Closing wide shot
            Caption("Moonlit Tails · Milestone 4");
            Vector3 high = player - fwd * 1.1f + right * 2.8f + Vector3.up * 2.4f;
            Shot(high, player + fwd * 1.2f + Vector3.up * 0.6f, 58f, 0.9f);
            yield return Wait(3.5f);
            Finish();
        }
    }
}
