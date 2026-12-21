using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireGame3D.EditorTools
{
    /// <summary>
    /// Import rules for every FBX under Assets/Models/** (Blender, 1 unit = 1 m):
    ///  - globalScale 0.5 (player 1.77 m -> ~0.9 units), axis conversion baked
    ///  - Generic rig, avatar created from the model (static meshes: no rig)
    ///  - takes "Rig|Rig|clip" renamed to "clip", loop flag from the sibling &lt;Asset&gt;.json
    ///  - clip events + loop flags are OWNED BY UNITY once a clip exists: edit them in the FBX's
    ///    Inspector > Animation tab and they survive every re-import (also a new FBX from Blender).
    ///    The .json manifest only seeds events/loop for clips Unity hasn't seen yet
    ///    (Tools > Fire Game 3D > Reset Animation Events from .json forces the .json back in).
    ///  - materials embedded in the FBX (URP Lit via material description), _EMISSION enabled
    ///  - effect/ground-tile renderers cast no shadows
    /// </summary>
    internal sealed class FireGameModelPostprocessor : AssetPostprocessor
    {
        public override uint GetVersion() => 4;

        static bool Ours(string path) =>
            path.StartsWith(C3D.ModelsRoot + "/", StringComparison.Ordinal) && path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

        void OnPreprocessModel()
        {
            if (!Ours(assetPath) || !(assetImporter is ModelImporter mi)) return;
            ModelEntry e = ModelCatalog.FromFbx(assetPath);
            AddDependency(e?.jsonPath);
            ModelImportSettings.Configure(mi, e);
        }

        void OnPreprocessAnimation()
        {
            if (!Ours(assetPath) || !(assetImporter is ModelImporter mi)) return;
            ModelEntry e = ModelCatalog.FromFbx(assetPath);
            var deps = new List<string>();
            ModelImportSettings.ConfigureClips(mi, e, deps);
            foreach (string d in deps) AddDependency(d);
        }

        void OnPostprocessMaterial(Material material)
        {
            if (!Ours(assetPath) || material == null) return;
            // FlashOnHit / highlight drive _EmissionColor through property blocks: the keyword must be on.
            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
        }

        void OnPostprocessModel(GameObject root)
        {
            if (!Ours(assetPath)) return;
            ModelEntry e = ModelCatalog.FromFbx(assetPath);
            if (e == null) return;
            bool noShadows = e.category == "Effects" || e.asset.StartsWith("GroundTile_");
            if (!noShadows) return;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = ShadowCastingMode.Off;
        }

        void AddDependency(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try { context.DependsOnSourceAsset(path); }
            catch (Exception) { /* dependency tracking is a nicety */ }
        }
    }

    internal static class ModelImportSettings
    {
        static readonly string[] LoopByName = { "idle", "run", "walk", "sway", "burn", "ember", "small", "medium", "roaring", "fire", "bladestorm" };

        public static void Configure(ModelImporter mi, ModelEntry e)
        {
            mi.globalScale = C3D.ModelScale;
            mi.useFileScale = true;
            mi.bakeAxisConversion = true;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importVisibility = true;
            mi.addCollider = false;
            mi.isReadable = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;

            bool animated = e == null || e.HasClips;
            bool rigged = e == null || e.hasArmature || animated;
            if (rigged)
            {
                mi.animationType = ModelImporterAnimationType.Generic;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.optimizeGameObjects = false;     // keep grip.R / grip.L / light_anchor bones as transforms
            }
            else
            {
                mi.animationType = ModelImporterAnimationType.None;
            }
            mi.importAnimation = animated;
        }

        public static string CleanTakeName(string take)
        {
            if (string.IsNullOrEmpty(take)) return take;
            int i = take.LastIndexOf('|');
            return i >= 0 ? take.Substring(i + 1) : take;
        }

        /// <summary>Rename takes and set loop flags / events. A clip that already exists in the importer keeps
        /// the events and loop settings edited in Unity; only new clips (or resetFromJson) take them from the
        /// .json manifest. Returns false if nothing to do.</summary>
        public static bool ConfigureClips(ModelImporter mi, ModelEntry e, List<string> deps, bool resetFromJson = false)
        {
            if (!mi.importAnimation) return false;
            ModelImporterClipAnimation[] defaults = mi.defaultClipAnimations;
            if (defaults == null || defaults.Length == 0) return false;

            var existing = new Dictionary<string, ModelImporterClipAnimation>(StringComparer.OrdinalIgnoreCase);
            if (!resetFromJson && mi.clipAnimations != null)
                foreach (ModelImporterClipAnimation c in mi.clipAnimations)
                    if (!string.IsNullOrEmpty(c.name) && !existing.ContainsKey(CleanTakeName(c.name))) existing[CleanTakeName(c.name)] = c;   // "Rig|clip" counts as "clip"

            var clips = new List<ModelImporterClipAnimation>();
            var fresh = new HashSet<ModelImporterClipAnimation>();   // clips Unity hasn't seen yet
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ModelImporterClipAnimation d in defaults)
            {
                string name = CleanTakeName(d.takeName);
                if (string.IsNullOrEmpty(name)) name = CleanTakeName(d.name);
                if (e?.manifest?.clips != null && e.manifest.clips.Length > 0 &&
                    !e.manifest.clips.Any(c => string.Equals(c.name, name, StringComparison.OrdinalIgnoreCase)) &&
                    defaults.Length > e.manifest.clips.Length)
                    continue;   // stray take (e.g. a rest pose) not listed in the manifest
                string unique = name;
                for (int n = 2; used.Contains(unique); n++) unique = name + "_" + n;
                used.Add(unique);

                d.name = unique;
                if (existing.TryGetValue(unique, out ModelImporterClipAnimation old))
                {
                    // Unity-owned: keep what was set in the Inspector (frame range comes fresh from the FBX).
                    d.loopTime = old.loopTime;
                    d.loopPose = old.loopPose;
                    d.wrapMode = old.wrapMode;
                    d.events = old.events ?? new AnimationEvent[0];
                    clips.Add(d);
                    continue;
                }
                bool loop = e?.LoopOf(name) ?? LoopByName.Contains(name.ToLowerInvariant());
                d.loopTime = loop;
                d.loopPose = false;
                d.wrapMode = loop ? WrapMode.Loop : WrapMode.Default;
                d.events = new AnimationEvent[0];   // seeded from the .json below
                fresh.Add(d);
                clips.Add(d);
            }

            if (e != null)
            {
                // New clips: seed events from the model's .json manifest (clips[].events: function + normalized time).
                foreach (ModelImporterClipAnimation c in clips)
                {
                    if (!fresh.Contains(c)) continue;
                    ManifestClip mc = e.manifest?.clips?.FirstOrDefault(x => string.Equals(x.name, c.name, StringComparison.OrdinalIgnoreCase));
                    if (mc?.events == null || mc.events.Length == 0) { c.events = new AnimationEvent[0]; continue; }
                    c.events = mc.events.Where(x => !string.IsNullOrEmpty(x.function)).OrderBy(x => x.time).Select(x => new AnimationEvent
                    {
                        time = Mathf.Clamp01(x.time),       // ModelImporterClipAnimation events are normalized (0..1)
                        functionName = x.function,
                    }).ToArray();
                }
            }
            mi.clipAnimations = clips.ToArray();
            return true;
        }
    }
}
