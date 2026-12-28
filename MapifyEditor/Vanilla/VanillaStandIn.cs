using UnityEngine;

namespace Mapify.Editor
{
    /// <summary>
    ///     Marks a place where Mapify puts an object of the base game when the map loads.
    /// </summary>
    public class VanillaStandIn : MonoBehaviour
    {
        /// <summary>
        ///     Materials of the map with this prefix are replaced by the base game material with the rest of the name.
        /// </summary>
        public const string MATERIAL_PREFIX = "DV_";

        [HideInNormalInspector]
        public string objectName;
        [HideInNormalInspector]
        public string signature;
        [HideInNormalInspector]
        public Vector3 objectScale = Vector3.one;

        public string AssetId => MakeId(objectName, signature);

        /// <summary>
        ///     Different base game objects can share a name, so the ID also has the signature.
        /// </summary>
        public static string MakeId(string objectName, string signature)
        {
            return $"{objectName}\t{signature}";
        }

        public static string NameFromId(string id)
        {
            return id.Split('\t')[0];
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            VanillaStandInDrawer.Draw(this, false);
        }

        private void OnDrawGizmosSelected()
        {
            VanillaStandInDrawer.Draw(this, true);
        }
#endif
    }
}
