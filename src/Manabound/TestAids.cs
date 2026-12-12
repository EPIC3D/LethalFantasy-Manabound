using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace Manabound
{
    /// <summary>Testing aids: hide Akipo's skirt (its cloth physics hides pose problems) and give her hands
    /// solid colliders so the player cannot walk through them.</summary>
    internal class TestAids : MonoBehaviour
    {
        internal static ConfigEntry<KeyCode> SkirtKey, TopKey;
        internal static ConfigEntry<string> TopNames, HairNames;
        internal static ConfigEntry<KeyCode> HairKey, ClothesKey;
        internal static ConfigEntry<string> ClothesNames;
        private readonly List<Renderer> hiddenClothes = new List<Renderer>();
        private readonly List<Renderer> hiddenHair = new List<Renderer>();
        private readonly List<Renderer> hiddenTop = new List<Renderer>();
        internal static ConfigEntry<bool> HandColliders, BodyColliders;
        internal static ConfigEntry<KeyCode> CollidersKey;
        private static bool collidersOff;

        private readonly List<Renderer> hidden = new List<Renderer>();
        private Giantess skirtOf;
        private readonly Dictionary<HumanBodyBones, CapsuleCollider> hands = new Dictionary<HumanBodyBones, CapsuleCollider>();
        private Giantess handsOf;

        internal static void Bind(ConfigFile cfg)
        {
            BodyColliders = cfg.Bind("Testing", "BodyColliders", true, "While a pose or hit clip plays (sitting, lying...), her body, legs and arms are solid for the player.");
            ClothesKey = cfg.Bind("Testing", "HideClothesKey", KeyCode.None, "Test only (e.g. F4): hides / shows the top and skirt of every giantess – to see the body under the cloth physics.");
            HandColliders = cfg.Bind("Testing", "HandColliders", true, "Akipo's hands are solid for the player (off while she carries you).");
        }

        private static bool IsSkirt(Renderer r) =>
            r.name.ToLowerInvariant().Contains("skirt") || r.sharedMaterials.Any(m => m != null && m.name.ToLowerInvariant().Contains("skirt"));

        private void Update()
        {
            var g = GiantessManager.GetFirstGiantess;
            if (g == null) return;
            if (skirtOf != null && skirtOf != g) { hidden.Clear(); hiddenTop.Clear(); hiddenHair.Clear(); hiddenClothes.Clear(); skirtOf = null; }
            if (ClothesKey.Value != KeyCode.None && Input.GetKeyDown(ClothesKey.Value)) ToggleClothes(g);
        }

        private readonly Dictionary<Renderer, Material[]> swapped = new Dictionary<Renderer, Material[]>();
        private static Material invisible;
        private static Material Invisible
        {
            get
            {
                if (invisible == null) { invisible = new Material(Shader.Find("Sprites/Default")); invisible.color = new Color(0f, 0f, 0f, 0f); }
                return invisible;
            }
        }

        private void Toggle(Giantess g, List<Renderer> list, string namesCsv, string label)
        {
            if (list.Count > 0)
            {
                foreach (var r in list)
                {
                    if (r == null) continue;
                    if (swapped.TryGetValue(r, out var orig)) { r.sharedMaterials = orig; swapped.Remove(r); } else r.enabled = true;
                }
                list.Clear(); Plugin.Log.LogInfo(label + " shown"); return;
            }
            var names = namesCsv.Split(',').Select(x => x.Trim().ToLowerInvariant()).Where(x => x.Length > 0).ToArray();
            // every giantess on the map (Akipo and the twins)
            var gs = GiantessManager.Instance != null ? GiantessManager.Instance.giantesses.Where(x => x != null).ToList() : new List<Giantess> { g };
            var all = gs.SelectMany(x => x.GetComponentsInChildren<Renderer>(true)).ToArray();
            list.AddRange(all.Where(r => r.enabled && names.Any(n => r.name.ToLowerInvariant().Contains(n)
                || r.sharedMaterials.Any(m => m != null && m.name.ToLowerInvariant().Contains(n)))));
            foreach (var r in list)
            {
                var mats = r.sharedMaterials;
                // a clothing mesh that also carries skin (e.g. "kimono 1 top"): only its cloth slots go invisible
                if (mats.Any(m => m != null && m.name.ToLowerInvariant().Contains("skin")))
                {
                    swapped[r] = mats;
                    r.sharedMaterials = mats.Select(m => m != null && m.name.ToLowerInvariant().Contains("skin") ? m : Invisible).ToArray();
                }
                else r.enabled = false;
            }
            skirtOf = g;
            Plugin.Log.LogInfo(label + " hidden: " + string.Join(", ", list.Select(r => r.name)));
            foreach (var x in gs)
                Plugin.Log.LogInfo($"  {x.name} renderers: " + string.Join(", ", x.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled || list.Contains(r))
                    .Select(r => r.name + "[" + string.Join("/", (swapped.TryGetValue(r, out var o) ? o : r.sharedMaterials).Where(m => m != null).Select(m => m.name)) + "]")));
        }

        private static readonly string[] BodyMats = { "skin", "body", "face", "eye", "brow", "lash", "hair", "mouth", "teeth", "tongue", "head", "iris", "pupil", "nail" };
        private static bool IsBody(Material m) => m != null && BodyMats.Any(n => m.name.ToLowerInvariant().Contains(n));

        /// <summary>Everything that is not body: whole cloth meshes off, mixed meshes get their cloth slots invisible.</summary>
        private void ToggleClothes(Giantess g)
        {
            if (hiddenClothes.Count > 0)
            {
                foreach (var r in hiddenClothes)
                {
                    if (r == null) continue;
                    if (swapped.TryGetValue(r, out var orig)) { r.sharedMaterials = orig; swapped.Remove(r); } else r.enabled = true;
                }
                hiddenClothes.Clear(); Plugin.Log.LogInfo("clothes shown"); return;
            }
            var gs = GiantessManager.Instance != null ? GiantessManager.Instance.giantesses.Where(x => x != null).ToList() : new List<Giantess> { g };
            foreach (var r in gs.SelectMany(x => x.GetComponentsInChildren<Renderer>(false)))
            {
                if (!r.enabled || !(r is SkinnedMeshRenderer || r is MeshRenderer)) continue;
                // only the upper-body clothes and the skirt, by mesh name ("top clothing", "top basic", "Coat Blue Top", "Long Skirt …")
                var n = r.name.ToLowerInvariant();
                if (!(n.Contains("top") || n.Contains("skirt") || n.Contains("coat")) || n.Contains("anticlip")) continue;
                hiddenClothes.Add(r);
                r.enabled = false;
            }
            skirtOf = g;
            Plugin.Log.LogInfo("clothes hidden: " + string.Join(", ", hiddenClothes.Select(r => r.name + "[" + string.Join("/", (swapped.TryGetValue(r, out var o) ? o : r.sharedMaterials).Where(m => m != null).Select(m => m.name)) + "]")));
        }

        private void LateUpdate()
        {
            var g = GiantessManager.GetFirstGiantess;
            if (g != handsOf) { foreach (var c in hands.Values) if (c != null) Destroy(c.gameObject); hands.Clear(); handsOf = g; }
            if (g == null || g.animator == null) return;
            bool on = !Plugin.InLobby && HandColliders.Value && !Carry.Active && !PlayerLift.Active && !collidersOff;
            var head = g.animator.GetBoneTransform(HumanBodyBones.Head);
            var hips = g.animator.GetBoneTransform(HumanBodyBones.Hips);
            if (head == null || hips == null) return;
            float u = Vector3.Distance(head.position, hips.position);
            Place(g, HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleDistal, u, on);
            Place(g, HumanBodyBones.RightHand, HumanBodyBones.RightMiddleDistal, u, on);
            bool body = !Plugin.InLobby && BodyColliders.Value && !Carry.Active && !PlayerLift.Active && !collidersOff && (CrawlTest.Active || Climb.NearHer(g));
            foreach (var (from, to, r) in Body) Place(g, from, to, u, body, r);
            // seat and waist reach backwards from the spine line: capsules shifted behind her
            var lu = g.animator.GetBoneTransform(HumanBodyBones.LeftUpperArm); var ru = g.animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            var sideways = lu != null && ru != null ? (ru.position - lu.position).normalized : g.transform.right;
            var spineUp = (g.animator.GetBoneTransform(HumanBodyBones.Neck).position - hips.position).normalized;
            var back = -Vector3.Cross(sideways, spineUp).normalized;
            Place(g, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, u, body, 0.15f, back * 0.07f * u);   // buttocks
            Place(g, HumanBodyBones.Spine, HumanBodyBones.Chest, u, body, 0.15f, back * 0.03f * u);                  // waist
        }

        // bone pairs and radius (fraction of hips-to-head) of the body capsules
        private static readonly (HumanBodyBones, HumanBodyBones, float)[] Body =
        {
            (HumanBodyBones.Hips, HumanBodyBones.Neck, 0.17f), (HumanBodyBones.Head, HumanBodyBones.Head, 0.13f),
            (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 0.09f), (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.09f),
            (HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 0.06f), (HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 0.06f),
            (HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, 0.05f), (HumanBodyBones.RightFoot, HumanBodyBones.RightToes, 0.05f),
            (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.05f), (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 0.05f),
            (HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.04f), (HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 0.04f),
        };

        /// <summary>A capsule from the wrist to the middle fingertip, as thick as her palm.</summary>
        private void Place(Giantess g, HumanBodyBones hand, HumanBodyBones tip, float u, bool on, float radius = 0.055f, Vector3 shift = default)
        {
            var key = (HumanBodyBones)((int)hand * 100 + (int)tip);   // one capsule per bone pair
            if (!hands.TryGetValue(key, out var col) || col == null)
            {
                var go = new GameObject("Manabound.HandCollider." + hand);
                var rb = go.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                col = go.AddComponent<CapsuleCollider>();
                col.direction = 2;
                hands[key] = col;
            }
            var h = g.animator.GetBoneTransform(hand);
            var t = g.animator.GetBoneTransform(tip) ?? h;
            col.enabled = on && h != null;
            if (!col.enabled) return;
            Vector3 a = h.position + shift, b = t.position + shift;
            if ((b - a).sqrMagnitude < 1e-6f) b = a + h.up * 0.2f * u;   // single bone (head): a short upright capsule
            float r = radius * u;
            col.transform.SetPositionAndRotation((a + b) * 0.5f, Quaternion.LookRotation(b - a, h.up));
            col.radius = r;
            col.height = Vector3.Distance(a, b) + 2f * r;
        }
    }
}
