using UnityEditor;

namespace BigHat.MultiScene
{
    internal static class SceneReferenceUtility
    {
        private const string GuidField = "guid";
        private const string PathField = "path";

        internal static string GetPath(SerializedProperty reference)
        {
            return reference.FindPropertyRelative(PathField).stringValue;
        }

        internal static SceneAsset Refresh(SerializedProperty reference)
        {
            var guid = reference.FindPropertyRelative(GuidField);
            var path = reference.FindPropertyRelative(PathField);

            if (!string.IsNullOrEmpty(guid.stringValue))
            {
                var currentPath = AssetDatabase.GUIDToAssetPath(guid.stringValue);
                if (!string.IsNullOrEmpty(currentPath) && currentPath != path.stringValue)
                {
                    path.stringValue = currentPath;
                }
            }
            else if (!string.IsNullOrEmpty(path.stringValue))
            {
                guid.stringValue = AssetDatabase.AssetPathToGUID(path.stringValue);
            }

            return string.IsNullOrEmpty(path.stringValue) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path.stringValue);
        }

        internal static void Assign(SerializedProperty reference, SceneAsset asset)
        {
            var path = asset != null ? AssetDatabase.GetAssetPath(asset) : string.Empty;
            reference.FindPropertyRelative(PathField).stringValue = path;
            reference.FindPropertyRelative(GuidField).stringValue = asset != null ? AssetDatabase.AssetPathToGUID(path) : string.Empty;
        }
    }
}
