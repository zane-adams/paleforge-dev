// PuzzleKit — LampSway.cs: Gently swings a hanging lamp. Used by the Puzzle Test Room.

using UnityEngine;

namespace PuzzleKit
{
    /// <summary>Gently swings a hanging lamp so its light and shadows drift around the room.</summary>
    public class LampSway : MonoBehaviour
    {
        public float angle = 3f, speed = 0.6f;
        Quaternion baseRot;
        float seed;

        void Awake() { baseRot = transform.localRotation; seed = Random.value * 10f; }

        void Update()
        {
            float t = Time.time * speed + seed;
            transform.localRotation = baseRot * Quaternion.Euler(Mathf.Sin(t) * angle, 0f, Mathf.Sin(t * 0.77f + 1.3f) * angle * 0.7f);
        }
    }
}
