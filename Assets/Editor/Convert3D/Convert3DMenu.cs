using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace FireGame3D.EditorTools
{
    /// <summary>Tools > Fire Game 3D: the Blender -> Unity model pipeline. See README_CONVERT3D.md.</summary>
    internal static class Convert3DMenu
    {
        const string M = C3D.Menu;

        [MenuItem(M + "Reimport Models (scale, rig, clips, events)", false, 21)]
        static void MenuReimport() => Step("Reimport Models", ReimportModels);

        [MenuItem(M + "Reset Animation Events from .json", false, 23)]
        static void MenuResetEvents()
        {
            if (!EditorUtility.DisplayDialog("Reset Animation Events",
                    "Overwrite the events and loop flags of every model clip with the values in the .json manifests? " +
                    "Events you added in the Inspector will be lost.", "Reset", "Cancel")) return;
            Step("Reset Animation Events", log => ReimportModels(log, true));
        }

        [MenuItem(M + "Build Animator Controllers", false, 22)]
        static void MenuControllers() => Step("Build Animator Controllers", AnimatorControllerBuilder.BuildAll);

        // ------------------------------------------------------------------------------------------------
        static bool Step(string title, Action<C3D.Log> body)
        {
            var log = new C3D.Log(title);
            try { body(log); }
            catch (Exception e) { log.Error(e.Message + "\n" + e.StackTrace); }
            finally { EditorUtility.ClearProgressBar(); }
            log.Flush();
            return log.Errors == 0;
        }

        /// <summary>Writes the import settings (scale, rig, renamed clips; events/loop only for new clips) into each
        /// FBX's .meta and reimports it. The postprocessor applies the same rules on any later import.</summary>
        static void ReimportModels(C3D.Log log) => ReimportModels(log, false);

        static void ReimportModels(C3D.Log log, bool resetFromJson)
        {
            var models = ModelCatalog.All();
            try
            {
                for (int i = 0; i < models.Count; i++)
                {
                    ModelEntry e = models[i];
                    EditorUtility.DisplayProgressBar("Fire Game 3D", "Importing " + e.fbxPath, (float)i / models.Count);
                    if (!(AssetImporter.GetAtPath(e.fbxPath) is ModelImporter mi))
                    {
                        AssetDatabase.ImportAsset(e.fbxPath, ImportAssetOptions.ForceSynchronousImport);
                        mi = AssetImporter.GetAtPath(e.fbxPath) as ModelImporter;
                        if (mi == null) { log.Error("not a model: " + e.fbxPath); continue; }
                    }
                    ModelImportSettings.Configure(mi, e);
                    if (mi.importAnimation && (mi.defaultClipAnimations == null || mi.defaultClipAnimations.Length == 0))
                    {
                        // takes are known only after one import with animation on
                        mi.SaveAndReimport();
                    }
                    ModelImportSettings.ConfigureClips(mi, e, null, resetFromJson);
                    mi.SaveAndReimport();

                    var clips = AnimatorControllerBuilder.ClipsOf(e);
                    int events = clips.Sum(c => c.events.Length);
                    log.Count("models imported");
                    if (e.HasClips && clips.Length == 0) log.Warn($"{e.fbxPath}: manifest lists clips but none were imported");
                    log.Info($"{e.fbxPath}: {(mi.animationType == ModelImporterAnimationType.None ? "static" : "generic rig")}, " +
                             $"{clips.Length} clip(s) [{string.Join(", ", clips.Select(c => c.name + (c.isLooping ? "*" : "")))}], {events} event(s)");
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
        }
    }
}
