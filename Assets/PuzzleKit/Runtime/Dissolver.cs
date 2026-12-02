// PuzzleKit — Dissolver.cs: Shrinks something away (the yellow growth after the solvent). Asylum wing.

using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace PuzzleKit
{
    /// <summary>Shrinks away and disappears (yellow growth after the solvent, debris...).</summary>
    public class Dissolver : MonoBehaviour
    {
        public float duration = 1.6f;
        public AudioClip sound;

        public void Dissolve() => StartCoroutine(Run());

        IEnumerator Run()
        {
            PuzzleAudio.Play(sound, "squelch", transform.position);
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            Vector3 s0 = transform.localScale;
            for (float t = 0; t < 1; t += Time.deltaTime / duration)
            {
                float k = 1f - t * t;
                transform.localScale = new Vector3(s0.x * (0.6f + 0.4f * k), s0.y * k, s0.z * (0.6f + 0.4f * k));
                yield return null;
            }
            gameObject.SetActive(false);
        }
    }
}
