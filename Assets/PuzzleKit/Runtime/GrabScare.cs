// PuzzleKit — GrabScare.cs: A body that lunges and grabs you (wrong morgue drawer). Asylum wing.

using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace PuzzleKit
{
    /// <summary>
    /// A body that grabs you (wrong morgue drawer, "playing dead"). Trigger() lunges it at the player and
    /// shows a MASH E prompt until they break free.
    /// </summary>
    public class GrabScare : MonoBehaviour
    {
        public Transform body;
        public int pressesToEscape = 6;
        bool done;

        public void Trigger()
        {
            if (done) return;
            done = true;
            PuzzleAudio.Play(null, "scream", transform.position);
            if (body) StartCoroutine(Lunge());
            GrabScreen.Begin(pressesToEscape);
        }

        IEnumerator Lunge()
        {
            Vector3 p0 = body.localPosition;
            for (float t = 0; t < 1; t += Time.deltaTime / 0.15f) { body.localPosition = p0 + Vector3.back * 0.35f * t + Vector3.up * 0.1f * t; yield return null; }
            while (GrabScreen.Active) yield return null;
            for (float t = 0; t < 1; t += Time.deltaTime / 0.3f) { body.localPosition = Vector3.Lerp(body.localPosition, p0, t); yield return null; }
            body.localPosition = p0;
        }
    }
}
