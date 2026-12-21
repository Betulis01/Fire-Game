using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Tools/Chests/Build Chest Prefabs: builds the two storage chests from their imported
// models (Models/Stations/ChestSmall, ChestBig): an animator controller for the lid, the
// open / close sound events, the prefab (model, interact zone, solid body, Chest, audio),
// its item definition and icon, and a Placeable recipe at the workbench. Safe to re-run:
// it rebuilds the controllers and prefabs in place and never duplicates the recipes or
// sounds. Tune the numbers in Specs below, then run it again.
public static class ChestSetup
{
    sealed class Spec
    {
        public string name, display;
        public int slots, wood;
        public int contactFrame;   // the closing clip's frame where the lid lands (the model's .json)
    }

    static readonly Spec[] Specs =
    {
        new() { name = "ChestSmall", display = "Small Chest", slots = 6, wood = 4, contactFrame = 13 },
        new() { name = "ChestBig", display = "Big Chest", slots = 10, wood = 8, contactFrame = 16 },
    };

    const float ClipFps = 30f;   // the models' Blender scene rate
    const string SoundFolder = "Assets/Audio/Events/08 Stations and fire";
    const string SoundTemplate = SoundFolder + "/sfx_workbench_open.asset";
    const string PrefabFolder = "Assets/Prefabs/Stations";
    const string RecipeBookPath = "Assets/Prefabs/Recipe Book.asset";
    const string WoodPath = "Assets/Prefabs/Entities/Ground/Scots Pine Wood.asset";

    [MenuItem("Tools/Chests/Build Chest Prefabs")]
    public static void Build()
    {
        SoundEvent open = EnsureSound("sfx_chest_open", "Chest: the lid creaks up as it opens (Chest.LidOpened).", "P1", 2);
        SoundEvent close = EnsureSound("sfx_chest_close", "Chest: the lid thuds down as it lands closed (Chest.LidClosed).", "P1", 2);

        var built = new System.Collections.Generic.List<ItemDefinition>();
        foreach (Spec spec in Specs)
        {
            ItemDefinition def = BuildChest(spec, open, close);
            if (def != null) built.Add(def);
        }

        AssetDatabase.SaveAssets();
        foreach (ItemDefinition def in built) ItemIconRenderer.RenderItem(def);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Chests] Built {built.Count} chest prefab(s) in {PrefabFolder}.");
    }

    static ItemDefinition BuildChest(Spec spec, SoundEvent open, SoundEvent close)
    {
        string fbxPath = $"Assets/Models/Stations/{spec.name}/{spec.name}.fbx";
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbx == null) { Debug.LogError($"[Chests] {fbxPath} isn't imported yet; let Unity finish importing, then run this again."); return null; }

        AnimatorController controller = BuildController(spec, fbxPath);
        if (controller == null) return null;

        // the prefab: root, the model, a solid body, an interact zone
        var root = new GameObject(spec.name);
        try
        {
            var rb = root.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotation;

            var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            Animator animator = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;

            Bounds bounds = BoundsOf(model);

            var body = new GameObject("ColliderArea") { layer = LayerMask.NameToLayer("Collision") };
            body.transform.SetParent(root.transform, false);
            var box = body.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;

            var zone = new GameObject("InteractArea") { layer = LayerMask.NameToLayer("Interactable") };
            zone.transform.SetParent(root.transform, false);
            var capsule = zone.AddComponent<CapsuleCollider>();
            capsule.isTrigger = true;
            capsule.direction = 1;
            capsule.radius = Mathf.Max(bounds.extents.x, bounds.extents.z) + 0.45f;
            capsule.height = 1f;
            capsule.center = new Vector3(bounds.center.x, 0.5f, bounds.center.z);

            var rig = root.AddComponent<ModelRig>();
            rig.model = model.transform;
            rig.turnSpeed = 0f;
            root.AddComponent<WorldItem>();

            var chest = root.AddComponent<Chest>();
            chest.capacity = spec.slots;
            chest.promptText = spec.display;
            chest.promptYOffset = Mathf.Max(0.5f, bounds.max.y + 0.3f);
            var so = new SerializedObject(chest);
            so.FindProperty("closeSoundDelay").floatValue = spec.contactFrame / ClipFps;
            so.ApplyModifiedPropertiesWithoutUndo();

            var audio = root.AddComponent<ChestAudio>();
            audio.open = open;
            audio.close = close;

            string prefabPath = $"{PrefabFolder}/{spec.name}.prefab";
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);

            // the item definition points at the prefab, and the prefab's WorldItem at the definition
            string defPath = $"{PrefabFolder}/{spec.name}.asset";
            var def = AssetDatabase.LoadAssetAtPath<ItemDefinition>(defPath);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<ItemDefinition>();
                AssetDatabase.CreateAsset(def, defPath);
            }
            def.id = spec.name;
            def.displayName = spec.display;
            def.prefab = saved;
            def.size = ItemSize.Small;
            def.handedness = Handedness.OneHanded;
            EditorUtility.SetDirty(def);

            saved.GetComponent<WorldItem>().item = def;
            EditorUtility.SetDirty(saved);
            PrefabUtility.SavePrefabAsset(saved);

            EnsureRecipe(spec, def);
            return def;
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    // The lid: idle_closed (default) -> opening -> idle_open, and closing -> idle_closed.
    // Chest plays "opening" / "closing" by name; nothing else moves it.
    static AnimatorController BuildController(Spec spec, string fbxPath)
    {
        AnimationClip Clip(string name) => AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<AnimationClip>()
            .FirstOrDefault(c => c.name == name || c.name.EndsWith("|" + name));

        AnimationClip closed = Clip("idle_closed"), opening = Clip("opening"), openIdle = Clip("idle_open"), closing = Clip("closing");
        if (closed == null || opening == null || openIdle == null || closing == null)
        {
            Debug.LogError($"[Chests] {spec.name}: the model needs idle_closed, opening, idle_open and closing clips " +
                           "(check its .json lists them and reimport).");
            return null;
        }

        string path = $"Assets/Models/Stations/{spec.name}/{spec.name}.controller";
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(path) != null) AssetDatabase.DeleteAsset(path);
        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(path);
        AnimatorStateMachine machine = controller.layers[0].stateMachine;

        AnimatorState idleClosed = machine.AddState("idle_closed");
        idleClosed.motion = closed;
        AnimatorState idleOpen = machine.AddState("idle_open");
        idleOpen.motion = openIdle;
        AnimatorState opens = machine.AddState("opening");
        opens.motion = opening;
        AnimatorState closes = machine.AddState("closing");
        closes.motion = closing;
        machine.defaultState = idleClosed;

        Settle(opens, idleOpen);
        Settle(closes, idleClosed);
        return controller;
    }

    static void Settle(AnimatorState from, AnimatorState to)
    {
        AnimatorStateTransition t = from.AddTransition(to);
        t.hasExitTime = true;
        t.exitTime = 1f;
        t.duration = 0f;
    }

    static Bounds BoundsOf(GameObject model)
    {
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
        Bounds b = renderers.Length > 0 ? renderers[0].bounds : new Bounds(Vector3.up * 0.25f, Vector3.one * 0.5f);
        foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
        return b;
    }

    static SoundEvent EnsureSound(string name, string brief, string priority, int variants)
    {
        string path = $"{SoundFolder}/{name}.asset";
        var existing = AssetDatabase.LoadAssetAtPath<SoundEvent>(path);
        if (existing != null) return existing;

        // a copy of the workbench's open sound (same mix tier, bus and limits), with no clips yet
        var template = AssetDatabase.LoadAssetAtPath<SoundEvent>(SoundTemplate);
        SoundEvent e = template != null ? Object.Instantiate(template) : ScriptableObject.CreateInstance<SoundEvent>();
        e.name = name;
        e.clips = new AudioClip[0];
        e.brief = brief;
        e.catalogPriority = priority;
        e.catalogSection = "8.6 Chests";
        e.catalogVariants = variants;
        AssetDatabase.CreateAsset(e, path);
        return e;
    }

    static void EnsureRecipe(Spec spec, ItemDefinition output)
    {
        var book = AssetDatabase.LoadAssetAtPath<RecipeBook>(RecipeBookPath);
        var wood = AssetDatabase.LoadAssetAtPath<ItemDefinition>(WoodPath);
        if (book == null || wood == null) { Debug.LogError("[Chests] Recipe book or Wood item not found; recipe not added."); return; }

        var recipes = book.recipes.ToList();
        Recipe recipe = recipes.FirstOrDefault(r => r != null && r.displayName == spec.display);
        if (recipe == null)
        {
            recipe = new Recipe { displayName = spec.display };
            recipes.Add(recipe);
        }
        recipe.ingredients = new[] { new Ingredient { item = wood, amount = spec.wood } };
        recipe.output = output;
        recipe.requiredStation = StationType.Workbench;
        recipe.kind = RecipeKind.Placeable;
        book.recipes = recipes.ToArray();
        EditorUtility.SetDirty(book);
    }
}
