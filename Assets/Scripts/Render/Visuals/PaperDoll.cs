using System;
using UnityEngine;

// Shows worn equipment on the body. 3D: for every EquipSlot whose worn item has a 3D
// model, a visual-only copy of that model hangs off a rig bone (slotBones, by slot:
// Head -> "head", Chest -> "chest", Bag -> "hips", ...) through a BoneSocket, posed in
// model space (x right, y up, z forward) at slotOffsets / slotRotations. Redrawn
// whenever Equipment changes; an empty slot (or a bone the rig doesn't have) shows
// nothing. The worn item itself stays an inactive child of the player (Equipment).
// Slots listed in slotBodyMeshes use a gear mesh that ships inside the character FBX
// instead (skinned to the same rig, so it deforms with the animation): that child
// object is hidden while the slot is empty and shown while anything is worn there.
[DefaultExecutionOrder(200)] // after ModelRig turns the model (LateUpdate)
[RequireComponent(typeof(Equipment))]
public class PaperDoll : MonoBehaviour
{
    [Header("3D (per slot, in EquipSlot order: Head, Chest, Legs, Ring, Amulet, Bag)")]
    [Tooltip("Rig bone each slot's model follows. Empty = the slot isn't drawn.")]
    [SerializeField] string[] slotBones = { "head", "chest", "hips", "", "chest", "hips" };

    [Tooltip("Offset from the bone, model space in world units (y up, z forward).")]
    [SerializeField] Vector3[] slotOffsets =
    {
        new(0f, 0.15f, 0f),      // helmet: up to brow height (rim at 1.40 m)
        Vector3.zero,
        Vector3.zero,
        Vector3.zero,
        new(0f, 0.02f, 0.06f),
        new(0.08f, 0.02f, -0.07f), // bag: on the belt, back right
    };

    [Tooltip("Model-space rotation (euler) of each slot's model. Item models face -Y in " +
             "Blender, which imports as +Z (the body's forward), so zero usually fits.")]
    [SerializeField] Vector3[] slotRotations = new Vector3[6];

    [Tooltip("Gear mesh inside the character model, per slot (EquipSlot order). When the " +
             "model has a child with this name, it is shown instead of a copied item model.")]
    [SerializeField] string[] slotBodyMeshes = { "", "", "Player_Pants", "", "", "" };

    Equipment equipment;
    ModelRig rig;
    BoneSocket[] sockets;
    Transform[] copies;
    GameObject[] sources;
    GameObject[] bodyMeshes;

    void Awake()
    {
        equipment = GetComponent<Equipment>();
        rig = GetComponent<ModelRig>();

        int n = Enum.GetValues(typeof(EquipSlot)).Length;
        sockets = new BoneSocket[n];
        copies = new Transform[n];
        sources = new GameObject[n];
        bodyMeshes = new GameObject[n];
        for (int i = 0; i < n; i++)
        {
            sockets[i] = new BoneSocket(rig, i < slotBones.Length ? slotBones[i] : null);
            string mesh = i < slotBodyMeshes.Length ? slotBodyMeshes[i] : null;
            if (string.IsNullOrEmpty(mesh)) continue;
            Transform t = FindDeep(transform, mesh);
            if (t == null) continue;
            bodyMeshes[i] = t.gameObject;
            t.gameObject.SetActive(false);
        }
    }

    static Transform FindDeep(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    void OnEnable() { equipment.Changed += Refresh; Refresh(); }
    void OnDisable() => equipment.Changed -= Refresh;

    void Refresh()
    {
        if (copies == null) return;
        for (int i = 0; i < copies.Length; i++)
        {
            if (bodyMeshes[i] != null)
            {
                bodyMeshes[i].SetActive(equipment.Worn((EquipSlot)i) != null);
                continue;
            }
            GameObject worn = sockets[i].Valid ? equipment.Worn((EquipSlot)i) : null;
            if (worn == sources[i] && (worn == null || copies[i] != null)) continue;
            if (copies[i] != null) Destroy(copies[i].gameObject);
            copies[i] = null;
            sources[i] = worn;
            if (worn == null) continue;
            GameObject clone = RenderUtil.CloneModel(worn, transform, $"Gear_{(EquipSlot)i}");
            if (clone != null) copies[i] = clone.transform;
        }
        LateUpdate();
    }

    void LateUpdate()
    {
        if (copies == null) return;
        for (int i = 0; i < copies.Length; i++)
        {
            if (copies[i] == null) continue;
            Vector3 offset = i < slotOffsets.Length ? slotOffsets[i] : Vector3.zero;
            Vector3 euler = i < slotRotations.Length ? slotRotations[i] : Vector3.zero;
            sockets[i].Place(copies[i], offset, Quaternion.Euler(euler));
        }
    }
}
