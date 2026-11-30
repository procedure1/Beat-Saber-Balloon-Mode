using System;
using BeatSaberMarkupLanguage.GameplaySetup;
using Zenject;

namespace BalloonMode.UI
{
    // Same menu-scene registration pattern as AutoBS, without its other modules.
    public class MenuInstaller : Installer
    {
        public override void InstallBindings() => Container.BindInterfacesAndSelfTo<GameplaySetupTabRegister>().AsSingle();
    }

    public class GameplaySetupTabRegister : IInitializable, IDisposable
    {
        private readonly GameplaySetupView _view = new GameplaySetupView();
        public void Initialize() => GameplaySetup.Instance.AddTab("Balloon Mode", "BalloonMode.UI.GameplaySetupView.bsml", _view);
        public void Dispose() => GameplaySetup.Instance.RemoveTab("Balloon Mode");
    }
}
