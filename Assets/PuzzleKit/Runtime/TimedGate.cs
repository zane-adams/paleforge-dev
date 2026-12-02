// PuzzleKit — TimedGate.cs: A gate that opens for a limited time with an on-screen countdown (Gate A). Asylum
//   wing.

using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace PuzzleKit
{
    /// <summary>
    /// A gate that slides up and stays open for a limited time with an on-screen countdown (Gate A, step 21).
    /// Once armed, the player can reopen it from its panel if they're too slow.
    /// </summary>
    public class TimedGate : Interactable
    {
        public Transform bars;
        public float openHeight = 2.3f, openSeconds = 90f, moveTime = 1.2f;
        public string gateName = "GATE A";
        bool armed, open;
        float closeAt;
        Vector3 closedPos;
        static TMPro.TextMeshProUGUI timerLabel;

        protected override void Awake()
        {
            base.Awake();
            icon = IconType.Use;
            prompt = "Reopen gate";
            if (bars) closedPos = bars.localPosition;
        }

        public override bool CanInteract(PlayerInteractor p) => base.CanInteract(p) && armed && !open;
        public override void Interact(PlayerInteractor player) { Open(); base.Interact(player); }

        public void Open()
        {
            armed = true;
            if (open) return;
            open = true;
            closeAt = Time.time + openSeconds;
            PuzzleAudio.Play(null, "alarm", transform.position);
            StopAllCoroutines();
            StartCoroutine(Move(closedPos + Vector3.up * openHeight));
        }

        public void ForceClose()
        {
            open = false;
            armed = false;
            Timer("");
            PuzzleAudio.Play(null, "slam", transform.position);
            StopAllCoroutines();
            StartCoroutine(Move(closedPos, 0.25f));
        }

        void Update()
        {
            if (!open) return;
            float left = closeAt - Time.time;
            Timer($"{gateName}  {Mathf.FloorToInt(left / 60f):0}:{Mathf.FloorToInt(left % 60f):00}");
            if (left <= 0)
            {
                open = false;
                Timer("");
                PuzzleAudio.Play(null, "slam", transform.position);
                PuzzleMessages.Show(gateName + " slammed shut. Its panel can reopen it.");
                StopAllCoroutines();
                StartCoroutine(Move(closedPos, 0.4f));
            }
        }

        IEnumerator Move(Vector3 target, float time = -1f)
        {
            if (!bars) yield break;
            if (time < 0) time = moveTime;
            Vector3 p0 = bars.localPosition;
            for (float t = 0; t < 1; t += Time.deltaTime / time) { bars.localPosition = Vector3.Lerp(p0, target, t); yield return null; }
            bars.localPosition = target;
        }

        static void Timer(string text)
        {
            if (!timerLabel)
            {
                var root = PuzzleModal.Canvas("PuzzleKit Timer", 560);
                timerLabel = PuzzleModal.Label(root.transform, "", Vector2.zero, new Vector2(500, 60), 40, new Color(1f, 0.3f, 0.2f));
                var r = timerLabel.rectTransform;
                r.anchorMin = r.anchorMax = new Vector2(0.5f, 1f);
                r.anchoredPosition = new Vector2(0, -50);
            }
            timerLabel.text = text;
        }

        public static void ClearTimer() => Timer("");
    }
}
