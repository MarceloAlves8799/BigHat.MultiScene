using UnityEngine;

namespace BigHat.MultiScene
{
    public interface ISceneTransition
    {
        Awaitable BeginAsync(SceneGroup target);

        Awaitable EndAsync(SceneGroup target);
    }
}
