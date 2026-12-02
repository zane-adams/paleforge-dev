// PuzzleKit — LightFlicker.cs: Makes a light buzz, waver and black out now and then. Used by the Puzzle Test
//   Room.

using UnityEngine;

namespace PuzzleKit
{
    /// <summary>
    /// Makes a light buzz and waver, with the odd dropout. Optionally drives a bulb's glow to match.
    /// Works alongside PowerGroup (which only switches the light on and off).
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class LightFlicker : MonoBehaviour
    {
        [Range(0f, 1f)] public float amount = 0.12f;
        public float speed = 9f;
        [Tooltip("Chance per second of a short blackout.")]
        public float dropoutsPerSecond = 0.15f;
        public Renderer bulb;
        public Color bulbColor = new Color(1f, 0.85f, 0.55f);
        public bool buzzSound = false;

        Light lightComp;
        float baseIntensity, seed, dropUntil;
        MaterialPropertyBlock mpb;

        void Awake()
        {
            lightComp = GetComponent<Light>();
            baseIntensity = lightComp.intensity;
            seed = Random.value * 100f;
        }

        void Update()
        {
            float n = Mathf.PerlinNoise(seed, Time.time * speed);
            float f = 1f - amount + amount * 2f * n;
            if (Time.time > dropUntil && Random.value < dropoutsPerSecond * Time.deltaTime)
            {
                dropUntil = Time.time + Random.Range(0.04f, 0.18f);
                if (buzzSound) PuzzleAudio.Play(null, "buzz", transform.position, 0.5f);
            }
            if (Time.time < dropUntil) f *= 0.15f;
            lightComp.intensity = baseIntensity * f;

            if (bulb)
            {
                mpb ??= new MaterialPropertyBlock();
                bulb.GetPropertyBlock(mpb);
                var c = lightComp.enabled ? bulbColor * f : Color.black;
                mpb.SetColor("_EmissionColor", c * 2f);
                mpb.SetColor("_BaseColor", lightComp.enabled ? bulbColor : bulbColor * 0.15f);
                mpb.SetColor("_Color", lightComp.enabled ? bulbColor : bulbColor * 0.15f);
                bulb.SetPropertyBlock(mpb);
            }
        }
    }
}
