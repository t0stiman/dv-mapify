#if UNITY_EDITOR
using System.Linq;
using Mapify.Editor.Utils;

namespace Mapify.Editor.StateUpdaters
{
    /// <summary>
    ///     Lists the base game assets the map uses. The mod needs the list before it loads the scenes of the map.
    /// </summary>
    public class BorrowedAssetsUpdater : BuildUpdater
    {
        protected override void Update(Scenes scenes)
        {
            MapInfo mapInfo = EditorAssets.FindAsset<MapInfo>();

            mapInfo.borrowedObjects = scenes.streamingScene.GetAllComponents<VanillaStandIn>()
                .Select(standIn => standIn.AssetId)
                .Distinct()
                .OrderBy(id => id)
                .ToArray();

            mapInfo.borrowedMaterials = scenes.GetStandInMaterials()
                .Select(material => material.name.Substring(VanillaStandIn.MATERIAL_PREFIX.Length))
                .Distinct()
                .OrderBy(name => name)
                .ToArray();
        }
    }
}
#endif
