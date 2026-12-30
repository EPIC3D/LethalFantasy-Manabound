<p align="center">
  <img src="assets/manabound_banner.svg" alt="LethalFantasy Manabound" width="600">
</p>

<p align="center">
  <img src="https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fraw.githubusercontent.com%2FEPIC3D%2FLethal-Fantasy-Projects%2Fmain%2Fdownloads.json&query=%24.repos.Manabound.total&color=green&label=Total%20Downloads" alt="Total Downloads">
  <img src="https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fraw.githubusercontent.com%2FEPIC3D%2FLethal-Fantasy-Projects%2Fmain%2Fdownloads.json&query=%24.repos.Manabound.latest&color=blue&label=Latest%20Release" alt="Latest Release Downloads">
</p>

<br>

# LethalFantasy – Manabound

*She gave everything to bring you back. Now it's your turn to carry her.*

A BepInEx plugin for **LethalFantasy** that adds a small hidden story to a run.
If she revives you and the revive would take her below 90 m, she does not stop
at 90 m: she gives up almost all of her magic and ends up tiny and too weak to
walk. You wake up with your head in her lap. From then on you carry her, feed
her, and grow her back to full size together.

| What happens | How it plays |
| --- | --- |
| **Wake-up scene** | You come to with your head in her lap while she caresses you. Your stamina and health refill slowly and your vision blinks open. You talk about what happened (answer bubbles), then get up while she stays sitting, crying and exhausted. |
| **Too weak to walk** | Below about 4 m she just sits. Pick her up and carry her in your arms (**G**); your hands are full meanwhile (no items, no throwing). Above 4 m she walks again, but you can still carry her up to 6 m, or up to 8.5 m with the **Brawny** class (which also uses less stamina and slows you less). The bigger she is, the slower you walk. From about 2.6 m walking with her costs stamina; when it runs out you can barely move, and she may tease you about her weight. |
| **Magic leak** | Below 90 m her magic slowly drains instead of growing by itself. It drains faster the farther and longer you are away from her, so bring her with you. Faint blue motes rise from her heart. When it is empty they turn red, and she is in pain now and then. |
| **Feeding** | Throw food straight into her mouth (or her face). When you come close and aim at her, she crouches, sits or kneels to catch it, depending on her size. An icon over her head shows the food she wants, and a trail points to it. Bring it within 2 minutes, or her growth charge drops a little and she wants something else. If you throw the wrong food, she does not get angry; she gets sadder each time, and eventually cries. |
| **Potions** | Throw a potion into her mouth: shield (no magic leak and a little growth for a minute), sprint (food counts double), infinite shield (she eats anything), item sight (one growth step at once). Blessed ones are stronger or last longer. |
| **Growing back** | Each growth spurt takes her to the next size step (4, 8, 12, 24, 48 m…), even while she sits. Each step needs a little more food. She does not grow by herself until she is back at 90 m. |
| **Moods** | She is sad while you leave her sitting, and smiles when you carry her or hold food. She blushes the first time you lift her. If you leave her alone for a long time, she cries when you come back. |
| **Barefoot** | Below 11 m she goes barefoot whatever footwear you chose, and puts her own back on when she has grown past it. |
| **Shrinking together** | When a shrink house, a trap or shrinking dust makes you small with her in your arms, she shrinks with you, and you grow back together. |
| **Following you** | Once she can walk again (below 90 m), she follows you by default, along the paths and through the gates where walls are in the way. **F6** turns this off. |
| **Riding her (hidden bonus)** | From 24 m until she is back at 90 m (above 90 m too with the *foot climber* minor perk), look at her feet while she stands or walks and press **G** to ask for a ride; **G** or **R** puts you down. Where you ride depends on your major blessing: Charm → chest, Giantess warmth → shoulder, Well rested → head, Blessed steps → thigh. While you ride, the **middle mouse button** sets a waypoint where you look: she walks there, waits a moment, then wanders again. |

- **Hidden:** none of this appears in a normal run. It only starts when a revive
  would take her below 90 m. Set the game's *revive height lost* high enough to
  get there.
- **The game's own lines:** most dialogue uses existing game lines, so it is
  voiced if [LethalFantasy-TTS](https://github.com/EPIC3D/LethalFantasy-TTS) is
  installed. A few lines (your answers and some of hers) are the mod's own
  English text.
- **The twins too:** the one who killed you
  shrinks, the other keeps her size, and they are fed in turns. A **Brawny**
  character can carry both (up to 4 m each). They have no wake-up scene.
  `TwinsToo = false` under `[Weak]` in the config turns it off for them.

Supports **LethalFantasy beta 1.0.3** (Akipo and the twins).

**LethalFantasy** is made by **LadyAlice** – support the original game on
[Patreon](https://www.patreon.com/cw/LadyAliceR18). This is an unofficial
fan-made mod and is not affiliated with or endorsed by the game's creator.

**Manabound** is made by **EPIC3D** (aka Epicopy / Epicolor) –
[GitHub](https://github.com/EPIC3D).

> **Disclaimer:** This software is provided "as is", without warranty of any
> kind. Use it at your own risk. The author accepts no responsibility for any
> damage, data loss or game issues resulting from its use. This is an early
> release: save your progress first. See [LICENSE](LICENSE) for details.

## Known issues and untested areas

The 0.2 versions have many edge cases and not all of them could be tested. Please
report bugs on the [Issues](../../issues) page, if possible with your
`BepInEx\LogOutput.log`; fixes come with the next versions.

- **Footwear:** only tested **barefoot** and in **high heels**, and even with
  those it is not bug-free yet. Other shoes may put her feet or hips into the
  ground or floor in the sitting, lap and crouch poses.
- **Sinking into the ground / floors:** she can still sink into the floor
  inside houses (especially on upper floors) or into the ground right after
  the wake-up scene.
- **Getting stuck:** after being put down from a ride you can occasionally get
  stuck in the level, and *Unstuck* puts you back on the same spot. Asking for
  a ride again and sending her somewhere else with a waypoint frees you.
- **Wake-up spot:** you wake up on open grass near the level's start point.
  On some maps that spot can still be close to a house or a wall.
- **Quitting during the wake-up scene** has not been tested: the camera or
  your arms may stay hidden until the next level.
- **Faces:** when several things change her expression at once (pain, a blush,
  a smile), one can cut another short.
- **Performance indoors:** the floor checks inside houses are not optimised
  yet. On slow PCs this may cost a few frames.
- **Gate crawling** (small Akipo crawling through the doorways between walled
  areas) works, but after a crawl she sometimes stomps in place when you call
  her.
- **Twins:** new and less tested than Akipo. Rides only work with one of them, and shrine
  blessings always go to the same one. **Lobby:** the mod does nothing there.
- **Other mods** that change her size, poses or the revive have not been tested
  together with this one.
- **Not yet tested:** a whole run from tiny back to 90 m in one go, every map,
  and languages other than English.

## Download

Get the ready-to-use package from the [Releases](../../releases) page. It
contains `BepInEx\plugins\Manabound\manabound.dll`, `manabound.bundle`
(animation clips for the crawl and the carry pose; see [Notes](#notes)) and
`game-versions.txt` (the game versions it was tested with, for the Mod Manager).

## Installation

### With the Mod Manager (recommended, Windows)

The [LethalFantasy Mod Manager](https://github.com/EPIC3D/LethalFantasy-ModManager)
installs BepInEx and the mods, checks their signatures and keeps them up to date.

1. Download the Mod Manager from its Releases page, start it and choose your game
   folder.
2. Install BepInEx there if it is missing.
3. Choose **Manabound** and install it.

### By hand

1. Install [**BepInEx 5 (x64)**](https://github.com/BepInEx/BepInEx/releases) into the LethalFantasy folder and start the game once.
2. Unzip the package into the LethalFantasy folder, so that its files end up in
   `<LethalFantasy>\BepInEx\plugins\Manabound\`. The `.sig` file on the Releases
   page is only for the Mod Manager.

### First start

In the game, raise *revive height lost* so that a revive takes her below
90 m. Then let her revive you.

## Controls

| Key | What it does |
| --- | --- |
| **G** | Pick small Akipo up / put her down; at her feet from 24 m: ask for a ride |
| **R** | While riding: ask her to put you down |
| **Middle mouse** | While riding: set a waypoint where you look |
| **F6** | Following on/off |
| **F7** | Call her to you |
| **F5 / F9 / F10 / F11** | Poses: all fours / crouch / kneel / sit |
| **Right Ctrl + arrows / PageUp / PageDown** | While riding: move your seat up/down, back/forward, lift (saved per size) |
| **Right Shift + Left / Right** | While riding: move your seat left/right |

**Fallback keys** (older prototype controls, kept because this release is still
buggy; they also work outside the hidden story):

| Key | What it does |
| --- | --- |
| **Insert** | She picks you up / puts you down |
| **Delete** | While riding: next riding spot |
| **Pause** | While riding: fixed selfie camera / free look |
| **Home** | Her revive hand-hold pose on/off |

All keys can be changed in the config.

## Configuration

Everything can be tuned in `<LethalFantasy>\BepInEx\config\manabound.cfg`
(created on the first start; the `com.epicopy.manabound.cfg` of versions up to 0.2.1
is renamed, with your settings): sizes, growth steps, leak speed, carrying speed
and stamina, the wake-up camera and lines, and more. Every setting has a short
description in the file.

With the optional **Mod Menu** (in the Mod Manager's list) switches, choices and
sliders can also be changed in the game: settings, **MODS** tab. Keys, texts and
numbers without a range may need the file.

## Building from source

Requirements: .NET SDK (any version that can build `netstandard2.1`) and a local
LethalFantasy install **with BepInEx 5**. The build references the game's own
`Assembly-CSharp.dll`, Unity, MagicaCloth and BepInEx assemblies, which are not
part of this repository.

```powershell
# 1. Tell the build where your game is
Copy-Item GamePath.props.example GamePath.props
#    then edit GamePath.props -> <LethalFantasyDir>

# 2. Build
dotnet build src\Manabound\Manabound.csproj -c Release
```

The animation bundle is built with Unity 2022.3.62 from the `unity` project
(menu *Manabound → Build bundle*, or `-executeMethod BuildBundles.Build`).
The game's crawl clips are not in this repository; take `manabound.bundle` from
the release, or export the three clips from the game's alpha build into
`unity/Assets/Crawl/` yourself.

## Notes

- This is an unofficial fan mod and is not affiliated with the LethalFantasy developers.
- **Game content in the bundle:** `manabound.bundle` contains Akipo's three crawl
  animation clips (*Crawl Start*, *Crawl Loop Fwd*, *Crawl Stop*), taken from the
  game's own alpha build. They are the intellectual property of the game's
  author, **LadyAlice**, are included only so that small Akipo can crawl through
  the gates, and are **not** covered by this project's MIT license.
- Everything else in the bundle (the carry pose `manabound_cradle`) is generated
  by this project.
- No other game content is included or redistributed: no game, Unity, BepInEx or
  Harmony binaries, no game audio and no dialogue text. The mod refers to the
  game's own lines by their internal names; the game shows them from your own
  installation.

## License

[MIT](LICENSE) – covers the mod's own code and the generated carry pose only,
not the game's crawl clips described in [Notes](#notes).

## Support

If you enjoy the game, please support its author, LadyAlice, first:
<https://www.patreon.com/cw/LadyAliceR18>.

If you'd also like to support this mod:

[![ko-fi](https://ko-fi.com/img/githubbutton_sm.svg)](https://ko-fi.com/E6Z42AUOBQ)
