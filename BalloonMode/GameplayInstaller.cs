using Zenject;

namespace BalloonMode
{
    // Runs for each gameplay scene, including retries and practice. Read the actual
    // selected characteristic, not a menu selection that may be stale or remapped.
    public class GameplayInstaller : Installer
    {
        private GameplayCoreSceneSetupData _sceneSetupData;

        [Inject]
        public void Construct(GameplayCoreSceneSetupData sceneSetupData) => _sceneSetupData = sceneSetupData;

        public override void InstallBindings()
        {
            var characteristic = _sceneSetupData.beatmapKey.beatmapCharacteristic;
            MapSettings.Select(characteristic != null ? characteristic.serializedName : null,
                characteristic != null && characteristic.containsRotationEvents,
                characteristic != null && characteristic.requires360Movement);
            Plugin.Log.Info($"[BalloonMode] Map settings: {(MapSettings.Use360 ? "360/90" : "Standard")}, characteristic={characteristic?.serializedName}, floorMode={MapSettings.FloorMode}, avoidance={MapSettings.AvoidPlayerArea}, clearance={MapSettings.AvoidPlayerAreaDistance:F2}m");
        }
    }

    // Only these three values vary by map type. Audio and other physics tuning stay
    // shared. UI bindings always edit their own config group, never these selectors.
    internal static class MapSettings
    {
        internal static bool Use360 { get; private set; }
        internal static void Select(string name, bool containsRotations, bool requires360) =>
            Use360 = containsRotations || requires360 || name == "360Degree" || name == "90Degree"
                || name == "Generated360Degree" || name == "Generated90Degree";

        internal static FloorBehavior FloorMode => Use360 ? Config.Instance.FloorMode360 : Config.Instance.FloorMode;
        internal static bool AvoidPlayerArea => Use360 ? Config.Instance.AvoidPlayerArea360 : Config.Instance.AvoidPlayerArea;
        internal static float AvoidPlayerAreaDistance => Use360
            ? Config.SafeFloat(Config.Instance.AvoidPlayerAreaDistance360, 0f, 100f, 1.5f)
            : Config.SafeFloat(Config.Instance.AvoidPlayerAreaDistance, 0f, 100f, 0.5f);
    }
}
