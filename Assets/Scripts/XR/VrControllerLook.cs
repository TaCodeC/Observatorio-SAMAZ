using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Draws one of Meta's controller models (<c>OVRControllerHelper</c>) with
/// <c>Resources/Shaders/VrControllerURP</c>, keeping its texture. The models come with URP Lit
/// materials, which need a scene light; the night-sky observatory has none, so in the headset
/// the controllers were black on a black sky. The helper switches models on when a controller
/// connects, so the materials are checked twice a second. Added by <see cref="VrRigController"/>.
/// </summary>
[DisallowMultipleComponent]
public sealed class VrControllerLook : MonoBehaviour
{
    private const string ShaderResourcePath = "Shaders/VrControllerURP";
    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private readonly Dictionary<Material, Material> replacements = new Dictionary<Material, Material>();
    private Shader shader;
    private float nextCheck;

    private void Awake()
    {
        shader = Resources.Load<Shader>(ShaderResourcePath);
        if (shader == null)
        {
            Debug.LogWarning("No se encontró el shader de los mandos; se dibujan con su material de Meta.", this);
            enabled = false;
        }
    }

    private void LateUpdate()
    {
        if (Time.unscaledTime < nextCheck)
        {
            return;
        }

        nextCheck = Time.unscaledTime + 0.5f;
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] != null && materials[i].shader != shader)
                {
                    materials[i] = Replacement(materials[i]);
                    changed = true;
                }
            }

            if (changed)
            {
                renderer.sharedMaterials = materials;
            }
        }
    }

    private Material Replacement(Material source)
    {
        if (replacements.TryGetValue(source, out Material replacement))
        {
            return replacement;
        }

        replacement = new Material(shader) { name = source.name + " (Observatorio)", hideFlags = HideFlags.HideAndDontSave };
        Texture texture = source.HasProperty(BaseMapId) ? source.GetTexture(BaseMapId)
            : source.HasProperty("_MainTex") ? source.GetTexture("_MainTex") : null;
        if (texture != null)
        {
            replacement.SetTexture(BaseMapId, texture);
        }

        Color colour = source.HasProperty(BaseColorId) ? source.GetColor(BaseColorId)
            : source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white;
        replacement.SetColor(BaseColorId, colour);
        replacements[source] = replacement;
        return replacement;
    }

    private void OnDestroy()
    {
        foreach (Material material in replacements.Values)
        {
            Destroy(material);
        }

        replacements.Clear();
    }
}
