#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using Mapify.Editor.Utils;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mapify.Editor.Validators
{
    public class VanillaStandInValidator : Validator
    {
        protected override IEnumerator<Result> Validate(Scenes scenes)
        {
            foreach (Scene scene in scenes.AllScenes().Where(s => s != scenes.streamingScene))
                foreach (VanillaStandIn standIn in scene.GetAllComponents<VanillaStandIn>(true))
                    yield return Result.Error($"The base game object {standIn.name} needs to be in the {scenes.streamingScene.name} scene", standIn);

            VanillaStandIn[] standIns = scenes.streamingScene.GetAllComponents<VanillaStandIn>().ToArray();
            Material[] materials = scenes.GetStandInMaterials().ToArray();
            bool hasList = VanillaCatalogue.Entries.Count > 0;
            if (standIns.Length + materials.Length > 0 && VanillaCatalogue.Problem != null)
                yield return Result.Warning($"The base game assets of this map can't be checked properly. {VanillaCatalogue.Problem} Open Mapify > Base Game Assets to fix this");

            foreach (VanillaStandIn standIn in standIns)
            {
                if (string.IsNullOrEmpty(standIn.objectName))
                    yield return Result.Error($"{standIn.name} doesn't say which base game object to use. Place it with Mapify > Base Game Assets", standIn);
                else if (hasList && VanillaCatalogue.Find(standIn) == null)
                    yield return Result.Warning($"The base game object {standIn.name} wasn't found in your Derail Valley installation. It may be missing in the game", standIn);
            }

            foreach (Material material in materials)
                if (hasList && !VanillaCatalogue.Materials.Contains(material.name.Substring(VanillaStandIn.MATERIAL_PREFIX.Length)))
                    yield return Result.Warning($"The material {material.name} starts with {VanillaStandIn.MATERIAL_PREFIX}, but there is no base game material with this name. It won't be replaced", material);
        }
    }
}
#endif
