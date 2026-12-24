using UnityEngine;

// Victim-side reactor: spawns the contact VFX for hits this entity takes, picked by
// what this entity is made of (HitEffect), not by which weapon struck — a punch to a
// tree looks the same as an axe to a tree. Sits on the entity
// root next to Health/Knockback; Hurtbox fans landed hits out to every IHitReactor
// there, so melee strikes and projectiles both arrive with no extra wiring.
// 3D: the VFX is a 3D effect prefab (HitSpark_*, BloodHit). It spawns at the contact
// point, or -- atSpriteCentre -- at the middle of the model. Spawned unrotated, unless the HitEffect is alignToHit
// (a blood spray): then its +Z is turned along the hit, away from the attacker.
// sortWithBody parents it to the entity so it rides along with knockback (depth
// sorting itself is automatic in 3D).
public class SurfaceHitEffect : MonoBehaviour, IHitReactor
{
    public HitEffect hitEffect;

    [Tooltip("The body's renderers: where an atSpriteCentre effect spawns (their centre). " +
             "Empty = the model's renderers " +
             "(ModelRig.Renderers, else every mesh renderer under this object).")]
    public Renderer[] bodySprites;

    void Awake()
    {
        if (bodySprites == null || bodySprites.Length == 0 || !HasMesh(bodySprites))
        {
            ModelRig rig = GetComponent<ModelRig>();
            Renderer[] source = rig != null && rig.Renderers != null && rig.Renderers.Length > 0
                ? rig.Renderers
                : GetComponentsInChildren<Renderer>(true);
            var list = new System.Collections.Generic.List<Renderer>();
            foreach (Renderer r in source)
                if (r is MeshRenderer || r is SkinnedMeshRenderer) list.Add(r);
            bodySprites = list.ToArray();
        }
    }

    static bool HasMesh(Renderer[] rs)
    {
        foreach (Renderer r in rs)
            if (r is MeshRenderer || r is SkinnedMeshRenderer) return true;
        return false;
    }

    public void OnHit(in HitInfo hit)
    {
        if (hitEffect == null) return;

        if (hitEffect.effectPrefab != null)
        {
            Quaternion rot = hitEffect.alignToHit && hit.direction != Vector2.zero
                ? Ground.FacingRotation(hit.direction)
                : Quaternion.identity;
            GameObject fx = Instantiate(hitEffect.effectPrefab, SpawnPoint(hit), rot);
            if (hitEffect.sortWithBody) fx.transform.SetParent(transform, true);
        }
    }

    // The middle of the model as it stands right now, else the contact point.
    Vector3 SpawnPoint(in HitInfo hit) =>
        hitEffect.atSpriteCentre && TryBodyBounds(out Bounds art) ? art.center : hit.point;

    bool TryBodyBounds(out Bounds bounds)
    {
        bounds = default;
        bool any = false;
        foreach (Renderer r in bodySprites)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (!any) { bounds = r.bounds; any = true; }
            else bounds.Encapsulate(r.bounds);
        }
        return any;
    }
}
