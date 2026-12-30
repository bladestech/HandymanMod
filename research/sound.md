# Machine sounds

The owner heard the first drafts and found most of them toy-like. `art/sounds.py` now simulates the parts instead: uneven
cylinder firing, exhaust pipe, ringing block and casing, chopped fan air and burner turbulence. The owner found
version 2 much better and asked for more work on the diesel and furnace only. Version 3 offers takes A and B of those two.
Version 4 adds the faint belt and bearing squeaks the owner asked for to the diesel, furnace and air conditioner. They follow
the shaft and stay even in level, because one loud squeak would give the 8 s loop away. The heat pump has none. Real recordings were considered, but their background noise put the owner off.

Game V3.5.0 b16, Unity 2022.3.62. "IL" means read in Assembly-CSharp.dll. "Bundle" means read from the
serialized prefab in the game's Addressables. Nothing here has been run in the game, and nobody has
listened to the WAV files yet.

## How the game does it

- `sounds.xml` goes through `SoundsFromXml.CreateSounds` and `Parse` into `Audio.XmlData`, stored by lower-case
  group name in `Manager.audioData`. `ClipName` is kept as written. `AudioSource` must come before
  `AudioClip`, because the clip copies it while parsing. (IL)
- `Manager.Play(Vector3, group, entityId, wantHandle, volumeScale)` picks a clip and calls
  `Manager.LoadAudio(forcedLooping, distance, clipName, audioSourceName)`. That clones the AudioSource prefab,
  then looks for the clip in the public static `Manager.audioClipAssetCache` before `DataLoader.LoadAsset`. (IL)
- `Play` and `Stop` return at once on a dedicated server or without a local player. (IL, `CheckGlobalPlayRequirements`)
- A one-shot beyond the source's `maxDistance` is not created. A loop always is. (IL)
- Loops are stored by position and group in `loopingOnPosition`. `Manager.Stop(position, group)` needs the same position. (IL)
- Generator start and stop: `PowerSource.set_IsOn` calls `HandleOnOffSound`, which broadcasts `get_OnSound` or
  `get_OffSound`. `PowerGenerator` hardcodes `generator_start` and `generator_stop`. Plain `PowerSource` returns "",
  which plays nothing. (IL)
- Generator loop: `BlockPowerSource.updateState` toggles the child `Activated`. In `generatorBankAPrefab` that child has
  an `AudioPlayer` with `soundName` `generator_run`, no delay and no duration limit. It plays when enabled and stops when
  disabled. (IL and bundle) The block XML only names `SoundPickup` and `SoundPlace`.
- `AudioSource_Generators.prefab`: volume 0.3, custom falloff to silence at 15 m, full 3D, no doppler, mixer
  group assigned. `AudioSource_Interact_Large`: volume 0.5, 5 to 50 m, doppler on. (Bundle)
- Volume: the overall audio option sets `AudioListener.volume`, so it covers every source. (IL)
- Pausing: `GameManager.updatePauseState` pauses everything in `Manager.playingAudioSources`. `Play` adds to it. (IL)
- `StopDistantLoopingPositionalSounds` runs after a respawn. Its counterpart
  `RestartNearbyLoopingPositionalSounds` has no caller, so a stock loop can stay silent. (IL)

## Playing loose files

`DataLoader` resolves asset bundles, Addressables (`@:`) or Resources. It cannot open a loose WAV, even with a mod path. (IL)

Chosen route, in `run/sound/Sounds.cs`:

1. `Config/sounds.xml` adds groups that use the stock generator AudioSource and `ClipName="hm:diesel_loop"`.
2. A Harmony prefix on `Audio.Manager.LoadAudio` sees `hm:`, parses the WAV, calls `AudioClip.Create` and `SetData`,
   and puts the clip in `audioClipAssetCache`. The game does the rest. A bad file logs once and stays silent.
3. `HmSound` on a block removes `AudioPlayer` from our cloned prefab only and adds `MachineSound`, which follows
   `Activated`: start, a crossfade into the loop, then stop. The stock prefab asset is not changed.
4. Postfixes on `PowerGenerator.get_OnSound` and `get_OffSound` return "" for blocks with `HmSound`.

`UnityWebRequestMultimedia` also works in this Unity version (the game's `WaveCleanUp` uses it), but it is asynchronous.

To install:

- Copy `run/sound/Sounds.cs` to `src`, `run/sound/sounds.xml` to `Handyman/Config`, and the WAVs to `Handyman/Sounds`.
- Set `Sounds.Folder` beside `GridModels.Folder` in `src/HandymanMod.cs`.
- Call `Sounds.Attach(root,props)` in `GridModels.Compose` before its dedicated server return.
- Add `<property name="HmSound" value="diesel,1"/>` to `hmIndustrialGenerator`.
- Add `UnityEngine.AudioModule` to the references in `build-mod.ps1`, and check that packaging includes the new files.
- Other machines need a child named `Activated` that is active while they run.

## Checked here

- `Sounds.cs` compiles against the game's assemblies as C# 5.
- Its WAV reader reads all 12 files and rejects empty and malformed input.
- `art/sounds.py` gives byte-identical files on a second run.

## Needs an in-game test

- The prefix fires, `SetData` succeeds, and the modded `sounds.xml` is applied.
- Start, crossfade, loop and stop on a real generator, including switching off during start-up.
- No stock generator sound under ours, and a stock generator bank still sounds normal.
- Pause, volume slider, walking out of range and back, respawn, and chunk reload while running.
- A second player hears it, and a dedicated server logs nothing.
- Whether 15 m is far enough for the diesel. `AudioSource_Interact_Large` is the ready 50 m choice.
- `GridMotion.Engine` spins the engine up as soon as it is switched on, but the diesel cranks for about 1.3 s first.
  A matching delay would look better. The run-down is about 3.3 s in both.

## The sounds

`python art/sounds.py OUTDIR` writes them. Everything is synthesised from sine waves and seeded noise. No recordings are used.

- Diesel: 1800 rpm, 60 firings a second, four uneven cylinders, so it throbs at 15 Hz. Starter grind, catch, overshoot.
- Air conditioner: 120 Hz mains hum beating at 3.5 Hz against the compressor, under fan air.
- Heat pump: 560 Hz inverter whine that ramps with the compressor, low body, soft air. Valve hiss and gurgle on start.
- Furnace: unpitched, flickering roar with a blower. Inducer, nine igniter ticks, whoomph, blower. The blower runs on after the burner cuts.

Loops are periodic by construction. Each start file ends with the last 0.5 s of its loop, sample for sample, and each stop
file begins with the first 0.18 s or more of it. Loops are set to -21 LUFS; use the `HmSound` volume for real differences.
Full figures are in `run/sound/measurements.txt`, made by `run/sound/measure.py`. By spectrum alone the closest pair is heat pump and
furnace (third-octave shapes correlate at 0.93). They differ in tone: the heat pump has a steady whine and the furnace has no pitch.

The owner chose take B of the diesel and furnace. `python art/sounds.py Handyman/Sounds` now writes the shipped set.
