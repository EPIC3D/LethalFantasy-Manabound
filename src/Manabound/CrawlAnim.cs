using System.Linq;
using System.IO;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Manabound
{
    /// <summary>Plays the alpha's crawl clips (from manabound.bundle) on a giantess through the Playables API,
    /// layered over her own animator - no animator states needed, works on any humanoid giantess.</summary>
    internal class CrawlAnim
    {
        internal enum Step { Off, Start, Loop, Stop }

        private static AnimationClip cStart, cLoop, cStop;
        private static readonly System.Collections.Generic.Dictionary<string, AnimationClip> bundleClips = new System.Collections.Generic.Dictionary<string, AnimationClip>();
        /// <summary>A clip from manabound.bundle by name (e.g. "manabound_cradle").</summary>
        internal static AnimationClip BundleClip(string name) { Load(); bundleClips.TryGetValue(name, out var c); return c; }
        private AnimationClip start, loop, stop;
        private float loopSpeed = -1f;   // -1: crawl speed from config
        private static bool loaded;

        private readonly Animator animator;
        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimationPlayableOutput output;
        private float weight, stepTime;
        internal Step Current { get; private set; }
        /// <summary>The crawl loop should end; the stop clip plays when the current loop cycle finishes.</summary>
        internal bool WantStop;
        internal System.Action StandUp;
        /// <summary>Stay down on all fours without crawling (loop frozen at its first frame).</summary>
        internal bool Hold;
        internal bool Floating;   // held in the air: no ground contacts / ground alignment
        private ContactFx contacts;
        private int blendFrom = -1;
        private float blend;
        internal bool Done => Current == Step.Off && weight <= 0f;

        internal static bool Load()
        {
            if (loaded) return cStart != null;
            loaded = true;
            string path = Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location), "manabound.bundle");
            if (!File.Exists(path)) { Plugin.Log.LogWarning("manabound.bundle not found: " + path); return false; }
            var b = AssetBundle.LoadFromFile(path);
            if (b == null) { Plugin.Log.LogWarning("manabound.bundle failed to load"); return false; }
            foreach (var c in b.LoadAllAssets<AnimationClip>())
            {
                bundleClips[c.name] = c;
                if (c.name.Contains("Crawl Start")) cStart = c;
                else if (c.name.Contains("Crawl Loop")) cLoop = c;
                else if (c.name.Contains("Crawl Stop")) cStop = c;
            }
            Plugin.Log.LogInfo($"crawl clips: start={cStart != null} loop={cLoop != null} stop={cStop != null}");
            return cStart != null && cLoop != null && cStop != null;
        }

        internal CrawlAnim(Animator a) { animator = a; }

        /// <summary>Any intro / loop / outro trio, e.g. her own "Crouch Intro/Loop/Outro" clips.</summary>
        internal CrawlAnim(Animator a, AnimationClip intro, AnimationClip loopClip, AnimationClip outro)
        { animator = a; start = intro; loop = loopClip; stop = outro; loopSpeed = 1f; }

        /// <summary>One clip only: play it, hold its last frame, then play it backwards to get up.</summary>
        private bool single;
        internal static CrawlAnim Single(Animator a, AnimationClip clip) => new CrawlAnim(a, clip, clip, clip) { single = true, Hold = true };

        private float LoopSpeed => Hold ? 0f : loopSpeed >= 0f ? loopSpeed : Plugin.CrawlAnimSpeed.Value;

        /// <summary>As the alpha's crawl did: hands and feet follow the animation instead of being planted by her IK.</summary>
        internal static void Limbs(Giantess g, bool crawl)
        {
            var ik = g.giantessIK;
            if (ik == null) return;
            var st = crawl ? FollowingStepState.FollowingAnimation : FollowingStepState.CompleteIdle;
            ik.leftFootIK.nextStepState = st;
            ik.rightFootIK.nextStepState = st;
            ik.leftHandIK.nextStepState = st;
            ik.rightHandIK.nextStepState = st;
            g.aiLogic.hintIKTarget = crawl ? 0f : 1f;
            ik.ResetArmatureVolumes();
            if (!crawl) g.yOffsetLerp = 1f;
        }

        /// <summary>Plant both feet where they are now, as her last and next step.</summary>
        /// <summary>Her root and both feet as they stood (to restore the stance after she was turned or held).</summary>
        internal struct Stance { public Vector3 root; public Quaternion rot; public Vector3 lp, rp; public Quaternion lr, rr; public bool ok; public float scale; }

        internal static Stance Snapshot(Giantess g)
        {
            var ik = g.giantessIK;
            if (ik == null) return default;
            Transform l = ik.leftFootIK.armatureTransform, r = ik.rightFootIK.armatureTransform;
            return new Stance { root = g.transform.position, rot = g.transform.rotation, lp = l.position, rp = r.position, lr = l.rotation, rr = r.rotation, ok = true, scale = g.scale };
        }

        /// <summary>Plant both feet where they stood in the snapshot, moved and turned with her root since then.</summary>
        internal static void RegroundStance(Giantess g, Stance s)
        {
            if (!s.ok) { Reground(g); return; }
            var ik = g.giantessIK;
            Quaternion d = g.transform.rotation * Quaternion.Inverse(s.rot);
            d = Quaternion.Euler(0f, d.eulerAngles.y, 0f);   // only her turn
            float size = s.scale > 0f ? g.scale / s.scale : 1f;   // shrunk or grown since then: her stance with her
            foreach (var (f, p, q) in new[] { (ik.leftFootIK, s.lp, s.lr), (ik.rightFootIK, s.rp, s.rr) })
            {
                var t = f.armatureTransform;
                Vector3 pos = g.transform.position + d * (p - s.root) * size;
                var res = f.armature.GetFloorResults(t, pos + Vector3.up * Vector3.Distance(p, s.root) * 0.5f * size, d * q, ik.floorLayerMask);
                f.Ground(res.Item1, res.Item2);
                f.nextGroundedPosition = res.Item1; f.nextGroundedRotation = res.Item2;
                f.SaveLastGroundedToAnimation();
            }
        }

        internal static void Reground(Giantess g)
        {
            var ik = g.giantessIK;
            foreach (var f in new[] { ik.leftFootIK, ik.rightFootIK })
            {
                var t = f.armatureTransform;
                var r = f.armature.GetFloorResults(t, t.position, t.rotation, ik.floorLayerMask);
                f.Ground(r.Item1, r.Item2);
                f.nextGroundedPosition = r.Item1; f.nextGroundedRotation = r.Item2;
                f.SaveLastGroundedToAnimation();
            }
        }

        internal void Begin()
        {
            if (start == null) { if (!Load()) return; start = cStart; loop = cLoop; stop = cStop; }
            var giantess = animator.GetComponentInParent<Giantess>();
            contacts = giantess != null ? new ContactFx(giantess) : null;
            graph = PlayableGraph.Create("Manabound.Crawl");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            mixer = AnimationMixerPlayable.Create(graph, 3);
            // no clip foot IK: it pins the feet to where they were on the clip's source body (feet jump into her belly when sitting)
            AnimationClipPlayable Clip(AnimationClip c) { var p = AnimationClipPlayable.Create(graph, c); p.SetApplyFootIK(false); p.SetApplyPlayableIK(false); return p; }
            graph.Connect(Clip(start), 0, mixer, 0);
            graph.Connect(Clip(loop ?? start), 0, mixer, 1);
            graph.Connect(Clip(stop ?? start), 0, mixer, 2);
            mixer.GetInput(1).SetSpeed(LoopSpeed);
            output = AnimationPlayableOutput.Create(graph, "crawl", animator);
            output.SetSourcePlayable(mixer);
            output.SetWeight(0f);
            weight = 0f;
            WantStop = false;
            Go(Step.Start);
            graph.Play();
        }

        private void Go(Step s)
        {
            Current = s;
            stepTime = 0f;
            for (int i = 0; i < 3; i++) mixer.SetInputWeight(i, i == (int)s - 1 ? 1f : 0f);
            if (s != Step.Off) { var p = mixer.GetInput((int)s - 1); p.SetTime(0); p.SetDone(false); }
            if (single && s == Step.Loop) mixer.GetInput(1).SetTime(loop.length - 0.01f);
            if (single && s == Step.Stop) { var p = mixer.GetInput(2); p.SetTime(stop.length); p.SetSpeed(-1f); }
        }

        /// <summary>Call every frame; returns false once finished and faded out.</summary>
        internal bool Update(float dt)
        {
            if (!graph.IsValid()) return false;
            if (weight > 0.5f && !Floating) contacts?.Update();
            if (graph.IsValid()) mixer.GetInput(1).SetSpeed(LoopSpeed);
            stepTime += Current == Step.Loop ? dt * LoopSpeed : dt;
            switch (Current)
            {
                case Step.Start:
                    if (loop == null) { if (stepTime >= start.length - 0.3f) { StandUp?.Invoke(); Current = Step.Off; } }
                    else if (stepTime >= start.length) Go(Step.Loop);
                    break;
                case Step.Loop: if (WantStop) { blendFrom = 1; blend = 0f; Go(Step.Stop); } break;   // blend straight into standing up
                case Step.Stop:
                    if (stepTime >= stop.length - 0.3f)
                    {
                        StandUp?.Invoke();   // feet still in the crawl pose here: plant them before her IK takes over
                        Current = Step.Off;
                    }
                    break;
            }
            if (blendFrom >= 0)
            {
                blend = Mathf.MoveTowards(blend, 1f, dt / 0.35f);
                mixer.SetInputWeight(blendFrom, 1f - blend);
                mixer.SetInputWeight(2, blend);
                if (blend >= 1f) blendFrom = -1;
            }
            float target = Current == Step.Off ? 0f : 1f;
            weight = Mathf.MoveTowards(weight, target, dt / 0.4f);
            output.SetWeight(weight);
            if (!Floating) GroundAlign.Set(animator, weight);
            if (Current == Step.Off && weight <= 0f) { End(); return false; }
            return true;
        }

        internal void End()
        {
            if (graph.IsValid()) graph.Destroy();
            GroundAlign.Set(animator, 0f);
            Current = Step.Off;
            weight = 0f;
        }
    }

    /// <summary>Debug: F5 plays the crawl in place on every giantess (start, ~2 loops, stop).</summary>
    /// <summary>Pose keys: F5 all fours (crawl pose held), F9 crouch, F10 lap (kneeling), F11 sit.
    /// Same key again: she gets up. Uses Playables over her animator, so it works in the lobby too.</summary>
    internal class CrawlTest : MonoBehaviour
    {
        internal static bool Active;
        internal static void ResetState() { Active = false; }
        private Giantess g;
        private CrawlAnim c;

        internal static AnimationClip Clip(Animator a, string name)
        {
            var own = a.runtimeAnimatorController?.animationClips.FirstOrDefault(x => x != null && (x.name == "root|" + name || x.name == name));
            if (own != null || string.IsNullOrEmpty(name)) return own;
            // not hers (the twins have no sit / crouch / lap): a loaded humanoid clip of that name (Akipo's), retargeted by Unity
            // not found: look again now and then (it may be loaded later), not on every call
            if (!borrowed.TryGetValue(name, out var c) || (c == null && Time.unscaledTime >= retryAt[name]))
            {
                c = Resources.FindObjectsOfTypeAll<AnimationClip>().FirstOrDefault(x => x != null && x.humanMotion && (x.name == "root|" + name || x.name == name));
                borrowed[name] = c; retryAt[name] = Time.unscaledTime + 10f;
                Plugin.Log.LogInfo($"pose: {a.name} has no '{name}' clip, " + (c != null ? "borrowing a loaded one" : "none loaded either"));
            }
            return c;
        }
        private static readonly System.Collections.Generic.Dictionary<string, AnimationClip> borrowed = new System.Collections.Generic.Dictionary<string, AnimationClip>();

        private static readonly System.Collections.Generic.Dictionary<string, float> retryAt = new System.Collections.Generic.Dictionary<string, float>();

        // ---- revive hand hold: her own animator states, held until the key is pressed again ----
        private bool stateMode, leaving;
        private float leaveTime;

        private void StartState()
        {
            g = GiantessManager.GetFirstGiantess;
            if (g == null || g.animator == null) return;
            if (!g.animator.HasState(0, Animator.StringToHash("ReviveStart"))) { Plugin.Log.LogWarning("pose revive: no ReviveStart state on this giantess"); return; }
            Carry.Instance.SwitchToIdle(g);
            g.animator.CrossFadeInFixedTime("ReviveStart", 0.3f);
            Active = stateMode = true; leaving = false;
            Plugin.Log.LogInfo("pose: revive hand hold");
        }

        private void StateUpdate()
        {
            if (!leaving && Input.GetKeyDown(Plugin.ReviveKey.Value))
            {
                leaving = true; leaveTime = 0f;
                g.animator.CrossFadeInFixedTime("ReviveStop", 0.3f);
            }
            if (!leaving || (leaveTime += Time.deltaTime) < 2.5f) return;
            Carry.Instance.SwitchToIdle(g);
            Active = stateMode = false;
            Plugin.Log.LogInfo("pose: done");
        }


        internal static CrawlTest Instance;
        private void Awake() => Instance = this;
        internal string Pose;
        internal Giantess Target => Active ? g : null;   // who is in the pose (the duo: only one at a time)

        /// <summary>She is gone (a revive replaces every giantess): end the clip and forget the pose, there is nobody to stand up.</summary>
        private void Abandon()
        {
            c?.End(); c = null; g = null;
            Active = stateMode = leaving = false;
            Plugin.Log.LogInfo("pose: she is gone, ended");
        }

        internal void Kill() { if (Active && g == null) { Abandon(); return; } if (!Active || c == null) return; c.End(); CrawlAnim.Limbs(g, false); Carry.Instance.SwitchToIdle(g); Active = false; Plugin.Log.LogInfo("pose: ended at once"); }

        internal void Stop() { if (Active && g == null) { Abandon(); return; } if (Active && c != null) { c.WantStop = true; Plugin.Log.LogInfo("pose: getting up"); } }

        /// <summary>Starts a pose (Crawl, Crouch, Lap, LapCaress, Sit) on the first giantess; false if not possible.</summary>
        internal bool StartPose(string pose, Giantess who = null)
        {
            if (Active || stateMode || GiantessManager.Instance == null || (g = who ?? GiantessManager.GetFirstGiantess) == null || g.animator == null) return false;

                    if (pose == "Crawl") c = new CrawlAnim(g.animator) { Hold = true };
                    else
                    {
                        var a = g.animator;
                        string bp = pose == "LapCaress" ? "Lap" : pose;   // LapCaress: the lap pose with her caressing loop
                        AnimationClip i = Clip(a, bp + " Intro"), l = Clip(a, pose == "LapCaress" ? "Lap Loop Caress" : bp + " Loop"), o = Clip(a, bp + " Outro");
                        if (i == null || l == null || o == null) { Plugin.Log.LogWarning($"pose {pose}: clips missing on this giantess"); return false; }
                        c = new CrawlAnim(a, i, l, o);
                    }
                    c.StandUp = () => CrawlAnim.Reground(g);
                    Carry.Instance.SwitchToIdle(g);
                    CrawlAnim.Limbs(g, true);
                    c.Begin();
                    Active = true;
                    Plugin.Log.LogInfo("pose: " + pose);
                            Pose = pose;
            return true;
        }

        private void Update()
        {
            if (Active && g == null) Abandon();
            if (Plugin.InLobby && !Active && !Plugin.PosesInLobby.Value) return;   // poses may be tested in the lobby
            // (GateWalk.ToggleCrawlMode - crawling while moving - is shelved: F5 is the pose only)
            if (stateMode) { StateUpdate(); return; }
            if (Input.GetKeyDown(Plugin.ReviveKey.Value) && !Active) { StartState(); return; }
            bool noKeys = Input.GetKey(KeyCode.RightControl) || Input.GetKey(KeyCode.RightShift) || Carry.Active;   // mount tuning keys / carrying
            // only the game's own clips (her animator + the alpha crawl); external clips are out
            string pose = noKeys ? null : Input.GetKeyDown(Plugin.CrawlTestKey.Value) ? "Crawl" : Input.GetKeyDown(Plugin.CrouchKey.Value) ? "Crouch"
                : Input.GetKeyDown(Plugin.KneelKey.Value) ? "Lap"
                : Input.GetKeyDown(Plugin.SitKey.Value) ? "Sit" : null;
            if (pose != null)
            {
                if (Active) Stop();
                else StartPose(pose);
            }
            if (!Active || c.Update(Time.deltaTime)) return;
            CrawlAnim.Limbs(g, false);
            Carry.Instance.SwitchToIdle(g);
            Active = false;
            Plugin.Log.LogInfo("pose: done");
        }
    }
}
