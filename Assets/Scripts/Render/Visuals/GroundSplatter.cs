using System.Collections.Generic;
using UnityEngine;

// A stain lying flat on the ground (a blood splatter, ...). 3D: on spawn it shows one
// of its decal model variants (decalPrefabs, e.g. Models/Effects/BloodDecal_Ground_A..D,
// spawned as a child; or, with none set, one of the prefab's own child models), with
// a random yaw and a slight size change, so a handful of splats never repeat visibly.
// It is pressed onto the ground under it, along the slope. It stays for good; the oldest
// ones are cleared once more than maxAlive exist.
public class GroundSplatter : MonoBehaviour
{

    [Tooltip("Random size range, as a multiple of the prefab's scale.")]
    [SerializeField] Vector2 scaleRange = new(0.8f, 1.2f);

    [Tooltip("Most splatters in the world at once (all kinds together); the oldest go first.")]
    [Min(1)] [SerializeField] int maxAlive = 150;

    [Header("3D")]
    [Tooltip("Decal models, one picked per splatter (BloodDecal_Ground_A..D). Empty = pick among this prefab's child models.")]
    [SerializeField] GameObject[] decalPrefabs;

    [Tooltip("Height of the decal's origin above the ground (the decal models already float a few mm).")]
    [SerializeField] float groundHeight = 0f;

    static readonly Queue<GroundSplatter> alive = new();

    float yaw;

    void Awake()
    {
        if (decalPrefabs != null && decalPrefabs.Length > 0)
        {
            GameObject pick = decalPrefabs[Random.Range(0, decalPrefabs.Length)];
            if (pick != null)
            {
                GameObject d = Instantiate(pick, transform, false);
                d.transform.localPosition = Vector3.zero;
            }
        }
        else
        {
            var children = new List<GameObject>();
            foreach (Transform c in transform)
                if (c.GetComponentInChildren<Renderer>(true) != null) children.Add(c.gameObject);
            if (children.Count > 1)
            {
                int keep = Random.Range(0, children.Count);
                for (int i = 0; i < children.Count; i++) children[i].SetActive(i == keep);
            }
        }

        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        yaw = Random.Range(0f, 360f);
        transform.localScale *= Random.Range(scaleRange.x, scaleRange.y);
        Settle();

        alive.Enqueue(this);
        while (alive.Count > maxAlive)
        {
            GroundSplatter oldest = alive.Dequeue();
            if (oldest != null) Destroy(oldest.gameObject);
        }
    }

    // Again after the spawner had its chance to move it.
    void Start() => Settle();

    void Settle()
    {
        Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
        if (Ground.TrySample(transform.position, out RaycastHit hit))
            transform.SetPositionAndRotation(hit.point + hit.normal * groundHeight, Ground.Tilt(hit.normal) * turn);
        else transform.rotation = turn;
    }
}
