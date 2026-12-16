using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;


namespace FireGame3D.EditorTools
{
    /// <summary>Shared constants, logging and reflection helpers of the 3D converter.</summary>
    internal static class C3D
    {
        public const string Menu = "Tools/Fire Game 3D/";
        public const string ModelsRoot = "Assets/Models";
        public const float ModelScale = 0.5f;               // Blender 1 m -> 0.5 units (player 1.77 m -> 0.88)
        public const string GroundLayerName = "Ground";
        public const int GroundLayerIndex = 13;
        public const string Effects3DFolder = "Assets/Prefabs/Effects/3D";
        public const string SettingsFolder = "Assets/Settings/URP3D";
        public const string LedgerPath = "ProjectSettings/FireGame3DConversion.txt";

        // ----- logging ---------------------------------------------------------------------------
        public sealed class Log
        {
            readonly string title;
            readonly StringBuilder sb = new StringBuilder();
            public int Warnings { get; private set; }
            public int Errors { get; private set; }
            readonly Dictionary<string, int> counters = new Dictionary<string, int>();

            public Log(string title) { this.title = title; }
            public void Info(string m) => sb.AppendLine("  " + m);
            public void Warn(string m) { Warnings++; sb.AppendLine("  [WARN] " + m); }
            public void Error(string m) { Errors++; sb.AppendLine("  [ERROR] " + m); }
            public void Count(string key, int n = 1) { counters.TryGetValue(key, out int v); counters[key] = v + n; }

            public string Flush()
            {
                var head = new StringBuilder();
                head.AppendLine($"[Fire Game 3D] {title}: {Errors} error(s), {Warnings} warning(s)");
                foreach (var kv in counters.OrderBy(k => k.Key)) head.AppendLine($"  {kv.Key}: {kv.Value}");
                string all = head + sb.ToString();
                try
                {
                    Directory.CreateDirectory("Logs");
                    string file = "Logs/FireGame3D_" + new string(title.Where(char.IsLetterOrDigit).ToArray()) + ".log";
                    File.WriteAllText(file, all);
                    head.AppendLine("  full log: " + Path.GetFullPath(file));
                }
                catch (Exception) { /* logging must never break a step */ }
                string shown = head + (sb.Length > 12000 ? sb.ToString(0, 12000) + "\n  ... (truncated, see log file)" : sb.ToString());
                if (Errors > 0) Debug.LogError(shown);
                else if (Warnings > 0) Debug.LogWarning(shown);
                else Debug.Log(shown);
                return all;
            }
        }

        // ----- types -----------------------------------------------------------------------------
        static Dictionary<string, Type> _typeCache;

        /// <summary>Component type by simple class name (any assembly), or null.</summary>
        public static Type ComponentType(string simpleName)
        {
            if (_typeCache == null)
            {
                _typeCache = new Dictionary<string, Type>();
                foreach (Type t in TypeCache.GetTypesDerivedFrom<Component>())
                    if (!_typeCache.ContainsKey(t.Name)) _typeCache[t.Name] = t;
            }
            return _typeCache.TryGetValue(simpleName, out Type r) ? r : null;
        }

        public static bool Is(Component c, string simpleTypeName)
        {
            if (c == null) return false;
            for (Type t = c.GetType(); t != null && t != typeof(Component); t = t.BaseType)
                if (t.Name == simpleTypeName) return true;
            return false;
        }

        public static Component Find(GameObject go, string simpleTypeName) =>
            go.GetComponents<Component>().FirstOrDefault(c => Is(c, simpleTypeName));

        public static IEnumerable<Component> FindAll(GameObject root, string simpleTypeName) =>
            root.GetComponentsInChildren<Component>(true).Where(c => Is(c, simpleTypeName));

        public static Component RequiredBy(Component c)
        {
            Type ct = c.GetType();
            foreach (Component other in c.GetComponents<Component>())
            {
                if (other == null || other == c) continue;
                foreach (RequireComponent rc in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                {
                    foreach (Type req in new[] { rc.m_Type0, rc.m_Type1, rc.m_Type2 })
                    {
                        if (req == null || !req.IsAssignableFrom(ct)) continue;
                        // satisfied by another component of the same kind? then c is not needed
                        bool other2 = c.GetComponents(req).Any(x => x != c);
                        if (!other2) return other;
                    }
                }
            }
            return null;
        }

        public static bool TypeRequires(Type host, Type needed)
        {
            foreach (RequireComponent rc in host.GetCustomAttributes(typeof(RequireComponent), true))
                foreach (Type req in new[] { rc.m_Type0, rc.m_Type1, rc.m_Type2 })
                    if (req != null && req.IsAssignableFrom(needed)) return true;
            return false;
        }

        /// <summary>Destroys components, dependents first (multi-pass). Components that cannot go
        /// (still required, or part of a prefab instance that refuses removal) are disabled instead.</summary>
        public static int RemoveComponents(List<Component> list, Log log, string ctx)
        {
            int removed = 0;
            bool progress = true;
            while (list.Count > 0 && progress)
            {
                progress = false;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    Component c = list[i];
                    if (c == null) { list.RemoveAt(i); continue; }
                    if (RequiredBy(c) != null) continue;
                    string name = c.GetType().Name;
                    try
                    {
                        Object.DestroyImmediate(c, true);
                        removed++;
                        log.Count("components removed: " + name);
                    }
                    catch (Exception e)
                    {
                        Disable(c);
                        log.Warn($"{ctx}: could not remove {name} ({e.Message.Split('\n')[0]}), disabled it instead");
                    }
                    list.RemoveAt(i);
                    progress = true;
                }
            }
            foreach (Component c in list)
            {
                if (c == null) continue;
                Component by = RequiredBy(c);
                Disable(c);
                log.Warn($"{ctx}: kept {c.GetType().Name} on '{c.gameObject.name}' (required by {(by != null ? by.GetType().Name : "?")}); disabled");
            }
            return removed;
        }

        public static void Disable(Component c)
        {
            if (c is Behaviour b) b.enabled = false;
            else if (c is Renderer r) r.enabled = false;
            else if (c is Collider col) col.enabled = false;
            else if (c is Collider2D col2) col2.enabled = false;
        }

        // ----- serialized fields -----------------------------------------------------------------
        public static FieldInfo FindField(Type t, string name)
        {
            for (; t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (f != null) return f;
            }
            return null;
        }

        static Type ElementType(Type t)
        {
            if (t == null) return null;
            if (t.IsArray) return t.GetElementType();
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) return t.GetGenericArguments()[0];
            return null;
        }

        /// <summary>Declared type of the field behind a SerializedProperty path (handles arrays/lists/nesting).</summary>
        public static Type FieldTypeOf(Type host, string propertyPath)
        {
            Type t = host;
            string[] parts = propertyPath.Split('.');
            for (int i = 0; i < parts.Length; i++)
            {
                if (t == null) return null;
                if (parts[i] == "Array" && i + 1 < parts.Length && parts[i + 1].StartsWith("data["))
                {
                    t = ElementType(t);
                    i++;
                    continue;
                }
                FieldInfo f = FindField(t, parts[i]);
                if (f == null) return null;
                t = f.FieldType;
            }
            return t;
        }

        /// <summary>Does the component's class declare any field of (or holding) the given type?</summary>
        public static bool DeclaresFieldOf(Type host, Type wanted)
        {
            for (Type t = host; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    Type ft = f.FieldType;
                    if (wanted.IsAssignableFrom(ft)) return true;
                    Type et = ElementType(ft);
                    if (et != null && wanted.IsAssignableFrom(et)) return true;
                }
            return false;
        }

        /// <summary>Sets a serialized object reference if the property exists and its field type accepts the value.</summary>
        public static bool SetRef(Component c, string prop, Object value, bool onlyIfNull = false)
        {
            if (c == null) return false;
            var so = new SerializedObject(c);
            SerializedProperty p = so.FindProperty(prop);
            if (p == null || p.propertyType != SerializedPropertyType.ObjectReference) return false;
            if (onlyIfNull && p.objectReferenceValue != null) return false;
            if (value != null)
            {
                Type ft = FieldTypeOf(c.GetType(), prop);
                if (ft != null && !ft.IsInstanceOfType(value)) return false;
            }
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        public static bool SetFloat(Component c, string prop, float v)
        {
            if (c == null) return false;
            var so = new SerializedObject(c);
            SerializedProperty p = so.FindProperty(prop);
            if (p == null) return false;
            if (p.propertyType == SerializedPropertyType.Float) p.floatValue = v;
            else if (p.propertyType == SerializedPropertyType.Integer) p.intValue = Mathf.RoundToInt(v);
            else return false;
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        public static bool SetBool(Component c, string prop, bool v)
        {
            if (c == null) return false;
            var so = new SerializedObject(c);
            SerializedProperty p = so.FindProperty(prop);
            if (p == null || p.propertyType != SerializedPropertyType.Boolean) return false;
            p.boolValue = v;
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        public static bool SetVector3(Component c, string prop, Vector3 v)
        {
            if (c == null) return false;
            var so = new SerializedObject(c);
            SerializedProperty p = so.FindProperty(prop);
            if (p == null || p.propertyType != SerializedPropertyType.Vector3) return false;
            p.vector3Value = v;
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        public static bool SetObjectArray(Component c, string prop, IList<Object> values)
        {
            if (c == null) return false;
            var so = new SerializedObject(c);
            SerializedProperty p = so.FindProperty(prop);
            if (p == null || !p.isArray) return false;
            p.arraySize = values.Count;
            for (int i = 0; i < values.Count; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        public static Object GetRef(Component c, string prop)
        {
            if (c == null) return null;
            var so = new SerializedObject(c);
            SerializedProperty p = so.FindProperty(prop);
            return p != null && p.propertyType == SerializedPropertyType.ObjectReference ? p.objectReferenceValue : null;
        }

        public static bool TryGetVector2(Component c, string prop, out Vector2 v)
        {
            v = default;
            if (c == null) return false;
            var so = new SerializedObject(c);
            SerializedProperty p = so.FindProperty(prop);
            if (p == null || p.propertyType != SerializedPropertyType.Vector2) return false;
            v = p.vector2Value;
            return true;
        }

        public static object GetMember(object o, string name)
        {
            if (o == null) return null;
            Type t = o.GetType();
            PropertyInfo pi = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            if (pi != null && pi.CanRead) { try { return pi.GetValue(o); } catch (Exception) { return null; } }
            FieldInfo fi = FindField(t, name);
            return fi != null ? fi.GetValue(o) : null;
        }

        // ----- hierarchy -------------------------------------------------------------------------
        public static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform r = FindDeep(root.GetChild(i), name);
                if (r != null) return r;
            }
            return null;
        }

        public static bool IsUnder(Transform t, Transform ancestor)
        {
            for (; t != null; t = t.parent) if (t == ancestor) return true;
            return false;
        }

        /// <summary>Is this object part of an imported 3D model instance (Assets/Models/**)?</summary>
        public static bool IsModelPart(GameObject go)
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(go)) return false;
            string p = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go);
            return !string.IsNullOrEmpty(p) && p.StartsWith(ModelsRoot + "/");
        }

        public static bool IsSpriteSourcePath(string p)
        {
            if (string.IsNullOrEmpty(p)) return false;
            p = p.ToLowerInvariant();
            return p.EndsWith(".aseprite") || p.EndsWith(".ase") || p.EndsWith(".psb") || p.EndsWith(".psd") || p.EndsWith(".png");
        }

        public static Bounds? RendererBounds(GameObject go)
        {
            Bounds? b = null;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                if (b == null) b = r.bounds;
                else { Bounds x = b.Value; x.Encapsulate(r.bounds); b = x; }
            }
            return b;
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // ----- ledger (prefabs whose transforms were already converted) ---------------------------
        public static HashSet<string> LoadLedger()
        {
            var set = new HashSet<string>();
            if (File.Exists(LedgerPath))
                foreach (string line in File.ReadAllLines(LedgerPath))
                {
                    string g = line.Split(' ')[0].Trim();
                    if (g.Length > 0 && !g.StartsWith("#")) set.Add(g);
                }
            return set;
        }

        public static void AppendLedger(string guid, string path)
        {
            if (!File.Exists(LedgerPath))
                File.WriteAllText(LedgerPath, "# Fire Game 3D converter: prefabs already converted to 3D (guid path). Delete a line to reconvert that prefab's transforms.\n");
            File.AppendAllText(LedgerPath, guid + " " + path + "\n");
        }
    }
}
