using IPA;
using IPA.Config.Stores;
using HarmonyLib;
using SiraUtil.Zenject;
using BalloonMode.UI;

namespace BalloonMode
{
    [Plugin(RuntimeOptions.SingleStartInit)]
    public class Plugin
    {
        internal static IPA.Logging.Logger Log { get; private set; }
        private readonly Harmony _harmony = new Harmony("com.procedure1.BalloonMode");

        [Init]
        public void Init(IPA.Logging.Logger logger, Zenjector zenjector)
        {
            Log = logger;
            // Use a stable filename independent of the spaced display name in manifest.json.
            Config.Instance = IPA.Config.Config.GetConfigFor("BalloonMode", new[] { "json" }).Generated<Config>();
            zenjector.Install<MenuInstaller>(Location.Menu);
            zenjector.Install<GameplayInstaller>(Location.GameCore);
        }

        [OnStart]
        public void OnApplicationStart()
        {
            _harmony.PatchAll(typeof(Plugin).Assembly);
            BalloonMode.ReportPatchStatus();
        }

        [OnExit]
        public void OnApplicationQuit() => _harmony.UnpatchSelf();
    }
}

