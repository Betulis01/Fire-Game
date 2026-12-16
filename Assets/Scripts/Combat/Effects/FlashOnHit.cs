using System.Collections.Generic;
using UnityEngine;

// Victim-side reactor: flashes the entity's model white for a split second whenever
// it takes a hit. Hurtbox discovers it through IHitReactor, so it needs no wiring into
// the hit pipeline. 3D: the flash is a MaterialPropertyBlock override of every model
// renderer's _BaseColor and _EmissionColor (URP Lit/Unlit), so the shared materials
// are never touched; each material slot is restored to its own colours afterwards.
// (A white base colour only tints the texture; the emission is what lifts it to
// white, so the models' materials should have Emission enabled.)
public class FlashOnHit : MonoBehaviour, IHitReactor
{
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    [Tooltip("How long the model stays white, in seconds.")]
    [SerializeField] float duration = 0.07f;

    [Tooltip("Renderer to flash. Empty = every renderer of the model (ModelRig.Renderers, " +
             "else all renderers under this object).")]
    [SerializeField] Renderer target;

    [Tooltip("Colour the model flashes (base colour and emission).")]
    [SerializeField] Color flashColor = Color.white;

    [Tooltip("Emission intensity of the flash (HDR multiplier on flashColor).")]
    [SerializeField] float emissionIntensity = 1.5f;

    Renderer[] renderers;
    MaterialPropertyBlock block;
    float elapsed;
    bool flashing;

    void Awake() => block = new MaterialPropertyBlock();

    void CollectRenderers()
    {
        var list = new List<Renderer>();
        if (target != null) list.Add(target);
        else
        {
            ModelRig rig = GetComponentInParent<ModelRig>();
            Renderer[] source = rig != null && rig.Renderers != null && rig.Renderers.Length > 0
                ? rig.Renderers
                : GetComponentsInChildren<Renderer>(true);
            foreach (Renderer r in source)
                if (r != null && (r is MeshRenderer || r is SkinnedMeshRenderer)) list.Add(r);
        }
        renderers = list.ToArray();
    }

    public void OnHit(in HitInfo hit)
    {
        if (renderers == null) CollectRenderers();
        if (renderers.Length == 0) return;
        Apply(true);
        elapsed = 0f;
        flashing = true;
    }

    void Update()
    {
        if (!flashing) return;
        elapsed += Time.deltaTime;
        if (elapsed < duration) return;
        Apply(false);
        flashing = false;
    }

    void OnDisable()
    {
        if (!flashing) return;
        Apply(false);
        flashing = false;
    }

    // Flash on: the flash colours; off: each material slot's own colours again.
    void Apply(bool on)
    {
        Color emission = flashColor * emissionIntensity;
        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null) continue;
                r.GetPropertyBlock(block, i);
                if (m.HasProperty(BaseColorId)) block.SetColor(BaseColorId, on ? flashColor : m.GetColor(BaseColorId));
                if (m.HasProperty(EmissionColorId)) block.SetColor(EmissionColorId, on ? emission : m.GetColor(EmissionColorId));
                r.SetPropertyBlock(block, i);
            }
        }
    }
}
