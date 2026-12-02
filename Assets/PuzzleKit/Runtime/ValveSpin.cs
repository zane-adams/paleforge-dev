// PuzzleKit — ValveSpin.cs: Spins a valve wheel, then fires On Done. Asylum wing.

using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace PuzzleKit
{
    /// <summary>Turns a valve wheel a few times (purely visual), then fires onDone.</summary>
    public class ValveSpin : MonoBehaviour
    {
        public float turns = 3f, duration = 2f;
        public UnityEvent onDone;

        public void Spin() => StartCoroutine(Run());

        IEnumerator Run()
        {
            PuzzleAudio.Play(null, "creak", transform.position);
            Quaternion r0 = transform.localRotation;
            for (float t = 0; t < 1; t += Time.deltaTime / duration)
            {
                transform.localRotation = r0 * Quaternion.Euler(0, 0, -360f * turns * Mathf.SmoothStep(0, 1, t));
                yield return null;
            }
            onDone?.Invoke();
        }
    }
}
