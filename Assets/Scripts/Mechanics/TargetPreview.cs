using System.Collections.Generic;
using UnityEngine;

// Live soft-target preview for the player's melee swings. Every frame it runs the
// same MeleeTargeting query a swing strikes with (including its lunge grace window,
// WeaponUse.SelectWithLunge) and circles the result on the
// ground: the primary in primaryColor, secondaries in secondaryColor. While a swing is armed
// it previews that swing. Idle, each hand has its own button, so it previews the
// Main Hand -- or the Off Hand when only that one would actually damage something
// (axe + pickaxe facing a tree shows the axe). With an aimed spell armed (or mid-cast,
// still choosing its target) and no swing pending, it previews the spell instead
// (ActiveSkill.SelectTargets): the primary is always what the next left click hits.
//
// The primary is sticky: a rival must sit stickyDegrees closer to the aim to take
// over, so near-equal targets don't flicker under mouse jitter. WeaponUse commits a
// swing to Primary at its contact frame. Glancing targets (the weapon can't damage
// them) are struck for feedback but never circled.
[RequireComponent(typeof(WeaponUse))]
public class TargetPreview : MonoBehaviour
{
    [Tooltip("Ring under the target the next left click hits.")]
    [SerializeField] Color primaryColor = new(233f / 255f, 162f / 255f, 75f / 255f, 1f);   // the HUD's ember orange
    [Tooltip("Rings under the other targets a swing would also hit.")]
    [SerializeField] Color secondaryColor = new(233f / 255f, 162f / 255f, 75f / 255f, 0.5f);

    [Tooltip("Degrees closer to the aim a rival must be to take the primary slot " +
             "from the current primary.")]
    [SerializeField] float stickyDegrees = 5f;

    [Header("Target ring")]
    [Tooltip("World units the ring reaches past each side of the target's hurt collider.")]
    [SerializeField] float ringPadding = 0.15f;
    [SerializeField] float minRingWidth = 0.5f;
    [Tooltip("Thickness of the ring line, world units.")]
    [SerializeField] float ringThickness = 0.035f;

    [Tooltip("Corners of the ring: fewer reads more low-poly.")]
    [SerializeField, Range(5, 48)] int ringSides = 10;
    [Tooltip("How far a corner strays from a true circle, as a fraction of the radius.")]
    [SerializeField, Range(0f, 0.3f)] float ringRoughness = 0.08f;

    // The circled primary target's root (and its Hurtbox); null when there is none.
    public GameObject Primary { get; private set; }
    public Hurtbox PrimaryHurtbox { get; private set; }

    // Whether the preview is following an aimed spell (armed, or mid-cast) rather than
    // a swing -- SkillTelegraph draws its shape.
    public bool PreviewingSkill { get; private set; }

    WeaponUse weaponUse;
    ActiveSkillSlots skills;
    readonly List<StrikeTarget> targets = new();
    readonly List<StrikeTarget> otherHand = new();
    readonly List<LineRenderer> rings = new();   // one per shown target, reused
    Material ringMaterial;

    void Awake()
    {
        weaponUse = GetComponent<WeaponUse>();
        skills = GetComponent<ActiveSkillSlots>();
    }

    void OnDisable()
    {
        targets.Clear();
        Refresh();
    }

    void OnDestroy()
    {
        foreach (LineRenderer ring in rings)
            if (ring != null) Destroy(ring.gameObject);
        if (ringMaterial != null) Destroy(ringMaterial);
    }

    void LateUpdate()
    {
        bool playing = UserInput.Instance != null   // aim needs input; absent mid-reload
                       && (GameStateManager.Instance == null || GameStateManager.Instance.State == GameState.Playing);

        targets.Clear();
        PreviewingSkill = false;
        if (playing)
        {
            if (weaponUse.IsSwingArmed)
            {
                if (weaponUse.TryGetArmedMeleePreview(out MeleeWeapon melee, out Tool tool, out StrikeShape shape, out Vector2 dir))
                    Select(melee, tool, shape, dir, targets);
            }
            else if (skills != null && skills.TryGetAiming(out ActiveSkill skill, out HandSide side))
            {
                PreviewingSkill = true;
                Vector2 aim = UserInput.Instance.AimDirection(weaponUse.Origin, weaponUse.cam != null ? weaponUse.cam : Camera.main);
                skill.SelectTargets(side, aim, Primary, stickyDegrees, targets);
            }
            else
            {
                HandSide first = HandSide.Left;
                PreviewHand(first, targets);
                if (!Damages(targets))
                {
                    PreviewHand(first == HandSide.Left ? HandSide.Right : HandSide.Left, otherHand);
                    if (Damages(otherHand))
                    {
                        targets.Clear();
                        targets.AddRange(otherHand);
                    }
                }
            }
        }

        Refresh();
    }

    void PreviewHand(HandSide side, List<StrikeTarget> into)
    {
        into.Clear();
        if (weaponUse.TryGetHandMeleePreview(side, out MeleeWeapon melee, out Tool tool, out StrikeShape shape, out Vector2 dir))
            Select(melee, tool, shape, dir, into);
    }

    // Through the lunge grace window, so a target the swing would step in to reach is
    // highlighted, with the secondaries it would cleave from where the step lands. A
    // swing that's stepping keeps its target highlighted however the step turns.
    void Select(MeleeWeapon melee, Tool tool, in StrikeShape shape, Vector2 dir, List<StrikeTarget> into)
    {
        GameObject stepping = weaponUse.StepTarget;
        weaponUse.SelectWithLunge(melee, tool, shape, dir, stepping != null ? stepping : Primary,
                                  stepping != null ? float.PositiveInfinity : stickyDegrees, into);
    }

    // Whether the swing would damage its primary (not just glance off it).
    static bool Damages(List<StrikeTarget> result) => result.Count > 0 && !result[0].glancing;

    // Circle this frame's targets, hide the rings left over.
    void Refresh()
    {
        Primary = null;
        PrimaryHurtbox = null;
        int used = 0;

        for (int i = 0; i < targets.Count; i++)
        {
            StrikeTarget t = targets[i];
            if (t.glancing) break;
            if (i == 0)
            {
                Primary = t.hurtbox.Owner;
                PrimaryHurtbox = t.hurtbox;
            }

            if (t.hurtbox.HurtCollider == null || t.hurtbox.Owner == null) continue;
            ShowRing(used++, t.hurtbox, i == 0 ? primaryColor : secondaryColor);
        }

        for (int i = used; i < rings.Count; i++)
            if (rings[i] != null) rings[i].enabled = false;
    }

    // A circle on the ground around the target's feet, sized to its hurt collider.
    void ShowRing(int index, Hurtbox target, Color color)
    {
        if (index == rings.Count) rings.Add(MakeRing());
        LineRenderer ring = rings[index];

        Vector3 size = target.HurtCollider.bounds.size;
        float radius = 0.5f * Mathf.Max(minRingWidth, Mathf.Max(size.x, size.z) + 2f * ringPadding);
        // Uneven corners, seeded by the target so its ring keeps one shape instead of flickering.
        var random = new System.Random(target.GetHashCode());
        float Jitter() => (float)random.NextDouble() * 2f - 1f;
        float turn = Jitter() * Mathf.PI;
        ring.positionCount = ringSides;
        for (int i = 0; i < ringSides; i++)
        {
            float a = turn + (i + Jitter() * 0.2f) * Mathf.PI * 2f / ringSides;
            float r = radius * (1f + Jitter() * ringRoughness);
            ring.SetPosition(i, new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f));
        }

        Vector3 feet = target.Owner.transform.position, normal = Vector3.up;
        if (Ground.TrySample(feet, out RaycastHit hit)) { feet = hit.point; normal = hit.normal; }
        ring.transform.SetPositionAndRotation(feet + normal * GroundQuad.Height, Ground.Tilt(normal) * FlatOnGround);
        ring.widthMultiplier = ringThickness;
        ring.startColor = ring.endColor = color;
        ring.enabled = true;
    }

    // Its local XY plane laid flat.
    static readonly Quaternion FlatOnGround = Quaternion.Euler(90f, 0f, 0f);

    // Unparented; ShowRing lays it on the ground.
    LineRenderer MakeRing()
    {
        if (ringMaterial == null) ringMaterial = GroundQuad.MakeMaterial(Texture2D.whiteTexture);
        var go = new GameObject("Target Ring");
        var ring = go.AddComponent<LineRenderer>();
        ring.sharedMaterial = ringMaterial;
        ring.useWorldSpace = false;
        ring.alignment = LineAlignment.TransformZ;
        ring.loop = true;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.receiveShadows = false;
        return ring;
    }
}
