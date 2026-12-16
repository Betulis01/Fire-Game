using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace FireGame3D.EditorTools
{
    [Serializable]
    internal class ManifestClip
    {
        public string name;
        public bool loop;
        public int frames;
        public int contact_frame;
        public ManifestEvent[] events;   // animation events (function + normalized time 0..1)
    }

    [Serializable]
    internal class ManifestEvent
    {
        public string function;
        public float time;
    }

    [Serializable]
    internal class Manifest
    {
        public string asset;
        public ManifestClip[] clips;
        public string notes;
    }

    /// <summary>One model of Assets/Models/&lt;Category&gt;/&lt;Asset&gt;/&lt;Asset&gt;.fbx with its .json manifest.</summary>
    internal sealed class ModelEntry
    {
        public string asset, category, folder, fbxPath, jsonPath;
        public Manifest manifest;
        public bool hasArmature = true;
        public float heightMeters;          // tallest mesh in the manifest (Blender metres)

        public string ControllerPath => folder + "/" + asset + ".controller";
        public bool HasClips => manifest != null ? manifest.clips != null && manifest.clips.Length > 0 : hasArmature;
        public string Key => category + "/" + asset;

        public bool? LoopOf(string clip)
        {
            if (manifest?.clips == null) return null;
            foreach (ManifestClip c in manifest.clips)
                if (string.Equals(c.name, clip, StringComparison.OrdinalIgnoreCase)) return c.loop;
            return null;
        }
    }

    internal static class ModelCatalog
    {
        static readonly Regex NoArmature = new Regex("\"armatures\"\\s*:\\s*\\{\\s*\\}");
        static readonly Regex Dims = new Regex("\"dims\"\\s*:\\s*\\{([^}]*)\\}");
        static readonly Regex Triple = new Regex("\\[\\s*([-0-9.eE]+)\\s*,\\s*([-0-9.eE]+)\\s*,\\s*([-0-9.eE]+)\\s*\\]");

        /// <summary>Entry for an fbx path (Assets/Models/Cat/Asset/Asset.fbx), or null if it isn't one of ours.</summary>
        public static ModelEntry FromFbx(string fbxPath)
        {
            if (string.IsNullOrEmpty(fbxPath)) return null;
            fbxPath = fbxPath.Replace('\\', '/');
            if (!fbxPath.StartsWith(C3D.ModelsRoot + "/") || !fbxPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) return null;
            string[] parts = fbxPath.Split('/');
            if (parts.Length < 5) return null;
            var e = new ModelEntry
            {
                asset = Path.GetFileNameWithoutExtension(fbxPath),
                category = parts[2],
                folder = Path.GetDirectoryName(fbxPath).Replace('\\', '/'),
                fbxPath = fbxPath,
            };
            e.jsonPath = e.folder + "/" + e.asset + ".json";
            if (File.Exists(e.jsonPath))
            {
                try
                {
                    string text = File.ReadAllText(e.jsonPath);
                    e.manifest = JsonUtility.FromJson<Manifest>(text);
                    e.hasArmature = !NoArmature.IsMatch(text);
                    Match d = Dims.Match(text);
                    if (d.Success)
                        foreach (Match t in Triple.Matches(d.Groups[1].Value))
                            if (float.TryParse(t.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float h))
                                e.heightMeters = Mathf.Max(e.heightMeters, h);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[Fire Game 3D] could not read {e.jsonPath}: {ex.Message}");
                }
            }
            return e;
        }

        public static ModelEntry Get(string key)   // "Characters/Player"
        {
            string[] p = key.Split('/');
            if (p.Length != 2) return null;
            string fbx = $"{C3D.ModelsRoot}/{p[0]}/{p[1]}/{p[1]}.fbx";
            return File.Exists(fbx) ? FromFbx(fbx) : null;
        }

        public static List<ModelEntry> All()
        {
            var list = new List<ModelEntry>();
            if (!Directory.Exists(C3D.ModelsRoot)) return list;
            foreach (string cat in Directory.GetDirectories(C3D.ModelsRoot).OrderBy(x => x))
                foreach (string dir in Directory.GetDirectories(cat).OrderBy(x => x))
                {
                    string asset = Path.GetFileName(dir);
                    string fbx = (dir + "/" + asset + ".fbx").Replace('\\', '/');
                    if (File.Exists(fbx)) list.Add(FromFbx(fbx));
                }
            return list;
        }
    }

    /// <summary>Clip-name helper: strips an old direction prefix (se_, ne_, ...) from a state name.</summary>
    internal static class ClipNames
    {
        static readonly Regex DirPrefix = new Regex("^(se|ne|sw|nw|s|n|e|w)_", RegexOptions.IgnoreCase);
        public static string StripDirection(string n) => DirPrefix.Replace(n, "");
    }
}
