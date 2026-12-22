using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Our own held (cradle) pose as a humanoid clip, built from muscle values, so the game's head attention rig
// (look around, look at the player while talking) runs on top of it like on any game clip.
// Muscles come from the game's Manabound config (Lift.OwnMuscles*), so tuning there + rebuilding the bundle updates it.
public static class CradleClip
{
    public const string Path = "Assets/Carry/manabound_cradle.anim";
    public const string MirrorPath = "Assets/Carry/manabound_cradle_mirror.anim";
    private const string Config = "D:/dev/beta_1.0.3/BepInEx/config";
    private const float Length = 6f;

    public static void Build()
    {
        string muscles = ReadMuscles();
        var clip = new AnimationClip { frameRate = 30 };
        var names = HumanTrait.MuscleName;
        foreach (var part in muscles.Split(';'))
        {
            var kv = part.Split('=');
            if (kv.Length != 2) continue;
            string n = kv[0].Trim();
            if (!names.Contains(n)) { Debug.LogWarning("cradle: unknown muscle " + n); continue; }
            float v = float.Parse(kv[1].Trim(), CultureInfo.InvariantCulture);
            Set(clip, n, Wave(v, 0f, 1));
        }
        // breathing (3 breaths per loop) on the chest only, and a slow small sway of the spine
        Set(clip, "Chest Front-Back", Breath(Base(muscles, "Chest Front-Back"), 0.05f));
        Set(clip, "UpperChest Front-Back", Breath(Base(muscles, "UpperChest Front-Back"), -0.03f));
        Add(clip, muscles, "Spine Left-Right", 0.08f, 1);
        // a little sway at the wrists, each hand on its own beat
        // up-down only lifts away from her chest (never further in, the hand would sink into her); side to side both ways
        Set(clip, "Left Hand Down-Up", Wave(Base(muscles, "Left Hand Down-Up") + 0.07f, 0.07f, 1, 0f));
        Set(clip, "Left Hand In-Out", Wave(Base(muscles, "Left Hand In-Out"), 0.09f, 2, 1.1f));
        Set(clip, "Right Hand Down-Up", Wave(Base(muscles, "Right Hand Down-Up") + 0.07f, 0.07f, 1, 2.3f));
        Set(clip, "Right Hand In-Out", Wave(Base(muscles, "Right Hand In-Out"), 0.09f, 2, 0.4f));
        // feet: slow small flex and turn at the ankles, toes curl a little
        Set(clip, "Left Foot Up-Down", Wave(Base(muscles, "Left Foot Up-Down"), 0.08f, 1, 0.7f));
        Set(clip, "Right Foot Up-Down", Wave(Base(muscles, "Right Foot Up-Down"), 0.08f, 1, 3.0f));
        Set(clip, "Left Foot Twist In-Out", Wave(Base(muscles, "Left Foot Twist In-Out"), 0.06f, 2, 1.9f));
        Set(clip, "Right Foot Twist In-Out", Wave(Base(muscles, "Right Foot Twist In-Out"), 0.06f, 2, 0.2f));
        Set(clip, "Left Toes Up-Down", Wave(Base(muscles, "Left Toes Up-Down"), 0.1f, 3, 0.5f));
        Set(clip, "Right Toes Up-Down", Wave(Base(muscles, "Right Toes Up-Down"), 0.1f, 3, 2.6f));
        // fingers: relaxed, half curled; twice a loop she squeezes them into a fist for a moment (each finger a touch later)
        string[] fingers = { "Thumb", "Index", "Middle", "Ring", "Little" };
        for (int side = 0; side < 2; side++)
            for (int f = 0; f < fingers.Length; f++)
            {
                string pre = (side == 0 ? "Left " : "Right ") + fingers[f] + " ";
                float lag = f * 0.05f + side * 0.6f;
                bool thumb = f == 0;
                Set(clip, pre + "1 Stretched", Fist(thumb ? -1.2f : -0.1f, thumb ? -1.6f : -0.8f, lag));
                Set(clip, pre + "2 Stretched", Fist(-0.5f, -1.3f, lag));
                Set(clip, pre + "3 Stretched", Fist(-0.5f, -1.3f, lag + 0.03f));
                if (!thumb) Set(clip, pre + "Spread", Fist(0f, -0.4f, lag));
            }
        var s = AnimationUtility.GetAnimationClipSettings(clip);
        s.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(clip, s);
        Directory.CreateDirectory("Assets/Carry");
        AssetDatabase.DeleteAsset(Path);
        AssetDatabase.CreateAsset(clip, Path);
        // the mirror image (a second girl in your other arm): left and right limbs swapped, sideways bends and turns reversed
        var mirror = new AnimationClip { frameRate = 30 };
        foreach (var b in AnimationUtility.GetCurveBindings(clip))
        {
            var c = AnimationUtility.GetEditorCurve(clip, b);
            string n = b.propertyName;
            if (n.StartsWith("Left ")) n = "Right " + n.Substring(5);
            else if (n.StartsWith("Right ")) n = "Left " + n.Substring(6);
            else if (n.Contains("Left-Right"))
            {
                var keys = c.keys;
                for (int i = 0; i < keys.Length; i++) { keys[i].value = -keys[i].value; keys[i].inTangent = -keys[i].inTangent; keys[i].outTangent = -keys[i].outTangent; }
                c = new AnimationCurve(keys);
            }
            AnimationUtility.SetEditorCurve(mirror, EditorCurveBinding.FloatCurve("", typeof(Animator), n), c);
        }
        AnimationUtility.SetAnimationClipSettings(mirror, s);
        AssetDatabase.DeleteAsset(MirrorPath);
        AssetDatabase.CreateAsset(mirror, MirrorPath);
        AssetDatabase.SaveAssets();
        Debug.Log("cradle: clip and mirror built");
    }

    private static string ReadMuscles()
    {
        foreach (var f in Directory.GetFiles(Config, "*anabound*.cfg"))
        {
            // the newest key has the highest number (OwnMuscles17 beats OwnMuscles16 ... and the plain old OwnMuscles)
            var line = File.ReadAllLines(f).Where(l => l.StartsWith("OwnMuscles"))
                .OrderByDescending(l => { var k = l.Substring(10, l.IndexOf('=') - 10).Trim(); return int.TryParse(k, out int n) ? n : 0; })
                .FirstOrDefault();
            if (line != null) Debug.Log("cradle: muscles from " + line.Substring(0, line.IndexOf('=')).Trim());
            if (line != null) return line.Substring(line.IndexOf('=') + 1).Trim();
        }
        throw new Exception("cradle: no OwnMuscles line in " + Config);
    }

    private static float Base(string muscles, string name)
    {
        foreach (var part in muscles.Split(';'))
        {
            var kv = part.Split('=');
            if (kv.Length == 2 && kv[0].Trim() == name) return float.Parse(kv[1].Trim(), CultureInfo.InvariantCulture);
        }
        return 0f;
    }

    private static void Add(AnimationClip clip, string muscles, string name, float amp, int cycles) => Set(clip, name, Wave(Base(muscles, name), amp, cycles));

    /// <summary>3 breaths per loop, no pause: a quicker breath in (0.75 s), a slower breath out (1.25 s).</summary>
    private static AnimationCurve Breath(float v, float amp)
    {
        var c = new AnimationCurve();
        for (int i = 0; i < 3; i++)
        {
            float t = i * 2f;
            c.AddKey(t, v);
            c.AddKey(t + 0.75f, v + amp);
        }
        c.AddKey(Length, v);
        for (int i = 0; i < c.length; i++) c.SmoothTangents(i, 0f);
        return c;
    }

    /// <summary>Relaxed, then a short squeeze at about 1.5 s and 4.5 s of the loop.</summary>
    private static AnimationCurve Fist(float relaxed, float fist, float lag)
    {
        var c = new AnimationCurve();
        c.AddKey(0f, relaxed);
        foreach (float at in new[] { 1.4f, 4.4f })
        {
            c.AddKey(at + lag, relaxed);
            c.AddKey(at + 0.3f + lag, fist);
            c.AddKey(at + 0.9f + lag, fist);
            c.AddKey(at + 1.25f + lag, relaxed);
        }
        c.AddKey(Length, relaxed);
        for (int i = 0; i < c.length; i++) c.SmoothTangents(i, 0f);
        return c;
    }

    private static AnimationCurve Wave(float v, float amp, int cycles) => Wave(v, amp, cycles, 0f);

    private static AnimationCurve Wave(float v, float amp, int cycles, float phase)
    {
        var c = new AnimationCurve();
        int n = Mathf.Max(2, cycles * 8);
        for (int i = 0; i <= n; i++)
        {
            float t = Length * i / n;
            c.AddKey(t, v + amp * Mathf.Sin(t / Length * cycles * Mathf.PI * 2f + phase));
        }
        for (int i = 0; i < c.length; i++) AnimationUtility.SetKeyLeftTangentMode(c, i, AnimationUtility.TangentMode.ClampedAuto);
        return c;
    }

    private static void Set(AnimationClip clip, string muscle, AnimationCurve c) =>
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), muscle), c);
}
