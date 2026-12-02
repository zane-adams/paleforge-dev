// PuzzleKit — EndTrigger.cs: Walk-in trigger that slams the gate and fades to black (Gate B). Asylum wing.

using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace PuzzleKit
{
    [RequireComponent(typeof(BoxCollider))]
    public class EndTrigger : MonoBehaviour
    {
        public TimedGate gateBehind;
        public Transform slamBars;
        public string title = "ASYLUM ZERO";
        public string subtitle = "End of demo";
        bool done;

        void Reset() => GetComponent<BoxCollider>().isTrigger = true;

        void OnTriggerEnter(Collider other)
        {
            if (done || !(other.CompareTag("Player") || other.GetComponentInParent<PlayerInteractor>() || other.GetComponentInChildren<PlayerInteractor>())) return;
            done = true;
            StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            if (gateBehind) gateBehind.ForceClose();
            TimedGate.ClearTimer();
            if (slamBars)
            {
                PuzzleAudio.Play(null, "slam", slamBars.position);
                Vector3 p0 = slamBars.localPosition, p1 = p0 - Vector3.up * 2.3f;
                for (float t = 0; t < 1; t += Time.deltaTime / 0.2f) { slamBars.localPosition = Vector3.Lerp(p0, p1, t); yield return null; }
                slamBars.localPosition = p1;
            }
            yield return new WaitForSeconds(0.6f);
            var root = PuzzleModal.Canvas("PuzzleKit Fade", 700);
            var black = PuzzleModal.Fullscreen(root.transform, new Color(0, 0, 0, 0));
            var a = PuzzleModal.Label(root.transform, title, new Vector2(0, 30), new Vector2(900, 90), 64, new Color(0.85f, 0.8f, 0.7f, 0));
            var b = PuzzleModal.Label(root.transform, subtitle, new Vector2(0, -40), new Vector2(900, 50), 26, new Color(0.6f, 0.55f, 0.5f, 0));
            for (float t = 0; t < 1; t += Time.deltaTime / 2.5f)
            {
                black.color = new Color(0, 0, 0, t);
                yield return null;
            }
            PuzzleBridge.Freeze(true);
            for (float t = 0; t < 1; t += Time.deltaTime / 1.5f)
            {
                a.alpha = t; b.alpha = t;
                yield return null;
            }
        }
    }
}
