using UnityEngine;

namespace BigHat.MultiScene.Samples
{
    public sealed class FadeLoadingScreen : MonoBehaviour, ISceneTransition
    {
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private RectTransform progressFill;
        [SerializeField] private Camera loadingCamera;
        [SerializeField, Min(0f)] private float fadeDuration = 0.25f;

        private void OnEnable()
        {
            MultiSceneManager.Transition = this;
            canvasGroup.alpha = 0f;
            canvasGroup.gameObject.SetActive(false);
            loadingCamera.enabled = true;
        }

        private void OnDisable()
        {
            if (ReferenceEquals(MultiSceneManager.Transition, this))
            {
                MultiSceneManager.Transition = null;
            }
        }

        private void Update()
        {
            if (MultiSceneManager.IsLoading)
            {
                SetProgress(MultiSceneManager.Progress);
            }
        }

        public async Awaitable BeginAsync(SceneGroup target)
        {
            SetProgress(0f);
            canvasGroup.gameObject.SetActive(true);
            loadingCamera.enabled = true;
            await FadeAsync(0f, 1f);
        }

        public async Awaitable EndAsync(SceneGroup target)
        {
            SetProgress(1f);
            await FadeAsync(1f, 0f);
            canvasGroup.gameObject.SetActive(false);
            loadingCamera.enabled = false;
        }

        private async Awaitable FadeAsync(float from, float to)
        {
            for (var time = 0f; time < fadeDuration; time += Time.unscaledDeltaTime)
            {
                canvasGroup.alpha = Mathf.Lerp(from, to, time / fadeDuration);
                await Awaitable.NextFrameAsync(destroyCancellationToken);
            }

            canvasGroup.alpha = to;
        }

        private void SetProgress(float progress)
        {
            progressFill.anchorMax = new Vector2(progress, 1f);
        }
    }
}
