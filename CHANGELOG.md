# Changelog

## 0.2.2

- **Settings file:** now `BepInEx\config\manabound.cfg`. The old `com.epicopy.manabound.cfg` is renamed at the first start, with your settings.
- Ready for the [LethalFantasy Mod Manager](https://github.com/EPIC3D/LethalFantasy-ModManager): the package says which game version it was tested with.
- Listed as "Manabound" in the **MODS** tab of the game's settings (needs the Mod Menu, which you can install with the Mod Manager).
- Fix: put down on something in the open and growing there, she could have jumped up onto a wall or a branch beside her.

## 0.2.1

- Fix: she could stay tiny for good after a shrink house; now she always gets her own size back when you do.
- Leave her behind in a shrink house and, once you are out and grown, she shoots up to 8 m for a moment, breaks the house apart with a fitting line and goes back to her own size. With her twin about to stomp the house she comes to you by magic instead: a shield bubble, a puff and a line of her own (`[Lift] HouseBurst`; 0 = always by magic).
- Twins: when the big one's foot comes down on the tiny one, a shield bubble protects her.
- Fix: entering a shrink house with her in your arms could leave you both in front of the closed door, still tiny.
- Fix: put down on a leyline or in a house without its roof she sank into the floor.

## 0.2.0

> **Please note:** this version adds a lot, and there are more edge cases (twins, sizes, houses, revives) than I had the time and energy to test. Some of the fixes below have not been tried in the game yet. If you run into a bug, please report it on [GitHub](https://github.com/EPIC3D/LethalFantasy-Manabound/issues), if possible with your `BepInEx\LogOutput.log`. I will try to fix what comes in for 0.2.1.

- **The twins are supported now.** The one who killed you is the one who shrinks; the other keeps her size and goes on as usual. They are fed in turns (the turn also passes on when one has grown a step), and while both are small each food counts double. A **Brawny** character can carry both at once (up to 4 m each). Set `[Weak] TwinsToo` to false to turn it off for them.
- **Potions** can be thrown into her mouth: shield (no magic leak and a little growth for a minute), sprint (food counts double), infinite shield (she eats anything), item sight (one growth step at once). Blessed ones are stronger or last longer.
- **Barefoot while small:** below 11 m she goes barefoot whatever footwear you chose, and puts her own back on when she has grown past it. Your saved outfit is not changed.
- **Start size:** a shrunk giantess now starts at a natural human height (set per character in `[Size]`).
- **Wake-up scene only once:** after you have played it to its end she just sits next to you from then on (`[Weak] WakeSceneOnce`; set `WakeSceneSeen` to false to see it again).
- The food she wishes for counts double. She accepts up to two blessed other foods, sulking. Too big to carry, she shoves you away at the third wrong food, then says sorry.
- Fix: sinking into the ground, hopping and falling through house floors after a revive.
- **Shrinking together:** when a shrink house, a trap or shrinking dust makes you small with her in your arms, she shrinks with you, and you both grow back together. With nobody left to stomp the shrink house its door opens by itself after 2 minutes (`[Lift] ShrinkHouseOpens`).
- Fix (twins): leylines and shrink houses no longer wait for a tiny twin who cannot come; the big one goes.
- Fix (twins): the big one's own growth no longer fills the tiny one's growth bar.
- Fix (twins): both are solid now while sitting or on all fours (you can climb into her lap), not only one of them.
- Fix (twins): one put down in a house waits there too, whichever of them it is, until you press **F7**.
- Fix: after a revive while she was sitting or in a pose she no longer gets stuck.
- Fix: a small one whose food bar is already full can still grow from being fed.
- Holding out food while she is angry calms her: she forgives you.
- Fix: following you or being fed no longer makes her forget a leyline or a crucible orb.
- Fix: a leyline no longer keeps taking your food after you have left its circle.
- Fix: a statue's firework no longer follows her forever while she sits or is carried.

## 0.1.3

- Improved crawl physics.
- Manabound now stays out of the lobby (Handle With Care looks after the lobby), so both mods can be installed together without getting in each other's way. The pose test keys are off in the lobby by default.
- Fix: the foot-climb size limit no longer applies in the lobby.
- The clothes test key (`[Testing] HideClothesKey`) is off by default.

## 0.1.2

- Carrying her: up to 6 m for everyone, up to 8.5 m with the **Brawny** class (less stamina use, less slowdown). Above 4 m she walks on her own again.
- While you carry her your hands are full: held items are put away, no throwing or picking up.
- Her weight joke (with a blush) now comes while your stamina drains; the "carry me home" line no longer plays on every lift.
- Feeding: food hitting the middle of her face counts; the feeding pose only when you are close and aim at her.
- Wanted-food icon: only foods that really lie around; a new wish when that food is gone; after 2 minutes without it her growth charge drops a little and she wants something else. The icon now sits over her head right after the wake-up talk.
- Rides: also above 90 m with the *foot climber* perk; only while she stands or walks (no more interrupted house stomps); **G** also puts you down; a walk blocked by an obstacle is dropped instead of hanging.
- Foot climbing: not below 90 m, except while she kneels or crawls for feeding; never while carrying or riding.
- Fix: her step shockwave below 90 m reached as far as at 90 m (hits from far away).
- Fix: kneeling next to a steep bank lifted her into the air.
- Fix: her stomp stain no longer turns her legs black when she is small.

## 0.1.1

- Fix: with the *foot climber* minor perk Akipo froze (no AI, no passive growth). If the whole-body grab cannot be set up on her mesh, the mod now falls back to the game's own foot grab.
- Whole-body foot grab (*foot climber* perk): works on more outfits, and her upper body, arms and clothes can now be grabbed too (not only the legs up to the waist).

## 0.1.0

First public release.

- Hidden small-size story: a revive that would take Akipo below 90 m leaves her tiny and weak.
- Wake-up scene in her lap with dialogue, blinking vision and slow recovery.
- Carry her in your arms (G): speed and stamina depend on her size.
- Magic leak below 90 m (distance based), with motes from her heart; pain when empty.
- Feeding by throwing food into her mouth; sad instead of angry on wrong food.
- Growth in size steps back to 90 m, also while sitting.
- Moods, blush on the first lift, crying when left alone too long.
- Follows you by default below 90 m; paths and gates around walls.
- Ride her from 24 m (G at her feet), spot by major blessing; middle mouse waypoints.
