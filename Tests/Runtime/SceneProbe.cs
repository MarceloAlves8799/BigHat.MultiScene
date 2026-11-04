using System.Collections.Generic;
using UnityEngine;

namespace BigHat.MultiScene.Tests
{
    public sealed class SceneProbe : MonoBehaviour
    {
        private static readonly Dictionary<string, int> AwakeCounts = new Dictionary<string, int>();
        private static readonly Dictionary<string, int> StartCounts = new Dictionary<string, int>();

        public static int AwakeCount(string sceneName)
        {
            return AwakeCounts.TryGetValue(sceneName, out var count) ? count : 0;
        }

        public static int StartCount(string sceneName)
        {
            return StartCounts.TryGetValue(sceneName, out var count) ? count : 0;
        }

        public static void ResetCounts()
        {
            AwakeCounts.Clear();
            StartCounts.Clear();
        }

        private void Awake()
        {
            Increment(AwakeCounts);
        }

        private void Start()
        {
            Increment(StartCounts);
        }

        private void Increment(Dictionary<string, int> counts)
        {
            var sceneName = gameObject.scene.name;
            counts[sceneName] = (counts.TryGetValue(sceneName, out var count) ? count : 0) + 1;
        }
    }
}
