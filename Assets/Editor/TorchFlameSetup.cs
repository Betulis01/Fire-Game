using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Tools > Fire Game 3D > Set Up Torch Flames
// Gives each torch prefab its separate, always-upright flame:
//   <torch root>
//     Model            the torch (stick + head; its "fire_anchor" bone marks the tip)
//     Fire             FireRender (flicker / fuel stages) + FireUpright (rides fire_anchor, never tilts)
//       Flame          the flame model (Models/Effects/<Torch>Flame), its Animator playing "burn"
// Safe to run again: the Fire child is rebuilt, FireRender's settings are kept.
public static class TorchFlameSetup
{
    static readonly (string prefab, string flame)[] Torches =
    {
        ("Assets/Prefabs/Tools/Torch.prefab", "Assets/Models/Effects/TorchFlame/TorchFlame.fbx"),
        ("Assets/Prefabs/Tools/Sap Torch.prefab", "Assets/Models/Effects/SapTorchFlame/SapTorchFlame.fbx"),
    };

    [MenuItem("Tools/Fire Game 3D/Set Up Torch Flames")]
    static void Run()
    {
        int done = 0;
        foreach (var (prefabPath, flamePath) in Torches)
        {
            var flameAsset = AssetDatabase.LoadAssetAtPath<GameObject>(flamePath);
            if (flameAsset == null) { Debug.LogError($"[Torch flames] Missing flame model {flamePath}"); continue; }
            AnimatorController controller = ControllerFor(flamePath);

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                Transform fire = root.transform.Find("Fire");
                if (fire == null)
                {
                    fire = new GameObject("Fire").transform;
                    fire.SetParent(root.transform, false);
                }
                for (int i = fire.childCount - 1; i >= 0; i--) Object.DestroyImmediate(fire.GetChild(i).gameObject);

                var flame = (GameObject)PrefabUtility.InstantiatePrefab(flameAsset, fire);
                flame.name = "Flame";
                flame.transform.localPosition = Vector3.zero;
                flame.transform.localRotation = Quaternion.identity;
                flame.transform.localScale = Vector3.one;
                Animator anim = flame.GetComponent<Animator>();
                if (anim == null) anim = flame.AddComponent<Animator>();
                anim.runtimeAnimatorController = controller;
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                // FireRender lives on Fire (move it there from the root, keeping its settings)
                FireRender render = fire.GetComponent<FireRender>();
                FireRender onRoot = root.GetComponent<FireRender>();
                if (render == null)
                {
                    render = fire.gameObject.AddComponent<FireRender>();
                    if (onRoot != null) EditorUtility.CopySerialized(onRoot, render);
                }
                if (onRoot != null) Object.DestroyImmediate(onRoot);
                var so = new SerializedObject(render);
                so.FindProperty("animator").objectReferenceValue = anim;
                so.ApplyModifiedPropertiesWithoutUndo();

                if (fire.GetComponent<FireUpright>() == null) fire.gameObject.AddComponent<FireUpright>();

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                done++;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        Debug.Log($"[Torch flames] Set up {done} torch prefab(s).");
    }

    // <Flame>.controller next to the model: one looping "burn" state.
    static AnimatorController ControllerFor(string fbxPath)
    {
        string path = System.IO.Path.ChangeExtension(fbxPath, ".controller");
        var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (existing != null) return existing;
        AnimationClip burn = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<AnimationClip>()
            .FirstOrDefault(c => !c.name.StartsWith("__preview__") && c.name.EndsWith("burn"));
        var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
        AnimatorState state = controller.layers[0].stateMachine.AddState("burn");
        state.motion = burn;
        controller.layers[0].stateMachine.defaultState = state;
        return controller;
    }
}
