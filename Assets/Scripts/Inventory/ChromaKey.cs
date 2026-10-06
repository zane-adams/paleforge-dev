using UnityEngine;

// The item camera paints its empty background a key colour (magenta), and UI images showing it use
// this material to cut that colour out, so only the item shows. (The PS1 screen effect would otherwise
// leave the background solid black.) Needs Assets/Resources/UIChromaKey.shader.
public static class ChromaKey
{
    public static readonly Color KeyColor = new Color(1f, 0f, 1f, 0f);

    private static Material material;

    public static Material Material
    {
        get
        {
            if (material) return material;
            Shader shader = Resources.Load<Shader>("UIChromaKey");
            if (!shader) shader = Shader.Find("UI/Chroma Key");
            if (!shader)
            {
                Debug.LogWarning("ChromaKey: put UIChromaKey.shader in Assets/Resources so item backgrounds are see-through.");
                return null;
            }
            material = new Material(shader) { name = "UI Chroma Key" };
            material.SetColor("_KeyColor", new Color(KeyColor.r, KeyColor.g, KeyColor.b, 1f));
            return material;
        }
    }
}
