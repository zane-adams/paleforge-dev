// PuzzleKit — PowerGroup.cs: Lights and things that need power: flickers them on (fuse box solved) or kills
//   them (reroute lever). Used by the Puzzle Test Room.

using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace PuzzleKit
{
    /// <summary>
    /// Lights and objects that need power. PowerOn() flickers them on (fuse box solved);
    /// PowerOff() kills them (reroute lever). Also fades the scene's ambient light between two levels.
    /// </summary>
    public class PowerGroup : MonoBehaviour
    {
        public bool startPowered = false;
        public Light[] lights;
        [Tooltip("Glowing bulbs/lamps that go dark without power.")]
        public Renderer[] glowRenderers;
        public GameObject[] enableOnPower;
        public bool changeAmbient = true;
        public Color unpoweredAmbient = new Color(0.035f, 0.03f, 0.028f);
        public Color poweredAmbient = new Color(0.13f, 0.115f, 0.1f);
        public AudioClip powerSound;
        public UnityEvent onPowered, onUnpowered;

        public bool Powered { get; private set; }
        MaterialPropertyBlock mpb;

        void Awake()
        {
            Powered = startPowered;
            Apply(startPowered);
        }

        public void PowerOn()
        {
            if (Powered) return;
            Powered = true;
            PuzzleAudio.Play(powerSound, "power_on", transform.position);
            StopAllCoroutines();
            StartCoroutine(Flicker(true));
        }

        public void PowerOff()
        {
            if (!Powered) return;
            Powered = false;
            PuzzleAudio.Play(null, "slam", transform.position, 0.6f);
            StopAllCoroutines();
            StartCoroutine(Flicker(false));
        }

        IEnumerator Flicker(bool endOn)
        {
            bool[] pattern = { true, false, true, false, false, true, false, true };
            foreach (var p in pattern)
            {
                Apply(endOn ? p : !p);
                yield return new WaitForSeconds(Random.Range(0.04f, 0.12f));
            }
            Apply(endOn);
            if (endOn) onPowered?.Invoke(); else onUnpowered?.Invoke();
        }

        void Apply(bool on)
        {
            foreach (var l in lights) if (l) l.enabled = on;
            foreach (var g in enableOnPower) if (g) g.SetActive(on);
            if (glowRenderers != null)
            {
                mpb ??= new MaterialPropertyBlock();
                foreach (var r in glowRenderers)
                {
                    if (!r) continue;
                    r.GetPropertyBlock(mpb);
                    mpb.SetColor("_EmissionColor", on ? new Color(2f, 1.7f, 1.1f) : Color.black);
                    r.SetPropertyBlock(mpb);
                }
            }
            if (changeAmbient)
            {
                var sky = on ? poweredAmbient : unpoweredAmbient;
                RenderSettings.ambientSkyColor = sky;
                RenderSettings.ambientEquatorColor = sky * 0.6f;
                RenderSettings.ambientGroundColor = sky * 0.25f;
            }
        }
    }
}
