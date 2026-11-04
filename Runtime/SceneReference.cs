using System;
using UnityEngine;

namespace BigHat.MultiScene
{
    [Serializable]
    public struct SceneReference
    {
        [SerializeField] private string guid;
        [SerializeField] private string path;

        public SceneReference(string path)
        {
            guid = string.Empty;
            this.path = path;
        }

        public readonly string Path => path;
        public readonly bool IsValid => !string.IsNullOrEmpty(path);
    }
}
