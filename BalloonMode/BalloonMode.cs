using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Networking;

namespace BalloonMode
{
    /// <summary>
    /// Cosmetic intact notes with an impact bounce, air drag, helium lift and squash.
    /// No colliders or changes to scoring.
    /// </summary>
    public partial class BalloonMode : MonoBehaviour
    {
        // Settings are stored in UserData/BalloonMode.json; see Config.cs for defaults.
        // These accessors keep the animation code readable and guard invalid hand-edited values.
        // Distances are metres, times are seconds, and speeds are metres per second.

        // --- Main: launch, air resistance and helium ---
        internal static float InitialBounceSpeed => Config.SafeFloat(Config.Instance.InitialBounceSpeed, 0f, 100f, 18f);
        internal static float ForwardMotion => Config.SafeFloat(Config.Instance.ForwardMotion, 0f, 100f, 1.25f);
        internal static float DampingStrength => Config.SafeFloat(Config.Instance.DampingStrength, 0f, 100f, 6f);
        internal static float FinalDriftSpeed => Config.SafeFloat(Config.Instance.FinalDriftSpeed, 0f, 100f, 2.5f);
        internal static float DownwardPenetrationDriftMultiplier => Config.SafeFloat(Config.Instance.DownwardPenetrationDriftMultiplier, 0f, 100f, 2f);
        internal static float HeliumStrength => Config.SafeFloat(Config.Instance.HeliumStrength, 0f, 100f, 6f);

        // --- Main: floor burst, bounce and downward drift ---
        internal static bool FloorBurstEnabled => MapSettings.FloorMode == FloorBehavior.FloorBurst;
        internal static float FloorBurstSquishStrength => Config.SafeFloat(Config.Instance.FloorBurstSquishStrength, 0f, 100f, 0.15f);
        internal static float FloorBurstReboundStrength => Config.SafeFloat(Config.Instance.FloorBurstReboundStrength, 0f, 1f, 0.15f);
        internal static bool FloorBounceEnabled => MapSettings.FloorMode == FloorBehavior.FloorBounce;
        internal static float FloorBounceStrength => Config.SafeFloat(Config.Instance.FloorBounceStrength, 0f, 1f, 0.6f);
        internal static bool DownwardDriftWhenFloorBounceOff => Config.Instance.DownwardDriftWhenFloorBounceOff;
        internal static float DownwardDriftFloorHalfWidth => Config.SafeFloat(Config.Instance.DownwardDriftFloorHalfWidth, 0f, 100f, 2.4f);

        // --- Main: keeping upward returns away from the player ---
        // Applies to downward hits that will return upward. Natural paths already outside
        // the selected boundary get no sidestep; balloons are never clamped to a lane.
        internal static bool DownwardAvoidPlayerArea => MapSettings.AvoidPlayerArea;
        internal static float DownwardOutsideDistance => MapSettings.AvoidPlayerAreaDistance;

        // --- Main: impact size burst and sound ---
        internal static float SquishStrength => Config.SafeFloat(Config.Instance.SquishStrength, 0f, 100f, 1.2f);
        private static float HitSoundVolume => Config.SafeFloat(Config.Instance.HitSoundVolume, 0f, 1f, 0.25f);
        private static float NormalHitSoundVolume => Config.SafeFloat(Config.Instance.NormalHitSoundVolume, 0f, 1f, 1f);
        private static int HitSoundVariationCount => Math.Max(1, Math.Min(64, Config.Instance.HitSoundVariationCount));
        // Relative to this Beat Saber install: UserData/BalloonModeBalloonSounds/Balloon_Punch_01.mp3, etc.
        private static string HitSoundFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "UserData", "BalloonModeSounds"));

        // --- Advanced: animation timing ---
        internal static float SquishRiseTime => Config.SafeFloat(Config.Instance.SquishRiseTime, 0.01f, 100f, 0.02f);
        internal static float SquishDuration => Config.SafeFloat(Config.Instance.SquishDuration, 0.01f, 100f, 0.16f);
        internal static float FloorBurstDuration => Config.SafeFloat(Config.Instance.FloorBurstDuration, 0.01f, 100f, 0.07f);
        internal static float HeliumRiseTime => Config.SafeFloat(Config.Instance.HeliumRiseTime, 0.01f, 100f, 0.45f);
        internal static float DownwardLiftDelay => Config.SafeFloat(Config.Instance.DownwardLiftDelay, 0f, 100f, 0.22f);

        // --- Advanced: lane routing and floor geometry ---
        // Side distances use the player's position at impact and rotate with the map.
        internal static float DownwardCenterHalfWidth => Config.SafeFloat(Config.Instance.DownwardCenterHalfWidth, 0f, 100f, 0.6f);
        internal static float DownwardOuterLaneDistance => Config.SafeFloat(Config.Instance.DownwardOuterLaneDistance, 0f, 100f, 0.9f);
        internal static float DownwardSideStepTime => Config.SafeFloat(Config.Instance.DownwardSideStepTime, 0.01f, 100f, 0.28f);
        internal static float DownwardSwingSideThreshold => Config.SafeFloat(Config.Instance.DownwardSwingSideThreshold, 0f, 100f, 0.15f);
        internal static float FloorHeight => Config.SafeFloat(Config.Instance.FloorHeight, -10f, 100f, 0f);
        internal static float FloorClearance => Config.SafeFloat(Config.Instance.FloorClearance, 0f, 100f, 0.25f);

        // --- Advanced: spatial balloon audio ---
        private static float HitSoundSpatialBlend => Config.SafeFloat(Config.Instance.HitSoundSpatialBlend, 0f, 1f, 1f);
        private static float HitSoundMinDistance => Config.SafeFloat(Config.Instance.HitSoundMinDistance, 0f, 100f, 1f);
        private static float HitSoundMaxDistance => Config.SafeFloat(Config.Instance.HitSoundMaxDistance, 0f, 100f, 12f);

        // --- Internal: clearance, cleanup and resource limits ---
        internal const float ClearTime = 0.22f; // Target time to exit the initial lane envelope. Smaller values can force launches faster than InitialBounceSpeed.
        private static float Lifetime => Config.SafeFloat(Config.Instance.Lifetime, 0.46f, 100f, 2.4f);
        private const int MaxBalloons = 64; // Maximum visible copies; oldest is removed when full. Must be at least 1.
        private const int HitSoundVoices = 16; // Pool of stationary audio emitters; overlapping hits reuse voices in order. Increase if sounds are cut off during dense patterns.

        private static BalloonMode _instance;
        private readonly List<Balloon> _balloons = new List<Balloon>();
        private readonly HashSet<NoteData> _replacedNotes = new HashSet<NoteData>();
        private readonly List<AudioClip> _hitClips = new List<AudioClip>();
        private readonly System.Random _soundRandom = new System.Random();
        private readonly List<AudioSource> _hitAudio = new List<AudioSource>();
        private int _nextVoice;
        private int _lastSoundIndex = -1;
        private bool _loggedSoundFailure;
        private int _replacementCount;
        private static int _debrisLogCount;
        private AudioTimeSyncController _clock;
        private PlayerTransforms _player;
        private NoteCutParticlesEffect _floorBurstParticles;
        private ColorManager _colorManager;
        private bool _loggedFloorSparkFailure;
        private float _lastSongTime;
        private bool _loggedFailure;
        private int _spawnCount;
        private static int _cutLogCount;
        private static bool _loggedHookFailure;

        internal static void ReportPatchStatus()
        {
            Plugin.Log.Info($"[BalloonMode] Floor burst v15. EnablePlugin={Config.Instance.EnablePlugin}, floorBurst={FloorBurstEnabled}, floorBounce={FloorBounceEnabled}, downwardDriftWhenFloorOff={DownwardDriftWhenFloorBounceOff}, driftFloorHalfWidth={DownwardDriftFloorHalfWidth}, normalHitVolume={NormalHitSoundVolume}, spatialBlend={HitSoundSpatialBlend}, sounds={HitSoundFolder}");
            foreach (var method in new[]
            {
                AccessTools.Method(typeof(GameNoteController), "HandleCut"),
                AccessTools.Method(typeof(BurstSliderGameNoteController), "HandleCut"),
                AccessTools.Method(typeof(NoteController), "SendNoteWasCutEvent"),
                AccessTools.Method(typeof(NoteCutCoreEffectsSpawner), "SpawnNoteCutEffect"),
                AccessTools.Method(typeof(NoteDebrisSpawner), "SpawnDebris"),
                AccessTools.Method(typeof(NoteCutSoundEffect), "Init"),
                AccessTools.Method(typeof(NoteCutSoundEffect), "NoteWasCut"),
                AccessTools.Method(typeof(NoteCutSoundEffect), "OnLateUpdate")
            })
            {
                var patches = method == null ? null : Harmony.GetPatchInfo(method);
                bool installed = patches != null && patches.Owners.Contains("com.procedure1.BalloonMode");
                Plugin.Log.Info($"[BalloonMode] Patch {method?.DeclaringType?.Name}.{method?.Name}: {(installed ? "installed" : "MISSING")}");
            }
        }

        // These scopes surround synchronous game callbacks. Finalizers restore them
        // even if another mod throws, and nested cuts cannot leak suppression.
        [ThreadStatic] private static NoteController _contactNote;
        [ThreadStatic] private static Vector3 _contactPoint;
        [ThreadStatic] private static bool _suppressDebris;

        private sealed class Balloon
        {
            internal Transform Transform;
            internal Vector3 Origin, Direction, SpinAxis, SideStep, FloorBurstOrigin;
            internal Quaternion Rotation;
            internal float Speed, Age, SquashStrength, LiftDelay, HeliumScale, DriftMultiplier;
            internal float FloorContactAge, FloorUpSpeed, SideStepDuration;
            internal float FloorBurstAge;
            internal ColorType ColorType;
            internal bool Bursting, FloorBurstSparksPlayed;
            internal bool LoggedMotion;
        }

        private static bool IsEnabled => Config.Instance != null &&
            Config.Instance.EnablePlugin;

        private static bool TrySpawn(NoteController note, in NoteCutInfo cut)
        {
            if (!IsEnabled || (!(note is GameNoteController) && !(note is BurstSliderGameNoteController)) ||
                note.noteData.colorType == ColorType.None)
                return false;

            EnsureInstance(note.gameObject.scene);
            // Queue audio at the accepted hit before doing any mesh-copy work.
            _instance.PlayHitSound(_contactNote == note ? _contactPoint : cut.cutPoint);
            return _instance.Spawn(note, cut);
        }

        private static void EnsureInstance(Scene scene, AudioTimeSyncController clock = null)
        {
            if (_instance == null)
            {
                var manager = new GameObject("BalloonMode BalloonMode");
                SceneManager.MoveGameObjectToScene(manager, scene);
                _instance = manager.AddComponent<BalloonMode>();
                _instance._clock = clock != null ? clock : UnityEngine.Object.FindAnyObjectByType<AudioTimeSyncController>();
                _instance._player = UnityEngine.Object.FindAnyObjectByType<PlayerTransforms>();
                _instance._lastSongTime = _instance._clock != null ? _instance._clock.songTime : 0f;
                for (int i = 0; i < HitSoundVoices; i++)
                {
                    var emitter = new GameObject($"Balloon impact audio {i}");
                    emitter.transform.SetParent(manager.transform, false);
                    var source = emitter.AddComponent<AudioSource>();
                    source.playOnAwake = false;
                    source.spatialBlend = Mathf.Clamp01(HitSoundSpatialBlend);
                    source.spatialize = true;
                    source.dopplerLevel = 0f;
                    source.minDistance = HitSoundMinDistance;
                    source.maxDistance = HitSoundMaxDistance;
                    source.rolloffMode = AudioRolloffMode.Linear;
                    source.priority = 32;
                    _instance._hitAudio.Add(source);
                }
                AudioSettings.GetDSPBufferSize(out int bufferSize, out int bufferCount);
                Plugin.Log.Info($"[BalloonMode] Audio: {bufferSize} samples x {bufferCount} buffers, output={AudioSettings.outputSampleRate} Hz, spatialBlend={HitSoundSpatialBlend}");
                _instance.StartCoroutine(_instance.LoadHitSounds());
            }
        }

        private IEnumerator LoadHitSounds()
        {
            // Decode once during the song lead-in, never synchronously on a saber hit.
            for (int number = 1; number <= HitSoundVariationCount; number++)
            {
                string path = Path.Combine(HitSoundFolder, $"Balloon_Punch_{number:00}.mp3");
                if (!File.Exists(path))
                {
                    Plugin.Log.Warn($"[BalloonMode] Missing hit sound: {path}");
                    continue;
                }
                using (var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.MPEG))
                {
                    var handler = (DownloadHandlerAudioClip)request.downloadHandler;
                    handler.compressed = false;
                    handler.streamAudio = false;
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        Plugin.Log.Warn($"[BalloonMode] Could not load {path}: {request.error}");
                        continue;
                    }
                    var clip = DownloadHandlerAudioClip.GetContent(request);
                    if (clip != null)
                    {
                        clip.name = Path.GetFileNameWithoutExtension(path);
                        // All decoding/downmixing happens during preload, not at impact.
                        // Mono gives a single position even when the original MP3 is stereo.
                        var samples = new float[clip.samples * clip.channels];
                        if (clip.GetData(samples, 0))
                        {
                            var mono = DownmixMono(samples, clip.channels);
                            var ready = AudioClip.Create(clip.name, mono.Length, 1, clip.frequency, false);
                            if (ready.SetData(mono, 0))
                            {
                                _hitClips.Add(ready);
                                Destroy(clip);
                            }
                            else
                            {
                                Destroy(ready);
                                _hitClips.Add(clip);
                                Plugin.Log.Warn($"[BalloonMode] PCM upload failed for {clip.name}; using decoded original.");
                            }
                        }
                        else
                        {
                            _hitClips.Add(clip);
                            Plugin.Log.Warn($"[BalloonMode] Could not read PCM from {clip.name}; using decoded original.");
                        }
                    }
                }
            }
            Plugin.Log.Info($"[BalloonMode] Loaded {_hitClips.Count}/{HitSoundVariationCount} punch sounds from {HitSoundFolder}");
        }

        private void PlayHitSound(Vector3 contactPoint)
        {
            if (_hitAudio.Count == 0 || _hitClips.Count == 0) return;
            int count = _hitClips.Count;
            int index = _soundRandom.Next(count > 1 && _lastSoundIndex >= 0 ? count - 1 : count);
            if (count > 1 && _lastSoundIndex >= 0 && index >= _lastSoundIndex) index++;
            _lastSoundIndex = index;
            try
            {
                int voice = _nextVoice;
                for (int offset = 0; offset < _hitAudio.Count; offset++)
                {
                    int candidate = (_nextVoice + offset) % _hitAudio.Count;
                    if (!_hitAudio[candidate].isPlaying) { voice = candidate; break; }
                }
                var source = _hitAudio[voice];
                _nextVoice = (voice + 1) % _hitAudio.Count;
                source.Stop(); // Reuse the oldest voice only if all voices are busy.
                source.transform.position = contactPoint; // Stay at impact; do not follow the balloon.
                source.clip = _hitClips[index];
                source.volume = Mathf.Clamp01(HitSoundVolume);
                source.Play();
            }
            catch (Exception ex)
            {
                // An optional sound must not undo a successfully created balloon.
                if (!_loggedSoundFailure)
                {
                    Plugin.Log.Warn($"[BalloonMode] Could not play hit sound: {ex}");
                    _loggedSoundFailure = true;
                }
            }
        }

        private bool Spawn(NoteController note, in NoteCutInfo cut)
        {
            GameObject visual = null;
            try
            {
                Vector3 center = note.noteTransform.position;
                Vector3 contact = _contactNote == note ? _contactPoint : cut.cutPoint;
                Vector3 forward = note.worldRotation * Vector3.forward;
                Vector3 direction = BounceDirection(center, contact, cut.saberDir, forward);

                // A conservative lane envelope relative to the player's floor position.
                // Rotate it with the map rather than the headset (also works for 360).
                Vector3 floor = _player != null ? _player.headWorldPos - Vector3.up * 1.7f : Vector3.zero;
                Vector3 localCenter = note.inverseWorldRotation * (center - floor);
                Vector3 localDirection = note.inverseWorldRotation * direction;
                Vector3 localSwing = note.inverseWorldRotation * cut.saberDir;
                float routeSide;
                localDirection = DownwardRouteDirection(localCenter.x, localDirection,
                    localSwing, cut.saberType == SaberType.SaberA ? -1f : 1f,
                    DownwardAvoidPlayerArea, out routeSide);
                // Swing correction above is physical hit response. Lane steering is
                // optional and only applied in Floor Bounce mode. Penetrate and
                // Burst always retain their natural paths, including helium returns.
                if (!ShouldAvoidPlayerArea(DownwardAvoidPlayerArea, MapSettings.FloorMode)) routeSide = 0f;
                direction = note.worldRotation * localDirection;
                float distance = ExitDistance(localCenter, localDirection);
                float speed = Mathf.Max(InitialBounceSpeed * Mathf.Clamp(cut.saberSpeed / 8f, 0.65f, 1.35f),
                    RequiredSpeed(distance));
                float liftDelay = direction.y < 0f ? DownwardLiftDelay : 0f;
                bool floorActive = FloorBurstEnabled || FloorBounceEnabled;
                float heliumScale = HeliumScaleForHit(localCenter.x, center.y, localDirection,
                    floorActive, DownwardDriftWhenFloorBounceOff);
                float floorContact = floorActive
                    ? FindFloorContactAge(center.y, direction, speed, liftDelay, Lifetime)
                    : float.PositiveInfinity;
                // Finish the side escape BEFORE contact instead of waiting on the
                // floor. The vertical rebound now begins at the instant of impact.
                float floorUpSpeed = float.IsInfinity(floorContact) ? 0f
                    : Mathf.Max(0f, -VerticalVelocity(direction, speed, floorContact, liftDelay))
                        * Mathf.Clamp01(FloorBurstEnabled ? FloorBurstReboundStrength : FloorBounceStrength);
                float returnAge = (FloorBurstEnabled && !float.IsInfinity(floorContact)) || heliumScale == 0f || routeSide == 0f ? float.PositiveInfinity
                    : FindReturnToHitHeightAge(center.y, direction, speed, liftDelay, floorContact, floorUpSpeed, Lifetime);
                float upwardTurnAge = Mathf.Min(floorContact, FindUpwardTurnAge(direction, speed, liftDelay, Lifetime));
                // When enabled, avoidance clears the wider boundary BEFORE rising.
                // With avoidance off or any other floor mode, routeSide is zero.
                float avoidanceAge = DownwardAvoidPlayerArea && !float.IsInfinity(returnAge) ? upwardTurnAge : returnAge;
                float sideStep = CenterAvoidanceStep(localCenter.x, localDirection.x, speed, routeSide,
                    DownwardAvoidPlayerArea, avoidanceAge);
                float sideStepDuration = SideStepDurationForFloor(upwardTurnAge);

                float squashStrength = Mathf.Max(0f, SquishStrength) * Mathf.Lerp(0.8f, 1f, Mathf.Clamp01(cut.saberSpeed / 12f));
                visual = CopyVisuals(note, center);
                if (visual == null)
                {
                    if (!_loggedFailure)
                    {
                        Plugin.Log.Warn($"[BalloonMode] No visible mesh to copy: type={note.GetType().Name}, active={note.gameObject.activeInHierarchy}, renderersIncludingInactive={note.GetComponentsInChildren<Renderer>(true).Length}, noteTransform={note.noteTransform.name}. Keeping normal debris.");
                        _loggedFailure = true;
                    }
                    return false; // Leave the normal debris intact if we cannot copy the mesh.
                }

                while (_balloons.Count >= MaxBalloons)
                    RemoveAt(0);

                Vector3 spin = Vector3.Cross(contact - center, cut.saberDir);
                visual.transform.localScale = ImpactSquash(squashStrength, 0f);
                _balloons.Add(new Balloon
                {
                    Transform = visual.transform,
                    Origin = center,
                    Rotation = visual.transform.rotation,
                    Direction = direction,
                    SpinAxis = spin.sqrMagnitude > 0.0001f ? spin.normalized : Vector3.up,
                    Speed = speed,
                    SideStep = note.worldRotation * (Vector3.right * sideStep),
                    LiftDelay = liftDelay,
                    HeliumScale = heliumScale,
                    DriftMultiplier = PenetrationDriftMultiplier(MapSettings.FloorMode, direction.y, heliumScale),
                    FloorContactAge = floorContact,
                    SideStepDuration = sideStepDuration,
                    FloorUpSpeed = floorUpSpeed,
                    ColorType = note.noteData.colorType,
                    SquashStrength = squashStrength
                });
                _replacedNotes.Add(note.noteData);
                if (++_spawnCount <= 3)
                    Plugin.Log.Info($"[BalloonMode] Spawned #{_spawnCount}: meshes={visual.transform.childCount}, contactCaptured={_contactNote == note}, position={center}, direction={direction}, localSwing={localSwing}, routeSide={routeSide}, speed={speed:F2}, scene={gameObject.scene.name}, clock={_clock != null}");
                return true;
            }
            catch (Exception ex)
            {
                if (visual != null) Destroy(visual);
                if (!_loggedFailure)
                {
                    Plugin.Log.Warn($"[BalloonMode] Could not copy a note; using normal debris. {ex}");
                    _loggedFailure = true;
                }
                return false;
            }
        }

        internal static Vector3 BounceDirection(Vector3 center, Vector3 contact, Vector3 swing, Vector3 forward)
        {
            // Contact determines the sideways/vertical response. Add depth away from
            // the player so the bounce travels into view, toward the incoming notes.
            // Map forward (not headset gaze) keeps this consistent through 360 turns.
            Vector3 away = Vector3.ProjectOnPlane(center - contact, forward);
            Vector3 sweep = Vector3.ProjectOnPlane(swing, forward);
            if (away.sqrMagnitude < 0.0001f)
                away = sweep;
            if (away.sqrMagnitude < 0.0001f)
                away = Vector3.Cross(Vector3.up, forward);
            Vector3 lateral = (away.normalized * 0.8f + sweep.normalized * 0.2f).normalized;
            return (lateral + forward.normalized * Mathf.Max(0f, ForwardMotion)).normalized;
        }

        internal static float ExitDistance(Vector3 position, Vector3 direction)
        {
            // Envelope includes a margin for the note mesh. The entire copy must clear it.
            const float halfWidth = 2.1f;
            const float bottom = -0.4f;
            const float top = 3.6f;
            float enter = 0f;
            float exit = float.PositiveInfinity;
            // Ray/rectangle intersection also handles an outside note bouncing INTO
            // the lanes: it must travel through to the far edge before slowing down.
            for (int axis = 0; axis < 2; axis++)
            {
                float origin = axis == 0 ? position.x : position.y;
                float velocity = axis == 0 ? direction.x : direction.y;
                float min = axis == 0 ? -halfWidth : bottom;
                float max = axis == 0 ? halfWidth : top;
                if (Mathf.Abs(velocity) < 0.0001f)
                {
                    if (origin < min || origin > max) return 0f;
                    continue;
                }
                float first = (min - origin) / velocity;
                float second = (max - origin) / velocity;
                enter = Mathf.Max(enter, Mathf.Min(first, second));
                exit = Mathf.Min(exit, Mathf.Max(first, second));
                if (enter > exit) return 0f;
            }
            return float.IsInfinity(exit) ? 0f : Mathf.Max(0f, exit) + 0.15f;
        }

        internal static float RequiredSpeed(float distance) => DampingStrength <= 0.0001f
            ? Mathf.Max(0f, distance) / ClearTime
            : FinalDriftSpeed + Mathf.Max(0f, distance - FinalDriftSpeed * ClearTime) * DampingStrength / (1f - Mathf.Exp(-DampingStrength * ClearTime));

        internal static bool ShouldAvoidPlayerArea(bool enabled, FloorBehavior mode) =>
            enabled && mode == FloorBehavior.FloorBounce;

        internal static float PenetrationDriftMultiplier(FloorBehavior mode, float directionY, float heliumScale) =>
            mode == FloorBehavior.FloorPenetrate && directionY < 0f && heliumScale == 0f
                ? DownwardPenetrationDriftMultiplier : 1f;

        internal static float Travel(float speed, float age, float driftMultiplier = 1f) => DampingStrength <= 0.0001f
            ? speed * age
            : FinalDriftSpeed * driftMultiplier * age + (speed - FinalDriftSpeed * driftMultiplier) * (1f - Mathf.Exp(-DampingStrength * age)) / DampingStrength;

        internal static Vector3 DownwardRouteDirection(float startX, Vector3 direction, Vector3 swing,
            float fallbackSide, bool wide, out float side)
        {
            side = 0f;
            if (swing.y >= -0.0001f) return direction;

            // Correct the physical launch BEFORE route eligibility. Otherwise a
            // diagonal down-right hit can retain a leftward contact-point impulse
            // simply because its natural return path needs no sidestep.
            bool deliberateSide = Mathf.Abs(swing.x) > -swing.y * DownwardSwingSideThreshold;
            float planarMagnitude = Mathf.Sqrt(direction.x * direction.x + direction.y * direction.y);
            if (deliberateSide)
            {
                Vector3 planarSwing = new Vector3(swing.x, swing.y, 0f).normalized;
                direction.x = planarSwing.x * planarMagnitude;
                direction.y = planarSwing.y * planarMagnitude;
            }
            // A nearly straight-down hit keeps its natural sideways component.
            // Side selection below is only a candidate; the predicted return path
            // decides whether it needs any extra movement at all.

            // Respect an intentional sideways swing; for straight-down hits choose
            // the nearest side, with saber hand breaking a dead-center tie.
            side = deliberateSide ? Mathf.Sign(swing.x)
                : Mathf.Abs(startX) > 0.05f ? Mathf.Sign(startX) : Mathf.Sign(fallbackSide);
            if (side == 0f) side = 1f;
            return direction;
        }

        internal static float CenterAvoidanceStep(float startX, float directionX, float speed, float side, bool wide, float returnAge)
        {
            if (side == 0f || float.IsInfinity(returnAge)) return 0f;
            float naturalX = startX + directionX * Travel(speed, returnAge);
            float boundary = wide ? DownwardOutsideDistance : DownwardCenterHalfWidth;
            if (Mathf.Abs(naturalX) >= boundary) return 0f;
            return DownwardSideStep(startX, directionX, speed, side, wide, returnAge);
        }

        internal static float FindUpwardTurnAge(Vector3 direction, float speed, float liftDelay, float lifetime)
        {
            for (float age = 0f; age <= lifetime; age += 0.01f)
                if (VerticalVelocity(direction, speed, age, liftDelay) >= 0f) return Mathf.Max(0.0001f, age - 0.01f);
            return float.PositiveInfinity;
        }

        internal static float FindReturnToHitHeightAge(float startY, Vector3 direction, float speed,
            float liftDelay, float floorContact, float floorUpSpeed, float lifetime)
        {
            // Predict the first upward crossing of the original hit height. This
            // accounts for both helium-only arcs and an immediate floor rebound.
            bool below = false;
            float previous = 0f;
            for (float age = 0.01f; previous < lifetime; age += 0.01f)
            {
                float next = Mathf.Min(age, lifetime);
                float y = next >= floorContact ? FloorReboundHeight(floorUpSpeed, next, floorContact)
                    : startY + MotionOffset(direction, speed, next, liftDelay).y;
                if (y < startY) below = true;
                else if (below)
                {
                    float low = previous, high = next;
                    for (int i = 0; i < 16; i++)
                    {
                        float middle = (low + high) * 0.5f;
                        float middleY = middle >= floorContact ? FloorReboundHeight(floorUpSpeed, middle, floorContact)
                            : startY + MotionOffset(direction, speed, middle, liftDelay).y;
                        if (middleY < startY) low = middle; else high = middle;
                    }
                    return high;
                }
                previous = next;
            }
            return float.PositiveInfinity;
        }

        internal static float HeliumScaleForHit(float startX, float startY, Vector3 direction, bool floorBounce, bool driftDown)
        {
            if (floorBounce || !driftDown || direction.y >= 0f) return 1f;

            // Project the uncurved trajectory to the same surface used by floor
            // bounce. Drag changes how long it takes, not where this ray crosses.
            // Map-local X keeps the boundary aligned with rotated play spaces.
            float height = Mathf.Max(0f, startY - FloorHeight - Mathf.Max(0f, FloorClearance));
            float floorX = startX + direction.x * (height / -direction.y);
            return Mathf.Abs(floorX) > Mathf.Max(0f, DownwardDriftFloorHalfWidth) ? 1f : 0f;
        }

        internal static float DownwardSideStep(float startX, float directionX, float speed, float side, bool wide, float duration = -1f)
        {
            if (side == 0f) return 0f;
            float target = wide ? DownwardOutsideDistance : DownwardOuterLaneDistance;
            float naturalX = startX + directionX * Travel(speed, Mathf.Max(0.0001f, duration < 0f ? DownwardSideStepTime : duration));
            return side * Mathf.Max(0f, target - side * naturalX);
        }

        internal static float SideStepDurationForFloor(float contactAge) =>
            Mathf.Max(0.0001f, Mathf.Min(DownwardSideStepTime, contactAge));

        internal static float SideStepProgress(float age, float duration = -1f) =>
            Mathf.SmoothStep(0f, 1f, age / Mathf.Max(0.0001f, duration < 0f ? DownwardSideStepTime : duration));

        internal static Vector3 MotionOffset(Vector3 direction, float speed, float age, float liftDelay = -1f, float heliumScale = 1f, float driftMultiplier = 1f)
        {
            // Lift starts with zero velocity. Downward cuts first leave the lanes,
            // then rise back through note height farther in front of the player.
            // A zero scale leaves only drag along the original hit trajectory.
            float delay = liftDelay >= 0f ? liftDelay : direction.y < 0f ? DownwardLiftDelay : 0f;
            float liftAge = Mathf.Max(0f, age - delay);
            float riseTime = Mathf.Max(0.01f, HeliumRiseTime);
            float lift = Mathf.Max(0f, HeliumStrength) * (liftAge - riseTime * (1f - Mathf.Exp(-liftAge / riseTime)));
            return direction * Travel(speed, age, driftMultiplier) + Vector3.up * (lift * heliumScale);
        }

        internal static float VerticalVelocity(Vector3 direction, float speed, float age, float liftDelay)
        {
            float drift = DampingStrength <= 0.0001f ? speed
                : FinalDriftSpeed + (speed - FinalDriftSpeed) * Mathf.Exp(-DampingStrength * age);
            float delay = liftDelay >= 0f ? liftDelay : direction.y < 0f ? DownwardLiftDelay : 0f;
            float liftAge = Mathf.Max(0f, age - delay);
            return direction.y * drift + Mathf.Max(0f, HeliumStrength)
                * (1f - Mathf.Exp(-liftAge / Mathf.Max(0.01f, HeliumRiseTime)));
        }

        internal static float FindFloorContactAge(float startY, Vector3 direction, float speed, float liftDelay, float lifetime)
        {
            float surface = FloorHeight + Mathf.Max(0f, FloorClearance);
            if (startY <= surface) return 0f;
            if (direction.y >= 0f) return float.PositiveInfinity;
            // Solve once per hit instead of relying on frame-by-frame collision
            // checks. A dropped frame cannot tunnel straight through the floor.
            float previous = 0f;
            for (float time = 0.01f; previous < lifetime; time += 0.01f)
            {
                float next = Mathf.Min(time, lifetime);
                if (startY + MotionOffset(direction, speed, next, liftDelay).y <= surface)
                {
                    float low = previous;
                    float high = next;
                    for (int i = 0; i < 16; i++)
                    {
                        float middle = (low + high) * 0.5f;
                        if (startY + MotionOffset(direction, speed, middle, liftDelay).y > surface) low = middle;
                        else high = middle;
                    }
                    return high;
                }
                previous = next;
            }
            return float.PositiveInfinity;
        }

        internal static float FloorReboundHeight(float upSpeed, float age, float launchAge) =>
            FloorHeight + Mathf.Max(0f, FloorClearance)
            + MotionOffset(Vector3.up, upSpeed, Mathf.Max(0f, age - launchAge), 0f).y;

        internal static Vector3 ImpactSquash(float strength, float age)
        {
            float duration = Mathf.Max(0.01f, SquishDuration);
            if (age >= duration) return Vector3.one;
            float rise = Mathf.Clamp(SquishRiseTime, 0.001f, duration);
            float pulse = age < rise
                ? Mathf.SmoothStep(0f, 1f, age / rise)
                : 1f - Mathf.SmoothStep(0f, 1f, (age - rise) / Mathf.Max(0.001f, duration - rise));
            return Vector3.one * (1f + Mathf.Max(0f, strength) * pulse);
        }

        internal static Vector3 FloorBurstScale(float age, float strength = -1f, float duration = -1f)
        {
            duration = Mathf.Max(0.01f, duration < 0f ? FloorBurstDuration : duration);
            strength = Mathf.Max(0f, strength < 0f ? FloorBurstSquishStrength : strength);
            float flattenTime = FloorBurstCompressionTime(duration);
            // Floor deformation is independent of the saber-hit expansion. Keep
            // vertical scale positive even with an exaggerated tuning value.
            Vector3 flattened = new Vector3(1f + strength / 3f, Mathf.Max(0.1f, 1f - strength), 1f + strength / 3f);
            if (age < flattenTime)
                return Vector3.Lerp(Vector3.one, flattened, Mathf.SmoothStep(0f, 1f, age / flattenTime));
            // Recover immediately during recoil, even for very short pops. Avoid
            // spending the lifetime as a flattened shape stuck against the floor.
            float recovery = Mathf.SmoothStep(0f, 1f, (age - flattenTime) / Mathf.Min(0.018f, (duration - flattenTime) * 0.4f));
            float shrinkStart = duration - Mathf.Min(0.02f, duration * 0.2f);
            float shrink = Mathf.Clamp01(1f - Mathf.SmoothStep(0f, 1f, (age - shrinkStart) / (duration - shrinkStart)));
            return Vector3.Lerp(flattened, Vector3.one, recovery) * shrink;
        }

        internal static float FloorBurstCompressionTime(float duration = -1f) =>
            Mathf.Min(0.012f, Mathf.Max(0.01f, duration < 0f ? FloorBurstDuration : duration) * 0.2f);

        internal static Vector3 FloorBurstMotion(Vector3 direction, float speed, float contactAge,
            float upSpeed, float age)
        {
            age = Mathf.Max(0f, age);
            // Continue tangential motion with its existing drag instead of resetting
            // sideways/forward velocity or holding still during compression.
            Vector3 offset = direction * (Travel(speed, contactAge + age) - Travel(speed, contactAge));
            // The pop uses a smaller restitution, with the same air resistance and
            // helium as normal bounce. Duration controls removal, never movement.
            offset.y = MotionOffset(Vector3.up, upSpeed, age, 0f).y;
            return offset;
        }

        internal static float[] DownmixMono(float[] samples, int channels)
        {
            if (channels <= 0 || samples.Length % channels != 0)
                throw new ArgumentException("Invalid interleaved audio samples.");
            if (channels == 1) return samples;
            var mono = new float[samples.Length / channels];
            for (int frame = 0; frame < mono.Length; frame++)
            {
                float total = 0f;
                for (int channel = 0; channel < channels; channel++) total += samples[frame * channels + channel];
                mono[frame] = total / channels;
            }
            return mono;
        }

        private GameObject CopyVisuals(NoteController note, Vector3 center)
        {
            var root = new GameObject("Note balloon");
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(center, note.noteTransform.rotation);
            int count = 0;
            try
            {
                // Copy renderers only. Cloning a note GameObject would also clone its
                // gameplay scripts, scoring callbacks, colliders, and pool membership.
                foreach (var source in note.GetComponentsInChildren<MeshRenderer>(false))
                {
                    var filter = source.GetComponent<MeshFilter>();
                    if (!source.enabled || filter == null || filter.sharedMesh == null) continue;
                    var child = new GameObject(source.name);
                    child.layer = source.gameObject.layer;
                    child.transform.SetParent(root.transform, false);
                    child.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                    child.transform.localScale = source.transform.lossyScale;
                    child.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                    var renderer = child.AddComponent<MeshRenderer>();
                    renderer.sharedMaterials = source.sharedMaterials;
                    renderer.renderingLayerMask = source.renderingLayerMask;
                    renderer.shadowCastingMode = source.shadowCastingMode;
                    renderer.receiveShadows = source.receiveShadows;
                    var properties = new MaterialPropertyBlock();
                    source.GetPropertyBlock(properties);
                    renderer.SetPropertyBlock(properties);
                    for (int i = 0; i < source.sharedMaterials.Length; i++)
                    {
                        properties.Clear();
                        source.GetPropertyBlock(properties, i);
                        if (!properties.isEmpty) renderer.SetPropertyBlock(properties, i);
                    }
                    count++;
                    if (_spawnCount == 0)
                        Plugin.Log.Info($"[BalloonMode] Mesh {source.name}: layer={source.gameObject.layer}, scale={child.transform.lossyScale}, bounds={renderer.bounds.size}, shader={source.sharedMaterial?.shader?.name}");
                }
                if (count > 0) return root;
            }
            catch
            {
                Destroy(root);
                throw;
            }
            Destroy(root);
            return null;
        }

        private void BeginFloorBurst(Balloon balloon)
        {
            float contactAge = balloon.FloorContactAge;
            Vector3 position = balloon.Origin + MotionOffset(balloon.Direction, balloon.Speed, contactAge, balloon.LiftDelay, balloon.HeliumScale)
                + balloon.SideStep * SideStepProgress(contactAge, balloon.SideStepDuration);
            position.y = FloorHeight + Mathf.Max(0f, FloorClearance);
            var visual = balloon.Transform;
            visual.position = position;
            float spin = 25f * (1f - Mathf.Exp(-4f * contactAge)) + 8f * contactAge;
            visual.rotation = Quaternion.AngleAxis(spin, balloon.SpinAxis) * balloon.Rotation;
            // Do not multiply the floor squash by a still-active saber size burst.
            visual.localScale = Vector3.one;

            // Anchor the lowest visible point to the floor. A world-aligned parent
            // squashes vertically even if the note is rotated or spinning.
            float lowest = float.PositiveInfinity;
            foreach (var renderer in visual.GetComponentsInChildren<Renderer>())
                if (renderer.enabled) lowest = Mathf.Min(lowest, renderer.bounds.min.y);
            if (!float.IsInfinity(lowest)) visual.position += Vector3.up * (FloorHeight - lowest);
            var burstRoot = new GameObject("Balloon floor burst").transform;
            burstRoot.SetParent(transform, false);
            position.y = FloorHeight;
            burstRoot.position = position;
            balloon.FloorBurstOrigin = position;
            visual.SetParent(burstRoot, true);
            balloon.Transform = burstRoot;
            balloon.Bursting = true;
            // Catch up to the actual contact time; restarting at zero introduced
            // an extra stationary frame that was particularly obvious in slow motion.
            balloon.FloorBurstAge = Mathf.Max(0f, balloon.Age - contactAge);
        }

        private void PlayFloorBurstSparks(Vector3 position, ColorType colorType)
        {
            if (_floorBurstParticles == null || _loggedFloorSparkFailure) return;
            try
            {
                Color color = _colorManager != null ? _colorManager.ColorForType(colorType) : Color.white;
                color.a = 0.5f;
                // Reuse only the game's cut particles: no debris, haptics or scoring.
                // Orient the cut plane along the floor; a short sparkle lifetime and
                // small explosion count keep this a compact pop near the contact.
                _floorBurstParticles.SpawnParticles(position + Vector3.up * 0.08f, Vector3.up,
                    Vector3.forward, 2f, Vector3.zero, color, 12, 2, 0.35f);
            }
            catch (Exception ex)
            {
                _loggedFloorSparkFailure = true;
                Plugin.Log.Warn($"[BalloonMode] Floor sparks unavailable; keeping squash/pop animation. {ex}");
            }
        }

        private void Update()
        {
            if (!IsEnabled)
            {
                foreach (var source in _hitAudio) if (source != null) source.Stop();
                for (int i = _balloons.Count - 1; i >= 0; i--) RemoveAt(i);
                if (_clock != null) _lastSongTime = _clock.songTime;
                return;
            }

            // Song time freezes on pause and follows practice speed. Analytic movement
            // makes damping independent of frame rate and avoids a resume-time jump.
            float delta = Time.deltaTime;
            if (_clock != null)
            {
                float now = _clock.songTime;
                delta = Mathf.Max(0f, now - _lastSongTime);
                if (now < _lastSongTime)
                    for (int i = _balloons.Count - 1; i >= 0; i--) RemoveAt(i);
                _lastSongTime = now;
            }
            for (int i = _balloons.Count - 1; i >= 0; i--)
            {
                var balloon = _balloons[i];
                balloon.Age += delta;
                if (balloon.Transform == null)
                {
                    RemoveAt(i);
                    continue;
                }
                if (balloon.Bursting)
                    balloon.FloorBurstAge += delta;
                else if (FloorBurstEnabled && balloon.Age >= balloon.FloorContactAge)
                    BeginFloorBurst(balloon);
                if (balloon.Bursting)
                {
                    float sparkAge = FloorBurstCompressionTime();
                    if (!balloon.FloorBurstSparksPlayed && balloon.FloorBurstAge >= sparkAge)
                    {
                        balloon.FloorBurstSparksPlayed = true;
                        Vector3 sparkPosition = balloon.FloorBurstOrigin + FloorBurstMotion(balloon.Direction,
                            balloon.Speed, balloon.FloorContactAge, balloon.FloorUpSpeed, sparkAge);
                        PlayFloorBurstSparks(sparkPosition, balloon.ColorType);
                    }
                    if (balloon.FloorBurstAge >= Mathf.Max(0.01f, FloorBurstDuration)) RemoveAt(i);
                    else
                    {
                        balloon.Transform.localScale = FloorBurstScale(balloon.FloorBurstAge);
                        balloon.Transform.position = balloon.FloorBurstOrigin + FloorBurstMotion(balloon.Direction,
                            balloon.Speed, balloon.FloorContactAge, balloon.FloorUpSpeed, balloon.FloorBurstAge);
                    }
                    continue; // Burst animation owns the rebound and removal after floor contact.
                }
                if (balloon.Age >= Lifetime)
                {
                    RemoveAt(i);
                    continue;
                }
                Vector3 position = balloon.Origin + MotionOffset(balloon.Direction, balloon.Speed, balloon.Age, balloon.LiftDelay, balloon.HeliumScale, balloon.DriftMultiplier)
                    + balloon.SideStep * SideStepProgress(balloon.Age, balloon.SideStepDuration);
                if (balloon.Age >= balloon.FloorContactAge)
                    position.y = FloorReboundHeight(balloon.FloorUpSpeed, balloon.Age, balloon.FloorContactAge);
                balloon.Transform.position = position;
                float spin = 25f * (1f - Mathf.Exp(-4f * balloon.Age)) + 8f * balloon.Age;
                balloon.Transform.rotation = Quaternion.AngleAxis(spin, balloon.SpinAxis) * balloon.Rotation;
                // Shrink away without changing shared note materials or shader state.
                float shrink = 1f - Mathf.SmoothStep(0f, 1f, (balloon.Age - (Lifetime - 0.45f)) / 0.45f);
                balloon.Transform.localScale = ImpactSquash(balloon.SquashStrength, balloon.Age) * shrink;
                if (!balloon.LoggedMotion && balloon.Age >= 0.08f && _spawnCount <= 3)
                {
                    balloon.LoggedMotion = true;
                    Plugin.Log.Info($"[BalloonMode] Motion: age={balloon.Age:F3}, delta={delta:F3}, position={balloon.Transform.position}, scale={balloon.Transform.localScale}, active={balloon.Transform.gameObject.activeInHierarchy}");
                }
            }
        }

        private void RemoveAt(int index)
        {
            if (_balloons[index].Transform != null)
            {
                _balloons[index].Transform.gameObject.SetActive(false);
                Destroy(_balloons[index].Transform.gameObject);
            }
            _balloons.RemoveAt(index);
        }

        private void OnDestroy()
        {
            Plugin.Log.Info($"[BalloonMode] Manager destroyed; spawned {_spawnCount} balloons, replaced {_replacementCount} normal cut effects.");
            if (_instance == this) _instance = null;
            _cutLogCount = 0;
            _debrisLogCount = 0;
            _loggedHookFailure = false;
            _balloons.Clear(); // All visual copies are children of this scene-owned object.
            _replacedNotes.Clear();
            StopAllCoroutines(); // Disposes any in-flight local audio request.
            foreach (var source in _hitAudio) if (source != null) source.Stop();
            foreach (var clip in _hitClips) if (clip != null) Destroy(clip);
            _hitClips.Clear();
        }

    }
}

