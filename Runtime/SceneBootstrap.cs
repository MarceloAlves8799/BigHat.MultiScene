using UnityEngine;

namespace BigHat.MultiScene
{
    [DisallowMultipleComponent]
    [AddComponentMenu("BigHat/MultiScene/Scene Bootstrap")]
    public sealed class SceneBootstrap : MonoBehaviour
    {
        [SerializeField] private SceneGroup initialGroup;
        [SerializeField] private bool unloadUnusedAssets = true;
        [SerializeField] private ThreadPriority loadingPriority = ThreadPriority.High;

        private void Awake()
        {
            MultiSceneManager.UnloadUnusedAssets = unloadUnusedAssets;
            MultiSceneManager.LoadingPriority = loadingPriority;
        }

        private async void Start()
        {
            if (initialGroup == null || MultiSceneManager.IsLoading || MultiSceneManager.CurrentGroup != null)
            {
                return;
            }

            await MultiSceneManager.LoadAsync(initialGroup);
        }
    }
}
