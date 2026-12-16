using UnityEngine;

// A flat arrow lying on the ground (XZ, y = GroundQuad.Height) that orbits the player on the circle of the next attack's
// reach, pointing where the player is aiming. It reads the same aim source as a real
// swing (UserInput.AimDirection from the swing origin) and asks WeaponUse which hand
// that swing would use, so it lands exactly on where an attack would. Shown only in
// combat (the player's CombatState); hidden when that hand can't attack (e.g. it
// holds wood) or the game isn't actually playing.
public class AimIndicator : MonoBehaviour
{
    [Tooltip("Hands to read held weapons (and their Tool.range) from.")]
    public Hands hands;

    [Tooltip("Swing origin to orbit around — the same point WeaponUse strikes from.")]
    public Transform aimOrigin;

    [Tooltip("Camera for mouse aim. Defaults to Camera.main.")]
    public Camera cam;

    [Tooltip("The arrow's renderer. Toggled on/off with weapon/state. Empty = a flat ground quad built at runtime.")]
    public Renderer arrow;

    [Tooltip("Arrow art drawn flat on the ground. Empty = a small procedural arrowhead.")]
    public Sprite arrowSprite;

    [Tooltip("Optional material for the ground arrow (unlit, transparent). Defaults to Sprites/Default.")]
    public Material arrowMaterial;

    [Tooltip("Degrees added so the sprite's drawn forward aligns with the aim (+X). " +
             "Arrow art pointing right = 0, up = -90.")]
    public float spriteAngleOffset = 0f;

    WeaponUse weaponUse;   // resolves which hand the next attack would use
    CombatState combat;    // the arrow is a combat aid; null = always eligible
    ActiveSkillSlots skills;   // an armed (or mid-cast) aimed spell takes over the reach

    void Awake()
    {
        if (cam == null) cam = Camera.main;
        BuildArrow();
        if (hands != null)
        {
            weaponUse = hands.GetComponent<WeaponUse>();
            combat = hands.GetComponent<CombatState>();
            skills = hands.GetComponent<ActiveSkillSlots>();
        }

        // Detach from the player so its model's rotation/scale can't tilt the flat arrow.
        // We already follow the player by world position each frame, so no parent needed.
        transform.SetParent(null, true);
    }

    // Builds the arrow as a flat ground quad on a child of this object (which only yaws around +Y).
    void BuildArrow()
    {
        if (arrow != null) return;   // a real 3D renderer was assigned

        Mesh mesh;
        Texture tex;
        if (arrowSprite != null)
        {
            mesh = GroundQuad.SpriteQuad(arrowSprite);
            tex = arrowSprite.texture;
            arrowLength = arrowSprite.bounds.size.y;
        }
        else
        {
            // procedural arrowhead pointing +X, pivot at its centre
            const int w = 7, h = 9;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (Mathf.Abs(y - h / 2) <= (w - 1 - x) * (h / 2) / (float)(w - 1))
                        px[y * w + x] = new Color32(255, 214, 64, 220);
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            t.SetPixels32(px);
            t.Apply(false, true);
            tex = generatedTex = t;
            mesh = GroundQuad.TextureQuad(w, h, new Vector2(0.5f, 0.5f), 32f);
            arrowLength = w / 32f;
        }

        MeshRenderer mr = GroundQuad.Create("Aim Arrow", out MeshFilter mf, transform);
        mf.sharedMesh = generatedMesh = mesh;
        mr.sharedMaterial = generatedMat = GroundQuad.MakeMaterial(tex, arrowMaterial);
        arrow = mr;
    }

    float arrowLength;
    Mesh generatedMesh;
    Material generatedMat;
    Texture2D generatedTex;

    void OnDestroy()
    {
        if (generatedMesh != null) Destroy(generatedMesh);
        if (generatedMat != null) Destroy(generatedMat);
        if (generatedTex != null) Destroy(generatedTex);
    }

    void LateUpdate()
    {
        // Visible only in combat (or aiming a spell, which is deliberate), holding a
        // real weapon, and actively playing.
        bool aimingSpell = TrySpellRange(out float range);
        bool armed = aimingSpell || TryActiveRange(out range);
        bool playing = GameStateManager.Instance == null
                       || GameStateManager.Instance.State == GameState.Playing;
        bool fighting = aimingSpell || combat == null || combat.InCombat;
        if (!armed || !playing || !fighting)
        {
            if (arrow != null && arrow.enabled) arrow.enabled = false;
            return;
        }
        if (arrow != null && !arrow.enabled) arrow.enabled = true;

        // Pull the orbit in by the arrow's length so its tip (not its centre) sits on the
        // strike rim rather than overshooting it.
        range -= arrowLength * Mathf.Abs(transform.lossyScale.x);

        if (UserInput.Instance == null) return;
        if (cam == null) cam = Camera.main;
        Vector2 origin = aimOrigin != null ? aimOrigin.GroundPos() : transform.GroundPos();
        Vector2 dir = UserInput.Instance.AimDirection(origin, cam);
        float angle = Ground.Angle(dir);

        // flat on the ground plane, yawed so the art's +X points along the aim
        transform.SetPositionAndRotation((origin + dir * range).ToWorld(GroundQuad.Height),
                                         Ground.GroundAngleToRotation(angle + spriteAngleOffset));
    }

    // Reach of the hand that's swinging right now (WeaponUse's pending swing), or
    // the larger reach of the two hands when idle -- each hand has its own button,
    // so there's no single "next" hand. Measured to the FURTHEST point of the strike:
    // the strike cone's range (after the player's IStrikeModifiers) for melee, or
    // RangedWeapon.GetRange (live charge fraction lerped toward chargedRange) for a
    // bow. ActiveItem is the held item or the default fists when empty, so bare hands
    // count (fists are a Tool). Returns false when that hand can't swing (it holds a
    // non-tool, e.g. wood).
    // The reach of an aimed spell that's armed or mid-cast (ActiveSkillSlots.TryGetAiming).
    bool TrySpellRange(out float range)
    {
        range = 0f;
        if (skills == null || !skills.TryGetAiming(out ActiveSkill skill, out HandSide side)) return false;
        if (!skill.TryGetAim(side, out SkillAim aim)) return false;
        range = aim.range;
        return true;
    }

    bool TryActiveRange(out float range)
    {
        range = 0f;
        if (hands == null) return false;
        if (weaponUse != null && weaponUse.TryGetPendingSide(out HandSide swinging))
            return Consider(swinging, ref range);

        bool any = Consider(HandSide.Left, ref range);
        any |= Consider(HandSide.Right, ref range);
        return any;
    }

    bool Consider(HandSide side, ref float range)
    {
        GameObject item = hands.ActiveItem(side);
        if (item != null && item.TryGetComponent(out Tool tool))
        {
            float reach = weaponUse != null ? weaponUse.GetStrike(tool, false).range : tool.range;
            if (item.TryGetComponent(out RangedWeapon ranged))
            {
                float chargeFraction = weaponUse != null ? weaponUse.ChargeProgress : 0f;
                reach = ranged.GetRange(chargeFraction, tool.range);
            }
            range = Mathf.Max(range, reach);
            return true;
        }
        return false;
    }
}
