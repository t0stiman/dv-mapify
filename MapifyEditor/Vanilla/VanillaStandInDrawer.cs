#if UNITY_EDITOR
using UnityEngine;

namespace Mapify.Editor
{
    public static class VanillaStandInDrawer
    {
        private const float MAX_PREVIEW_DISTANCE = 1500;
        private static readonly Color COLOR = new Color(0.72f, 0.74f, 0.76f);
        private static readonly Color SELECTED_COLOR = new Color(1f, 0.75f, 0.3f);

        public static void Draw(VanillaStandIn standIn, bool selected)
        {
            Gizmos.matrix = standIn.transform.localToWorldMatrix;

            VanillaCatalogue.Entry entry = VanillaCatalogue.Find(standIn);
            if (entry == null)
            {
                // Without a list there is no way to tell if the object exists.
                Gizmos.color = VanillaCatalogue.Entries.Count == 0 ? COLOR : Color.red;
                Gizmos.DrawCube(Vector3.up, Vector3.one * 2);
                return;
            }

            Gizmos.color = selected ? SELECTED_COLOR : COLOR;
            if (selected)
                Gizmos.DrawWireCube(entry.bounds.center, entry.bounds.size);

            Mesh preview = IsNearCamera(standIn) ? VanillaPreviews.Get(entry) : null;
            if (preview != null)
                Gizmos.DrawMesh(preview);
            else
                Gizmos.DrawCube(entry.bounds.center, entry.bounds.size);
        }

        private static bool IsNearCamera(VanillaStandIn standIn)
        {
            Camera camera = Camera.current;
            return camera == null || (camera.transform.position - standIn.transform.position).sqrMagnitude < MAX_PREVIEW_DISTANCE * MAX_PREVIEW_DISTANCE;
        }
    }
}
#endif
