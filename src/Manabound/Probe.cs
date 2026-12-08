using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Manabound
{
    /// <summary>Debug: one key press writes what the gate crawl needs to know about the current level:
    /// her path network, its animated links, and candidate wall / gate objects.</summary>
    internal class Probe : MonoBehaviour
    {
        private void Update()
        {
            return;   // debug probe off in release
#pragma warning disable CS0162
            if (!Input.GetKeyDown(Plugin.ProbeKey.Value)) return;
            var sb = new StringBuilder("\n==== Manabound probe ====\n");
            void Section(string name, Action body)
            {
                sb.AppendLine($"== {name} ==");
                try { body(); } catch (Exception e) { sb.AppendLine("  ERROR " + e.Message); }
            }

            Section("setup", () =>
            {
                var s = SetupManager.Instance;
                sb.AppendLine($"  lobby={s.isLobby} minScale={s.gts_MinScale} maxScale={s.gts_MaxScale} dungeonBounds={s.dungeonBounds}");
                var g = GiantessManager.GetFirstGiantess;
                if (g != null) sb.AppendLine($"  gts pos={g.GetPosition()} scale={g.scale:0.00} insideBounds={s.dungeonBounds.Contains(new Vector3(g.GetPosition().x, s.dungeonBounds.center.y, g.GetPosition().z))}");
            });

            Section("giantesses (avatar / animator / crawl states)", () =>
            {
                string[] want = { "Crawl Start", "Crawl Loop", "Crawl End", "GrabPlayer", "HoldPlayer", "PetCrouchIntro", "Idle" };
                foreach (var g in GiantessManager.Instance.giantesses)
                {
                    var a = g.animator;
                    if (a == null) { sb.AppendLine($"  {g.dialogue.character}: no animator"); continue; }
                    var found = want.Where(st => Enumerable.Range(0, a.layerCount).Any(l => a.HasState(l, Animator.StringToHash(st))));
                    var av = a.avatar;
                    sb.AppendLine($"  {g.dialogue.character}: avatar={(av != null ? av.name : "-")} human={(av != null && av.isHuman)} controller={(a.runtimeAnimatorController != null ? a.runtimeAnimatorController.name : "-")} layers={a.layerCount} scale={g.scale:0.00}");
                    sb.AppendLine($"    states: {string.Join(", ", found)}");
                    if (a.runtimeAnimatorController != null)
                    {
                        var crawl = a.runtimeAnimatorController.animationClips.Where(c => c.name.IndexOf("rawl", StringComparison.OrdinalIgnoreCase) >= 0).Select(c => c.name).Distinct();
                        sb.AppendLine($"    crawl clips: {string.Join(", ", crawl)}");
                    }
                }
            });

            Section("path segments (GraphPathMonoBehaviour)", () =>
            {
                var all = FindObjectsOfType<GraphPathMonoBehaviour>();
                sb.AppendLine($"  count={all.Length}");
                foreach (var grp in all.GroupBy(p => Root(p.transform)).OrderByDescending(g => g.Count()).Take(25))
                    sb.AppendLine($"  {grp.Count(),4} under '{grp.Key}'");
                foreach (var p in all.Where(p => p.HasAnimation))
                {
                    var (a, b) = p.GetWorldPositions;
                    sb.AppendLine($"  ANIM '{p.animationName}' {Path(p.transform)} {a} -> {b}");
                }
            });

            Section("graph", () =>
            {
                var pf = GiantessPathfinding.Instance?.pathfinding;
                if (pf == null) { sb.AppendLine("  none"); return; }
                sb.AppendLine($"  nodes={pf.graphNodes.Count} links={pf.graphPaths.Count} animated={pf.graphPaths.Count(p => p.HasAnimation)}");
            });

            Section("wall / gate / door objects", () =>
            {
                var hits = new Dictionary<string, int>();
                var samples = new Dictionary<string, string>();
                foreach (var t in FindObjectsOfType<Transform>())
                {
                    string n = t.name;
                    if (n.IndexOf("wall", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("gate", StringComparison.OrdinalIgnoreCase) < 0
                        && n.IndexOf("door", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("arch", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    string key = Clean(n);
                    hits[key] = hits.TryGetValue(key, out int c) ? c + 1 : 1;
                    if (!samples.ContainsKey(key))
                    {
                        var r = t.GetComponentInChildren<Renderer>();
                        string size = r != null ? $" size={r.bounds.size}" : "";
                        samples[key] = $"{Path(t)} layer={LayerMask.LayerToName(t.gameObject.layer)} tag={t.tag}{size} comps={string.Join(",", t.GetComponents<Component>().Select(c2 => c2.GetType().Name))}";
                    }
                }
                foreach (var kv in hits.OrderByDescending(k => k.Value).Take(40))
                    sb.AppendLine($"  {kv.Value,4} x '{kv.Key}'  e.g. {samples[kv.Key]}");
            });

            Section("out of bounds", () =>
            {
                var oob = GameObject.FindGameObjectsWithTag("OOB");
                sb.AppendLine($"  OOB boxes={oob.Length}");
            });

            Plugin.Log.LogInfo(sb.ToString());
        }

        private static string Clean(string n)
        {
            int i = n.IndexOf(" (", StringComparison.Ordinal);
            if (i > 0) n = n.Substring(0, i);
            return n.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '_', ' ');
        }

        private static string Root(Transform t)
        {
            // the DunGen tile (or top object) the segment belongs to
            while (t.parent != null && t.parent.parent != null) t = t.parent;
            return Clean(t.name);
        }

        private static string Path(Transform t)
        {
            var parts = new List<string>();
            for (int i = 0; t != null && i < 4; i++, t = t.parent) parts.Add(t.name);
            parts.Reverse();
            return string.Join("/", parts);
        }
    }
}
