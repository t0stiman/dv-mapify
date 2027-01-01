using System.Linq;
using Mapify.Utils;
using SCPE;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace Mapify.SceneInitializers.GameContent;

public class PostProcessingSetup : SceneSetup
{
    // must match the name in GraphicsOptions.GlobalPostProcessVolume
    private const string GlobalPostProcessing_name = "[GlobalPostProcessing]";

    /// <seealso cref="GraphicsOptions.GlobalPostProcessVolume" />
    public override void Run()
    {
        GameObject[] candidates = Object.FindObjectsOfType<GameObject>().Where(go => go.name == GlobalPostProcessing_name).ToArray();
        // Only the vanilla object has UnderwaterDarkness. See GameSceneSetup for where it gets instantiated.
        GameObject vanillaPpObj = candidates.FirstOrDefault(go => go.GetComponent<UnderwaterDarkness>() != null);
        GameObject customPpObj = candidates.FirstOrDefault(go => go != vanillaPpObj);

        GameObject ppObj = customPpObj ?? vanillaPpObj ?? new GameObject(GlobalPostProcessing_name);
        Layer.PostProcessing.Apply(ppObj);
        PostProcessVolume volume = ppObj.WithComponent<PostProcessVolume>();
        volume.isGlobal = true;
        PostProcessProfile profile = volume.profile;

        if (customPpObj != null && vanillaPpObj != null)
        {
            MergeVanillaVolume(vanillaPpObj, profile);
        }

        if (!profile.HasSettings<AmbientOcclusion>()) profile.AddSettings<AmbientOcclusion>();
        if (!profile.HasSettings<AutoExposure>()) profile.AddSettings<AutoExposure>();
        if (!profile.HasSettings<Bloom>()) profile.AddSettings<Bloom>();
        if (!profile.HasSettings<ColorGrading>()) profile.AddSettings<ColorGrading>();
        if (!profile.HasSettings<MotionBlur>()) profile.AddSettings<MotionBlur>();
        if (!profile.HasSettings<Sunshafts>()) profile.AddSettings<Sunshafts>();
    }

    /// <summary>
    /// Adds the vanilla effects that are missing from the map's own profile to it, and disables the vanilla volume.
    /// </summary>
    private static void MergeVanillaVolume(GameObject vanillaObj, PostProcessProfile customProfile)
    {
        // Make sure GraphicsOptions finds the map's volume instead of this one
        vanillaObj.name = $"{GlobalPostProcessing_name} (vanilla)";

        PostProcessVolume vanillaVolume = vanillaObj.GetComponent<PostProcessVolume>();
        if (vanillaVolume == null) return;

        foreach (PostProcessEffectSettings effect in vanillaVolume.profile.settings)
        {
            if (!customProfile.HasSettings(effect.GetType()))
            {
                customProfile.AddSettings(effect);
            }
        }

        // UnderwaterDarkness gets its effect from the volume next to it, so that must be the profile that is actually used.
        vanillaVolume.profile = customProfile;
        // WeatherPresetManager looks for global volumes, even if they are disabled
        vanillaVolume.isGlobal = false;
        vanillaVolume.enabled = false;
    }
}
