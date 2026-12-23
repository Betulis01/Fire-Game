using UnityEngine;
using UnityEngine.UI;

// Frost creeping in from the screen edges as warmth runs low (PlayerFrost.Amount).
// A full-screen Image under the rest of the HUD, drawn by FrostOverlay.shader.
[RequireComponent(typeof(Image))]
public class FrostOverlayUI : MonoBehaviour
{
    [SerializeField] HudRoot root;
    [SerializeField] Shader shader;
    [Tooltip("Opacity with the Reduced frost setting on.")]
    [SerializeField, Range(0f, 1f)] float reducedStrength = 0.5f;

    static readonly int AmountId = Shader.PropertyToID("_Amount");
    static readonly int StrengthId = Shader.PropertyToID("_Strength");
    static readonly int AspectId = Shader.PropertyToID("_Aspect");

    Image image;
    Material material;
    PlayerFrost frost;

    void Awake()
    {
        image = GetComponent<Image>();
        image.enabled = false;
        if (shader == null) return;
        material = new Material(shader) { hideFlags = HideFlags.DontSave };
        image.material = material;
    }

    void OnDestroy()
    {
        if (material != null) Destroy(material);
    }

    void LateUpdate()
    {
        if (frost == null && root != null && root.Player != null) frost = root.Player.GetComponent<PlayerFrost>();

        float amount = frost != null && material != null ? frost.Amount : 0f;
        image.enabled = amount > 0.001f;
        if (!image.enabled) return;

        Rect rect = image.rectTransform.rect;
        material.SetFloat(AmountId, amount);
        material.SetFloat(AspectId, rect.height > 0f ? rect.width / rect.height : 16f / 9f);
        material.SetFloat(StrengthId, FrostSettings.Reduced ? reducedStrength : 1f);
    }
}
