using UnityEngine;

namespace BigHat.MultiScene.Samples
{
    public sealed class SampleNavigation : MonoBehaviour
    {
        [SerializeField] private SceneGroup menuGroup;
        [SerializeField] private SceneGroup levelGroup;

        private float loadedAt;

        private void Awake()
        {
            loadedAt = Time.realtimeSinceStartup;
        }

        private void OnGUI()
        {
            var current = MultiSceneManager.CurrentGroup;

            GUILayout.BeginArea(new Rect(16f, 16f, 300f, 140f), GUI.skin.box);
            GUILayout.Label($"Current group: {(current != null ? current.name : "none")}");
            GUILayout.Label($"Shared scene loaded {Time.realtimeSinceStartup - loadedAt:0.0}s ago");

            GUI.enabled = !MultiSceneManager.IsLoading;
            if (GUILayout.Button("Load Menu"))
            {
                Load(menuGroup, false);
            }

            if (GUILayout.Button("Load Level"))
            {
                Load(levelGroup, false);
            }

            if (GUILayout.Button("Reload Level And Shared Scene"))
            {
                Load(levelGroup, true);
            }

            GUI.enabled = true;
            GUILayout.EndArea();
        }

        private static async void Load(SceneGroup group, bool reload)
        {
            await MultiSceneManager.LoadAsync(group, reload);
        }
    }
}
