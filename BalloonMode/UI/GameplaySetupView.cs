using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using BeatSaberMarkupLanguage.Attributes;

namespace BalloonMode.UI
{
    // A plain BSML binding host: no Unity component or separate settings copy needed.
    public class GameplaySetupView : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        private void Notify([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        [UIValue("EnablePlugin")]
        public bool EnablePlugin
        {
            get => Config.Instance.EnablePlugin;
            set { Config.Instance.EnablePlugin = value; Notify(); Notify(nameof(ControlsEnabled)); }
        }
        [UIValue("ControlsEnabled")]
        public bool ControlsEnabled => EnablePlugin;

        [UIValue("FloorMode")]
        public float FloorMode
        {
            get => Math.Max(0, Math.Min(2, (int)Config.Instance.FloorMode));
            set { Config.Instance.FloorMode = (FloorBehavior)Math.Max(0, Math.Min(2, (int)Math.Round(value))); Notify(); }
        }
        [UIValue("FloorMode360")]
        public float FloorMode360
        {
            get => Math.Max(0, Math.Min(2, (int)Config.Instance.FloorMode360));
            set { Config.Instance.FloorMode360 = (FloorBehavior)Math.Max(0, Math.Min(2, (int)Math.Round(value))); Notify(); }
        }

        [UIAction("FloorModeFormatter")]
        public string FloorModeFormatter(float value) => new[] { "Bounce", "Burst", "Penetrate" }[Math.Max(0, Math.Min(2, (int)Math.Round(value)))];

        [UIValue("HitSoundVolume")]
        public float HitSoundVolume
        {
            get => Config.SafeFloat(Config.Instance.HitSoundVolume, 0, 1, .25f);
            set { Config.Instance.HitSoundVolume = Config.SafeFloat(value, 0, 1, .25f); Notify(); }
        }
        [UIValue("NormalHitSoundVolume")]
        public float NormalHitSoundVolume
        {
            get => Config.SafeFloat(Config.Instance.NormalHitSoundVolume, 0, 1, 1);
            set { Config.Instance.NormalHitSoundVolume = Config.SafeFloat(value, 0, 1, 1); Notify(); }
        }
        [UIAction("VolumeFormatter")]
        public string VolumeFormatter(float value) => $"{value * 100:0}%";

        [UIValue("AvoidPlayerArea")]
        public bool AvoidPlayerArea
        {
            get => Config.Instance.AvoidPlayerArea;
            set { Config.Instance.AvoidPlayerArea = value; Notify(); }
        }

        [UIValue("AvoidPlayerArea360")]
        public bool AvoidPlayerArea360
        {
            get => Config.Instance.AvoidPlayerArea360;
            set { Config.Instance.AvoidPlayerArea360 = value; Notify(); }
        }
    }
}
