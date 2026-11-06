using UnityEngine;

// Fades and removes the explosion's flash of light.
public class FadeLight : MonoBehaviour
{
    private Light l;
    private float start;

    void Awake()
    {
        l = GetComponent<Light>();
        start = l ? l.intensity : 0f;
    }

    void Update()
    {
        if (!l) return;
        l.intensity = Mathf.MoveTowards(l.intensity, 0f, start * Time.deltaTime / 0.5f);
        if (l.intensity <= 0f) l.enabled = false;
    }
}
