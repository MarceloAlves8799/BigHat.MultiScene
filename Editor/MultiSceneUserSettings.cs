using UnityEditor;
using UnityEngine;

namespace BigHat.MultiScene
{
    [FilePath("UserSettings/BigHat.MultiScene.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class MultiSceneUserSettings : ScriptableSingleton<MultiSceneUserSettings>
    {
        [SerializeField] private bool startFromBootstrap = true;

        internal bool StartFromBootstrap
        {
            get => startFromBootstrap;
            set
            {
                if (startFromBootstrap == value)
                {
                    return;
                }

                startFromBootstrap = value;
                Save(true);
            }
        }
    }
}
