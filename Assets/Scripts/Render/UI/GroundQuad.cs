using UnityEngine;

// 3D helper for world-anchored UI that lies flat on the ground (aim arrow, skill
// telegraphs): an unparented object with a MeshRenderer whose mesh is a quad in its
// local XZ plane, textured (pixel art) and unlit/transparent, never casting or
// receiving shadows. Local +X is "forward" (the old sprite's +X), local +Z is the old
// sprite's +Y, so rotating the object with Ground.GroundAngleToRotation(angle) lays it
// exactly like the 2D sprite rotated by `angle` around Z.
public static class GroundQuad
{
    /// <summary>Height above the ground the flat UI is drawn at (avoids z-fighting).</summary>
    public const float Height = 0.02f;

    static Shader fallbackShader;

    /// <summary>An unlit, transparent, vertex-coloured material showing `tex`.
    /// `template` (optional) is copied instead of the built-in Sprites/Default shader.</summary>
    public static Material MakeMaterial(Texture tex, Material template = null)
    {
        Material m;
        if (template != null) m = new Material(template);
        else
        {
            if (fallbackShader == null)
            {
                fallbackShader = Shader.Find("Sprites/Default");
                if (fallbackShader == null) fallbackShader = Shader.Find("Universal Render Pipeline/Unlit");
            }
            m = new Material(fallbackShader);
        }
        m.mainTexture = tex;
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        m.renderQueue = 3100;   // transparent, after ground decals
        return m;
    }

    /// <summary>A new unparented object with a flat-UI MeshRenderer (disabled).</summary>
    public static MeshRenderer Create(string name, out MeshFilter filter, Transform parent = null)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        filter = go.AddComponent<MeshFilter>();
        var mr = go.AddComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        mr.enabled = false;
        return mr;
    }

    /// <summary>A quad in the local XZ plane covering x in [xMin,xMax], z in [zMin,zMax],
    /// with texture coords `uv` (x,y = min corner, width/height = size; 0..1).</summary>
    public static Mesh Quad(float xMin, float xMax, float zMin, float zMax, Rect uv)
    {
        var mesh = new Mesh { name = "GroundQuad" };
        mesh.vertices = new[]
        {
            new Vector3(xMin, 0f, zMin), new Vector3(xMin, 0f, zMax),
            new Vector3(xMax, 0f, zMax), new Vector3(xMax, 0f, zMin),
        };
        mesh.uv = new[]
        {
            new Vector2(uv.xMin, uv.yMin), new Vector2(uv.xMin, uv.yMax),
            new Vector2(uv.xMax, uv.yMax), new Vector2(uv.xMax, uv.yMin),
        };
        mesh.colors32 = new[] { (Color32)Color.white, (Color32)Color.white, (Color32)Color.white, (Color32)Color.white };
        mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };   // clockwise seen from above (+Y)
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>A ground quad showing a whole `w` x `h` pixel texture at `ppu` pixels per
    /// unit, with `pivot` (0..1) at the local origin.</summary>
    public static Mesh TextureQuad(int w, int h, Vector2 pivot, float ppu)
    {
        float sx = w / ppu, sz = h / ppu;
        float x0 = -pivot.x * sx, z0 = -pivot.y * sz;
        return Quad(x0, x0 + sx, z0, z0 + sz, new Rect(0f, 0f, 1f, 1f));
    }

    /// <summary>A ground quad showing `sprite` at its own size and pivot (sprite +Y on local +Z).</summary>
    public static Mesh SpriteQuad(Sprite sprite)
    {
        Rect r = sprite.textureRect;
        float ppu = sprite.pixelsPerUnit > 0f ? sprite.pixelsPerUnit : 100f;
        Vector2 pivotPx = sprite.pivot;
        float x0 = -pivotPx.x / ppu, z0 = -pivotPx.y / ppu;
        Texture2D tex = sprite.texture;
        Rect uv = tex != null
            ? new Rect(r.x / tex.width, r.y / tex.height, r.width / tex.width, r.height / tex.height)
            : new Rect(0f, 0f, 1f, 1f);
        return Quad(x0, x0 + r.width / ppu, z0, z0 + r.height / ppu, uv);
    }
}
