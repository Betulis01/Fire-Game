using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace FireGame3D.EditorTools
{
    /// <summary>
    /// One-time removal of what the 2D -> 3D conversion left behind in prefabs, the scene and the
    /// asset folders. Dry Run writes Logs/DeadSystemsCleanup.txt and changes nothing; Apply does it.
    ///  1. Prefabs (Assets/Prefabs): nested Aseprite (2D art) prefab instances are unpacked so the
    ///     prefab no longer depends on the sprite file; 2D-only components (SpriteRenderer, Tilemap,
    ///     Grid, SortingGroup, 2D colliders/bodies, Light2D, 2D sprite Animators) are removed; empty
    ///     leftover 2D anchor objects (HandRig, LeftHand, RightHand, BackRig, Back Main, Back Off,
    ///     Ground Shadow, Art, Head, Shadow) are deleted; missing-script components are dropped.
    ///  2. Scene Camp3D: the same, for scene objects that are not inside prefab instances.
    ///  3. Assets: Camp.unity (the 2D scene), Assets/Animation (2D sprite clips; their events now live
    ///     in the model manifests), and every file under Assets/Sprites, the old effect folders,
    ///     2D render settings and loose root-level prefabs/assets that nothing in use still references.
    /// </summary>
    internal static class DeadSystemsCleanup
    {
        const string Report = "Logs/DeadSystemsCleanup.txt";
        const string Scene3D = "Assets/Scenes/Camp3D.unity";
        const string Scene2D = "Assets/Scenes/Camp.unity";

        // Scripts of the dead 2D systems. They arrive emptied (so the project compiles) and Apply deletes them.
        static readonly string[] RemovedScripts =
        {
            "Assets/Editor/AsepriteTagClipSync.cs",
            "Assets/Editor/BloodSpriteLink.cs",
            "Assets/Editor/Convert3D/EntityConverter.cs",
            "Assets/Editor/Convert3D/ModelMapping.cs",
            "Assets/Editor/Convert3D/PrefabConverter.cs",
            "Assets/Editor/Convert3D/ProjectSetup3D.cs",
            "Assets/Editor/Convert3D/SceneConverter.cs",
            "Assets/Editor/EnemyArtSetup.cs",
            "Assets/Editor/FootstepEvents.cs",
            "Assets/Editor/GearSpriteSync.cs",
            "Assets/Editor/GrassTilesetBuilder.cs",
            "Assets/Editor/GroundDetailImport.cs",
            "Assets/Editor/GroundDetailSetup.cs",
            "Assets/Editor/HempSetup.cs",
            "Assets/Editor/PlayerBackRigBaker.cs",
            "Assets/Editor/PropArtConverter.cs",
            "Assets/Editor/PropArtImportHook.cs",
            "Assets/Editor/SkeletonLayerTracks.cs",
            "Assets/Editor/SnowTrailImport.cs",
            "Assets/Editor/WhirlwindClipBaker.cs",
            "Assets/Scripts/Mechanics/Ground/TerrainTile.cs",
            "Assets/Scripts/Render/Helper/RandomSprite.cs",
            "Assets/Scripts/Render/Helper/SpritePixels.cs",
            "Assets/Scripts/Render/Visuals/FloorAnchor.cs",
            "Assets/Scripts/Render/Visuals/HeldItemSorter.cs",
            "Assets/Scripts/Render/Visuals/ShadowLight.cs",
            "Assets/Scripts/Render/Visuals/SnowTrailCanvas.cs",
            "Assets/Scripts/Render/Visuals/SpriteLayerFollower.cs",
            "Assets/Scripts/Render/Visuals/SpriteShadow.cs",
            "Assets/Scripts/Render/Visuals/YSort.cs"
        };

        static readonly HashSet<string> DeadChildNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "HandRig", "LeftHand", "RightHand", "BackRig", "Back Main", "Back Off", "Ground Shadow", "Art", "Head", "Shadow" };

        static readonly HashSet<string> DeadComponentTypes = new HashSet<string>
        {
            "SpriteRenderer", "TilemapRenderer", "Tilemap", "TilemapCollider2D", "Grid", "SortingGroup",
            "Light2D", "ShadowCaster2D", "CompositeCollider2D", "Rigidbody2D", "PixelPerfectCamera",
        };

        [MenuItem(C3D.Menu + "Remove Dead 2D Systems/Dry Run (report only)", false, 60)]
        static void DryRun() => Run(false);

        [MenuItem(C3D.Menu + "Remove Dead 2D Systems/Apply", false, 61)]
        static void Apply()
        {
            if (!EditorUtility.DisplayDialog("Remove Dead 2D Systems",
                    "Unpacks 2D art out of prefabs, removes 2D-only components and empty 2D anchor objects " +
                    "from prefabs and Camp3D, and deletes Camp.unity, Assets/Animation and unreferenced 2D sprites.\n\n" +
                    "Make sure you have a backup.", "Apply", "Cancel")) return;
            Run(true);
        }

        static StringBuilder log;
        static int changes;

        static void Line(string s) { log.AppendLine(s); }

        static void Run(bool apply)
        {
            log = new StringBuilder();
            changes = 0;
            Line($"Remove Dead 2D Systems -- {(apply ? "APPLY" : "DRY RUN")} -- {DateTime.Now:yyyy-MM-dd HH:mm}");
            try
            {
                if (apply && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                Line("\n== 1. Prefabs");
                foreach (string path in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" })
                             .Select(AssetDatabase.GUIDToAssetPath).Distinct().OrderBy(p => p))
                    CleanPrefab(path, apply);

                Line("\n== 2. Scene " + Scene3D);
                CleanScene(apply);

                Line("\n== 3. Assets");
                CleanAssets(apply);

                Line("\n== 4. Emptied scripts of removed 2D systems");
                foreach (string p in RemovedScripts)
                {
                    if (!File.Exists(p)) continue;
                    Line("    - delete " + p);
                    changes++;
                    if (apply) AssetDatabase.DeleteAsset(p);
                }
            }
            catch (Exception e)
            {
                Line("\nERROR: " + e.Message + "\n" + e.StackTrace);
                Debug.LogException(e);
            }
            finally { EditorUtility.ClearProgressBar(); }

            Line($"\n{changes} change(s) {(apply ? "made" : "would be made")}.");
            Directory.CreateDirectory("Logs");
            File.WriteAllText(Report, log.ToString());
            if (apply) AssetDatabase.Refresh();
            Debug.Log($"[Remove Dead 2D Systems] {(apply ? "Applied" : "Dry run")}: {changes} change(s). Report: {System.IO.Path.GetFullPath(Report)}");
        }

        // ------------------------------------------------------------------------------------------ prefabs
        static void CleanPrefab(string path, bool apply)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var notes = new List<string>();
                CleanHierarchy(root, notes, insidePrefabAsset: true);
                if (notes.Count == 0) return;
                Line("  " + path);
                foreach (string n in notes) Line("    - " + n);
                changes += notes.Count;
                if (apply) PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>Shared by prefabs and the scene. Notes what it removes (and removes it: on a prefab's
        /// loaded contents or an opened scene, nothing is saved unless the caller saves).</summary>
        static void CleanHierarchy(GameObject root, List<string> notes, bool insidePrefabAsset)
        {
            // a) unpack nested 2D-art (Aseprite) prefab instances
            var asepriteRoots = root.GetComponentsInChildren<Transform>(true)
                .Select(t => t.gameObject)
                .Where(g => PrefabUtility.IsOutermostPrefabInstanceRoot(g) &&
                            (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(g) ?? "")
                            .EndsWith(".aseprite", StringComparison.OrdinalIgnoreCase))
                .ToList();
            foreach (GameObject g in asepriteRoots)
            {
                notes.Add($"unpack 2D art instance '{PathOf(g, root)}' ({PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(g)})");
                PrefabUtility.UnpackPrefabInstance(g, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }

            // b) 2D-only components and 2D sprite Animators (objects we may edit: not inside a prefab instance)
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                GameObject g = t.gameObject;
                if (!insidePrefabAsset && PrefabUtility.IsPartOfPrefabInstance(g)) continue;
                if (insidePrefabAsset && PrefabUtility.IsPartOfPrefabInstance(g) && !PrefabUtility.IsAddedGameObjectOverride(g)) continue;
                foreach (Component c in DeadComponentsOrdered(g))
                {
                    notes.Add($"remove {c.GetType().Name} on '{PathOf(g, root)}'");
                    Object.DestroyImmediate(c, true);
                }
            }

            // c) empty leftover 2D anchors that no component references
            var referenced = ReferencedObjects(root);
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true).Where(x => x != root.transform).ToList())
            {
                if (t == null) continue;
                GameObject g = t.gameObject;
                if (!DeadChildNames.Contains(g.name) || PrefabUtility.IsPartOfPrefabInstance(g) || !IsEmptySubtree(t)) continue;
                if (t.GetComponentsInChildren<Transform>(true).Any(x => referenced.Contains(x) || referenced.Contains(x.gameObject)))
                {
                    notes.Add($"keep 2D anchor '{PathOf(g, root)}' (still referenced by a component)");
                    continue;
                }
                notes.Add($"delete empty 2D anchor '{PathOf(g, root)}'");
                Object.DestroyImmediate(g, true);
            }

            // d) components whose script no longer exists
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                GameObject g = t.gameObject;
                if (PrefabUtility.IsPartOfPrefabInstance(g) && !PrefabUtility.IsOutermostPrefabInstanceRoot(g)) continue;
                int n = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(g);
                if (n == 0) continue;
                notes.Add($"remove {n} missing-script component(s) on '{PathOf(g, root)}'");
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(g);
            }
        }

        static IEnumerable<Component> DeadComponentsOrdered(GameObject g)
        {
            var list = new List<Component>();
            foreach (Component c in g.GetComponents<Component>())
            {
                if (c == null || c is Transform) continue;
                string n = c.GetType().Name;
                if (DeadComponentTypes.Contains(n) || c is Collider2D || c is Joint2D) { list.Add(c); continue; }
                if (c is Animator a && IsSpriteAnimator(a)) list.Add(c);
            }
            // renderers / dependents before what they require (TilemapRenderer before Tilemap, before Grid)
            return list.OrderBy(c => c.GetType().Name == "Grid" ? 2 : c.GetType().Name == "Tilemap" ? 1 : 0).ToList();
        }

        // An Animator driving 2D sprite clips: its controller is not one of the 3D model controllers.
        static bool IsSpriteAnimator(Animator a)
        {
            if (a.runtimeAnimatorController == null) return a.avatar == null && a.GetComponentInChildren<SkinnedMeshRenderer>(true) == null
                                                         && a.GetComponentInChildren<MeshRenderer>(true) == null;
            string p = AssetDatabase.GetAssetPath(a.runtimeAnimatorController);
            return !string.IsNullOrEmpty(p) && !p.StartsWith(C3D.ModelsRoot + "/", StringComparison.OrdinalIgnoreCase);
        }

        static HashSet<Object> ReferencedObjects(GameObject root)
        {
            var set = new HashSet<Object>();
            foreach (Component c in root.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c is Transform) continue;
                var so = new SerializedObject(c);
                SerializedProperty it = so.GetIterator();
                while (it.Next(true))
                    if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue != null)
                        set.Add(it.objectReferenceValue);
            }
            return set;
        }

        static bool IsEmptySubtree(Transform t)
        {
            foreach (Transform x in t.GetComponentsInChildren<Transform>(true))
            {
                if (PrefabUtility.IsPartOfPrefabInstance(x.gameObject)) return false;
                foreach (Component c in x.GetComponents<Component>())
                    if (c != null && !(c is Transform)) return false;
            }
            return true;
        }

        static string PathOf(GameObject g, GameObject root)
        {
            var parts = new List<string>();
            for (Transform t = g.transform; t != null; t = t.parent)
            {
                parts.Add(t.name);
                if (t.gameObject == root) break;
            }
            parts.Reverse();
            return string.Join("/", parts);
        }

        // ------------------------------------------------------------------------------------------ scene
        static void CleanScene(bool apply)
        {
            if (!File.Exists(Scene3D)) { Line("  (no " + Scene3D + ")"); return; }
            var scene = EditorSceneManager.OpenScene(Scene3D, OpenSceneMode.Single);
            var notes = new List<string>();
            foreach (GameObject root in scene.GetRootGameObjects())
                CleanHierarchy(root, notes, insidePrefabAsset: false);
            foreach (string n in notes) Line("    - " + n);
            changes += notes.Count;
            if (notes.Count == 0) Line("  nothing to remove");
            if (apply && notes.Count > 0) EditorSceneManager.SaveScene(scene);
            if (!apply) EditorSceneManager.OpenScene(Scene3D, OpenSceneMode.Single);   // discard dry-run edits
        }

        // ------------------------------------------------------------------------------------------ assets
        static bool IsCandidate(string p)
        {
            string ext = System.IO.Path.GetExtension(p).ToLowerInvariant();
            if (ext == ".jpg" || ext == ".jpeg" || ext == ".mp4" || ext == ".mov") return false;   // reference photos / videos
            if (p.StartsWith("Assets/Sprites/UI/")) return false;                                   // HUD art (some loaded by path)
            if (p.StartsWith("Assets/Sprites/") || p.StartsWith("Assets/Animation/")) return true;
            if (p == Scene2D) return true;
            if (p.StartsWith("Assets/Prefabs/Effects/") && !p.StartsWith("Assets/Prefabs/Effects/3D/")) return true;
            if (p.StartsWith("Assets/Settings/") && System.IO.Path.GetFileName(p).IndexOf("2D", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (p.Count(ch => ch == '/') == 1)   // loose Assets/*: only stray item prefabs / item definitions
            {
                if (p.EndsWith(".prefab")) return true;
                if (p.EndsWith(".asset")) return AssetDatabase.GetMainAssetTypeAtPath(p)?.Name == "ItemDefinition";
            }
            return false;
        }

        static void CleanAssets(bool apply)
        {
            string[] all = AssetDatabase.GetAllAssetPaths()
                .Where(p => p.StartsWith("Assets/") && !AssetDatabase.IsValidFolder(p)).ToArray();
            string[] candidates = all.Where(IsCandidate).ToArray();

            // everything still in use: dependencies of every non-candidate asset, of the render pipelines,
            // and of anything in a Resources folder (loaded by name at runtime)
            var roots = all.Where(p => !IsCandidate(p) || p.Contains("/Resources/")).ToList();
            if (GraphicsSettings.defaultRenderPipeline != null) roots.Add(AssetDatabase.GetAssetPath(GraphicsSettings.defaultRenderPipeline));
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                RenderPipelineAsset rp = QualitySettings.GetRenderPipelineAssetAt(i);
                if (rp != null) roots.Add(AssetDatabase.GetAssetPath(rp));
            }
            var used = new HashSet<string>(AssetDatabase.GetDependencies(roots.Where(p => !string.IsNullOrEmpty(p)).ToArray(), true));
            // what the dry run's prefab/scene pass would release is still counted as used here; run Apply, then Dry Run again to see the rest

            string[] dead = candidates.Where(p => !used.Contains(p)).OrderBy(p => p).ToArray();
            string[] keptCandidates = candidates.Where(p => used.Contains(p)).OrderBy(p => p).ToArray();
            Line($"  delete {dead.Length} unreferenced 2D asset(s):");
            foreach (var g in dead.GroupBy(p => p.Substring(0, p.LastIndexOf('/'))).OrderBy(g => g.Key))
                Line($"    - {g.Key}/  ({g.Count()}: {string.Join(", ", g.Select(System.IO.Path.GetFileName).Take(6))}{(g.Count() > 6 ? ", ..." : "")})");
            Line($"  kept (still referenced): {keptCandidates.Length}");
            foreach (string p in keptCandidates) Line("    = " + p);
            changes += dead.Length;

            if (apply && dead.Length > 0)
            {
                var failed = new List<string>();
                AssetDatabase.DeleteAssets(dead, failed);
                foreach (string f in failed) Line("    ! could not delete " + f);
                // drop the 2D scene from the build list
                EditorBuildSettings.scenes = EditorBuildSettings.scenes.Where(s => s.path != Scene2D).ToArray();
                // remove folders left empty
                foreach (string dir in new[] { "Assets/Animation", "Assets/Sprites" })
                    DeleteEmptyFolders(dir);
            }
        }

        static void DeleteEmptyFolders(string dir)
        {
            if (!AssetDatabase.IsValidFolder(dir)) return;
            foreach (string sub in AssetDatabase.GetSubFolders(dir)) DeleteEmptyFolders(sub);
            if (AssetDatabase.FindAssets("", new[] { dir }).Length == 0) AssetDatabase.DeleteAsset(dir);
        }
    }
}
