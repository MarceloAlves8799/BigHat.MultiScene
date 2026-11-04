using System;
using UnityEngine;

namespace BigHat.MultiScene
{
    [CreateAssetMenu(fileName = "SceneGroup", menuName = "BigHat/MultiScene/Scene Group", order = 150)]
    public sealed class SceneGroup : ScriptableObject
    {
        [SerializeField] private SceneReference[] scenes = Array.Empty<SceneReference>();
        [SerializeField] private int activeSceneIndex;

        public int Count => scenes.Length;
        public SceneReference this[int index] => scenes[index];
        public int ActiveSceneIndex => activeSceneIndex;

        internal bool AllowScenesOutsideBuild { get; private set; }

        public static SceneGroup Create(string name, SceneReference[] scenes, int activeSceneIndex = 0)
        {
            if (scenes == null)
            {
                throw new ArgumentNullException(nameof(scenes));
            }

            var group = CreateInstance<SceneGroup>();
            group.name = name;
            group.hideFlags = HideFlags.HideAndDontSave;
            group.scenes = (SceneReference[])scenes.Clone();
            group.activeSceneIndex = activeSceneIndex;
            return group;
        }

        internal static SceneGroup CreateOutsideBuild(string name, SceneReference[] scenes, int activeSceneIndex)
        {
            var group = Create(name, scenes, activeSceneIndex);
            group.AllowScenesOutsideBuild = true;
            return group;
        }

        private void OnValidate()
        {
            activeSceneIndex = Mathf.Clamp(activeSceneIndex, 0, Mathf.Max(0, scenes.Length - 1));
        }
    }
}
