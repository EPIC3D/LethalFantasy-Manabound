using System.Collections.Generic;
using BepInEx.Configuration;
using MagicaCloth2;
using UnityEngine;

namespace Manabound
{
    /// <summary>While she is in your arms your walking and jumping shake her whole body, and her breast cloth overreacts:
    /// damp its inertia (her root becomes the cloth anchor, so moving her root no longer swings it), restore on release.</summary>
    internal class CarryCloth : MonoBehaviour
    {
        private static ConfigEntry<float> inertia, hairInertia;
        internal static void Bind(ConfigFile cfg)
        {
            inertia = cfg.Bind("Lift", "CarryBreastInertia", 0.15f, "Breast sway from your movement while carrying her (1 = like normal, 0 = none).");
            hairInertia = cfg.Bind("Lift", "CarryHairInertia", 0.3f, "Hair (and other cloth except breasts and skirt) sway from your movement while carrying her (1 = like normal, 0 = none).");
        }

        /// <summary>Breasts with their factor, then her other cloth (hair, ribbons) except the skirt.</summary>
        private static IEnumerable<(MagicaCloth c, float f)> Clothes()
        {
            var breasts = new HashSet<MagicaCloth>(BreastTest.Breasts());
            foreach (var g in new[] { PlayerLift.Held, PlayerLift.Second })
            {
                if (!PlayerLift.Holds(g)) continue;   // only the one(s) in your arms
                var skirt = g.giantessIK != null && g.giantessIK.skirt != null ? g.giantessIK.skirt.skirtCloth : null;
                foreach (var c in g.GetComponentsInChildren<MagicaCloth>())
                    if (c != skirt) yield return (c, breasts.Contains(c) ? inertia.Value : hairInertia.Value);
            }
        }

        private struct Saved { public Transform anchor; public float anchorInertia, world, local; }
        private readonly Dictionary<MagicaCloth, Saved> saved = new Dictionary<MagicaCloth, Saved>();
        private Giantess first, second;

        private void LateUpdate()
        {
            Giantess a = PlayerLift.Active ? PlayerLift.Held : null, b = PlayerLift.Active ? PlayerLift.Second : null;
            if (ReferenceEquals(a, first) && ReferenceEquals(b, second)) return;
            first = a; second = b;
            // back to normal, then damp whoever is in your arms now
            foreach (var kv in saved)
            {
                if (kv.Key == null) continue;
                var d = kv.Key.SerializeData.inertiaConstraint; var s = kv.Value;
                d.anchor = s.anchor; d.anchorInertia = s.anchorInertia; d.worldInertia = s.world; d.localInertia = s.local;
                kv.Key.SetParameterChange();
            }
            saved.Clear();
            foreach (var (c, f) in Clothes())
            {
                var d = c.SerializeData.inertiaConstraint;
                {
                    saved[c] = new Saved { anchor = d.anchor, anchorInertia = d.anchorInertia, world = d.worldInertia, local = d.localInertia };
                    var g = c.GetComponentInParent<Giantess>();
                    d.anchor = g != null ? g.transform : d.anchor;
                    d.anchorInertia = f;
                    d.worldInertia = saved[c].world * f;
                    d.localInertia = saved[c].local * f;
                }
                c.SetParameterChange();
            }
            Plugin.Log.LogInfo("lift: cloth inertia " + (a != null ? "damped" : "restored"));
        }
    }
}
