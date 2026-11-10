using UnityEngine;

public class FlickerLight : MonoBehaviour
{
    public Light targetLight;
    public float baseIntensity = 2f;
    public float flickerSpeed = 12f;
    public float flickerAmount = 0.8f;
    [Range(0f, 1f)] public float dropoutChance = 0.01f;

    float dropoutTimer;

    void Reset() { targetLight = GetComponent<Light>(); }

    void Update()
    {
        if (dropoutTimer > 0f)
        {
            dropoutTimer -= Time.deltaTime;
            targetLight.intensity = 0f;
            return;
        }

        if (Random.value < dropoutChance)
            dropoutTimer = Random.Range(0.05f, 0.4f);

        float noise = Mathf.PerlinNoise(Time.time * flickerSpeed, 0f);
        targetLight.intensity = baseIntensity * (1f - flickerAmount * noise);
    }
}
