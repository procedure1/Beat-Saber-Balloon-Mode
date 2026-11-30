using System;
using System.Runtime.CompilerServices;
using IPA.Config.Stores;
using IPA.Config.Stores.Attributes;
using IPA.Config.Stores.Converters;

[assembly: InternalsVisibleTo(GeneratedStore.AssemblyVisibilityTarget)]
namespace BalloonMode
{
    public enum FloorBehavior { FloorBounce, FloorBurst, FloorPenetrate }

    // BSIPA generates persistence for virtual properties. Edit UserData/BalloonMode.json
    // with the game closed; menu changes are saved automatically by the same store.
    internal class Config
    {
        public static Config Instance { get; set; }
        public virtual bool EnablePlugin { get; set; } = true;
        // One choice replaces the competing floor booleans from the original mod.
        [UseConverter(typeof(EnumConverter<FloorBehavior>))]
        public virtual FloorBehavior FloorMode { get; set; } = FloorBehavior.FloorBounce;
        // Separate choice for native 360/90 and rotation-enabled custom characteristics.
        [UseConverter(typeof(EnumConverter<FloorBehavior>))]
        public virtual FloorBehavior FloorMode360 { get; set; } = FloorBehavior.FloorBounce;

        // Base launch speed; scaled by saber speed and raised if needed for initial clearance.
        public virtual float InitialBounceSpeed { get; set; } = 18f;

        // Forward / sideways-and-vertical launch ratio. Higher sends more motion into view; 0 removes forward travel.
        public virtual float ForwardMotion { get; set; } = 1.25f;

        // Drag rate (1/second). Higher approaches FinalDriftSpeed sooner; 0 keeps the initial speed.
        public virtual float DampingStrength { get; set; } = 6f;

        // Remaining speed along the hit trajectory after drag; helium adds separate upward motion. Unused when drag is 0.
        public virtual float FinalDriftSpeed { get; set; } = 2.5f;

        // FloorPenetrate only: multiplier for the final straight downward drift after drag.
        // 2 doubles that speed along the whole trajectory; launch speed and upward helium paths are unchanged.
        public virtual float DownwardPenetrationDriftMultiplier { get; set; } = 3f;

        // Target upward speed added gradually, not an acceleration. 0 disables lift; suppressed for straight downward drift below.
        public virtual float HeliumStrength { get; set; } = 6f;

        // Floor-only vertical compression: 0 = none; 0.15 = 15% flatter and only 5% wider. Does not inherit the saber-hit size burst.
        public virtual float FloorBurstSquishStrength { get; set; } = 0.15f;

        // Fraction of downward impact speed returned upward during a pop. Small recoil at every duration; sideways/forward momentum is preserved.
        public virtual float FloorBurstReboundStrength { get; set; } = 0.15f;

        // 0..1 fraction of downward impact speed returned upward for normal bounce (burst OFF). Sideways/forward speed is preserved; 0 still permits helium lift.
        public virtual float FloorBounceStrength { get; set; } = 0.6f;

        // FloorPenetrate only: suppress helium for downward trajectories crossing the floor inside the boundary below.
        public virtual bool DownwardDriftWhenFloorBounceOff { get; set; } = true;

        // Boundary each side of player, roughly lanes -2..6. Outside crossings retain helium; inside drift straight with drag, not downward force.
        public virtual float DownwardDriftFloorHalfWidth { get; set; } = 2.4f;

        // false: natural trajectory, no lane nudge. true: clear the wider boundary before rising.
        // Only FloorBounce uses avoidance. FloorPenetrate and FloorBurst always ignore it.
        public virtual bool AvoidPlayerArea { get; set; } = false;
        public virtual bool AvoidPlayerArea360 { get; set; } = false;

        // Minimum sideways clearance in metres; only in FloorBounce with AvoidPlayerArea on.
        // Natural paths already beyond this boundary are unchanged (this is not a maximum).
        public virtual float AvoidPlayerAreaDistance { get; set; } = 0.5f;
        // Same clearance rule for 360/90 maps, measured in the map's rotated lane frame.
        public virtual float AvoidPlayerAreaDistance360 { get; set; } = 1.5f;

        // Extra uniform scale at peak (legacy name). 1.5 = up to 2.5x size; slower hits reduce it slightly. 0 disables the burst.
        public virtual float SquishStrength { get; set; } = 1.2f;

        // Balloon sound volume, 0..1; layered over the normal hit sound. 0 mutes only the balloon sound.
        public virtual float HitSoundVolume { get; set; } = 0.25f;

        // Normal hit sound multiplier while Balloons is enabled: 0 = mute, 1 = unchanged; clamped to 0..1.
        public virtual float NormalHitSoundVolume { get; set; } = 1f;

        // Load numbered MP3s 01 through this count, then choose randomly. Missing files are skipped.
        public virtual int HitSoundVariationCount { get; set; } = 9;

        // Time to reach peak size, then immediately shrink; keep shorter than SquishDuration.
        public virtual float SquishRiseTime { get; set; } = 0.02f;

        // Total burst time, including growth and return to normal size; irrelevant when SquishStrength is 0.
        public virtual float SquishDuration { get; set; } = 0.16f;

        // Seconds from contact to disappearance; never disables recoil. Brief compression/recovery, then a quick collapse in the final 20% (at most 0.02s).
        public virtual float FloorBurstDuration { get; set; } = 0.07f;

        // Lift time constant: reaches about 63% of HeliumStrength after this long. Higher gives a gentler upward curve.
        public virtual float HeliumRiseTime { get; set; } = 0.45f;

        // Delay before helium begins on downward launches; floor rebound starts lift immediately. No effect when helium is suppressed.
        public virtual float DownwardLiftDelay { get; set; } = 0.22f;

        // Default-mode central boundary on each side. Only predicted returns inside it receive a nudge; unused in wide mode.
        public virtual float DownwardCenterHalfWidth { get; set; } = 0.6f;

        // Default-mode escape target each side (outer-lane centers); not a clamp. Keep greater than DownwardCenterHalfWidth.
        public virtual float DownwardOuterLaneDistance { get; set; } = 0.9f;

        // Maximum nudge duration; shortened to finish by floor contact or the upward turn. No effect when no nudge is needed.
        public virtual float DownwardSideStepTime { get; set; } = 0.28f;

        // Abs(sideways/downward swing) above this follows the swing's diagonal; smaller ratios retain contact response and prefer the nearer escape side.
        public virtual float DownwardSwingSideThreshold { get; set; } = 0.15f;

        // World-space floor Y, normally 0. Used for burst/bounce contact and the no-floor drift boundary prediction.
        public virtual float FloorHeight { get; set; } = 0f;

        // Approximate center height above the floor for contact prediction. Burst then anchors the visible mesh to FloorHeight; independent of the size burst.
        public virtual float FloorClearance { get; set; } = 0.25f;

        // 0 = 2D audio, 1 = fully spatial at the hit location; intermediate values blend them. Does not affect normal hit audio.
        public virtual float HitSoundSpatialBlend { get; set; } = 1f;

        // Distance from listener before spatial attenuation starts. Relevant only to the spatial component.
        public virtual float HitSoundMinDistance { get; set; } = 1f;

        // Distance where linear spatial attenuation reaches silence; keep greater than HitSoundMinDistance.
        public virtual float HitSoundMaxDistance { get; set; } = 12f;

        // Seconds before removing a balloon; shrinks away over the last 0.45s. Also limits motion prediction; keep above 0.45s.
        public virtual float Lifetime { get; set; } = 2.4f;

        public virtual void OnReload() { }
        public virtual void Changed() { }
        public virtual void CopyFrom(Config other) { }

        // Keep NaN, infinity, negative times, and extreme JSON edits out of motion/audio.
        internal static float SafeFloat(float value, float min, float max, float fallback) =>
            float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Max(min, Math.Min(max, value));
    }
}
