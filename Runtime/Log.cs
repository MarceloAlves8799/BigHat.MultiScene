using System.Diagnostics;
using Debug = UnityEngine.Debug;

namespace BigHat.MultiScene
{
    internal static class Log
    {
        private const string Prefix = "[BigHat.MultiScene] ";

        [Conditional("BIGHAT_MULTISCENE_VERBOSE")]
        internal static void Info(string message)
        {
            Debug.Log(Prefix + message);
        }

        internal static void Warning(string message)
        {
            Debug.LogWarning(Prefix + message);
        }

        internal static void Error(string message)
        {
            Debug.LogError(Prefix + message);
        }
    }
}
