# Balloon Mode

Standalone cosmetic Beat Saber mod, targeting the same current 1.44.1 installation as AutoBS.

## Files
- `Plugin.cs`: BSIPA initialization, config store, Harmony and menu registration.
- `Config.cs`: JSON defaults and documented tuning values (no rebuild needed).
- `GameplayInstaller.cs`: selects standard or 360/90 settings from the gameplay characteristic for every map.
- `BalloonMode.cs`: intact-note copying, movement, floor effects and sound playback.
- `Patches/BalloonPatches.cs`: game hooks; a partial BalloonMode class so helpers stay private.
- `UI/GameplaySetupView.cs` and `.bsml`: bindings and gameplay tab layout.
- `UI/MenuInstaller.cs`: SiraUtil/Zenject menu lifecycle, following AutoBS conventions.

## Build and install
Build the existing solution in Visual Studio. References use `BeatSaberDir` in the project; change it or pass `/p:BeatSaberDir=...` for another installation. References are not copied to output. There is deliberately no automatic deployment step.

Copy `bin/Debug/BalloonMode.dll` (or Release) into that installation's `Plugins` folder. Requires BSIPA, BSML and SiraUtil. Disable AutoBS's balloon feature while using this mod to prevent two sets of visual/audio hooks. Other AutoBS features can remain enabled.

## Settings and sounds
The Balloon Mode gameplay tab has Enable Plugin, Floor Mode, both volumes, and Avoid Player Area. BSIPA persists them with the advanced settings in `UserData/BalloonMode.json`. Edit JSON with the game closed; restart for audio preload/spatial settings. `BalloonMode.example.json` is a reference of all defaults, not another active config file.

FloorMode and FloorMode360 accept `FloorBounce` (default), `FloorPenetrate`, or `FloorBurst`. These are exclusive. Penetrate follows the existing straight downward drift near the player and permits helium for projected floor crossings outside the configured boundary. AvoidPlayerArea applies only in Floor Bounce mode; Floor Penetrate and Floor Burst ignore it.

Place `Balloon_Punch_01.mp3` through `Balloon_Punch_09.mp3` in `UserData/BalloonMode/Sounds`. HitSoundVariationCount controls how many are loaded. Missing sounds do not stop the visuals. Existing AutoBS sound files can be copied there; they are not embedded in the DLL.

The initial tuning preserves the copied code, including a 0.07-second floor burst and 1.2 saber-hit squish. Score judgement remains the game's original behavior. In-game menu, audio and VR visuals still require testing after installation.

DownwardPenetrationDriftMultiplier (JSON only, default 2.0) multiplies the terminal drift speed of downward FloorPenetrate balloons with suppressed helium. It preserves initial launch speed and trajectory. Avoid Player Area off now means no lane nudge; Floor Penetrate and Floor Burst always ignore avoidance, including helium returns and hits that never reach the floor.



Standard Maps controls edit FloorMode and AvoidPlayerArea; 360/90 Maps controls edit FloorMode360 and AvoidPlayerArea360. JSON-only clearance defaults are DownwardOutsideDistance = 0.5 metres and DownwardOutsideDistance360 = 1.5 metres. Native 360/90 characteristics and custom characteristics marked for rotation/360 movement select the latter group, including generated 360/90 modes. Selection is refreshed for every gameplay scene; volumes and other motion settings remain shared. The startup map-settings log reports the selected group and effective values.

