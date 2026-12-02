// PuzzleKit — SteamHazard.cs: Scalding steam that blocks a doorway until shut off. Asylum wing.

using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace PuzzleKit
{
    /// <summary>Scalding steam (step 8/10): blocks the way and warns the player until Shutoff() is called.</summary>
    public class SteamHazard : Interactable
    {
        public ParticleSystem steam;
        public AudioSource hiss;
        public Collider blocker;

        protected override void Awake()
        {
            base.Awake();
            icon = IconType.Locked;
            prompt = "Scalding steam";
            if (string.IsNullOrEmpty(interactMessage)) interactMessage = "Too hot to walk through. The shutoff valve's crank is missing.";
        }

        public void Shutoff()
        {
            if (steam) steam.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (hiss) StartCoroutine(FadeHiss());
            if (blocker) blocker.enabled = false;
            enabled = false;
        }

        IEnumerator FadeHiss()
        {
            float v = hiss.volume;
            for (float t = 0; t < 1; t += Time.deltaTime / 1.5f) { hiss.volume = v * (1 - t); yield return null; }
            hiss.Stop();
        }
    }
}
