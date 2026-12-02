// PuzzleKit — PlayerFlashlight.cs: PuzzleKit's test-player flashlight (F). The game's player uses its own
//   flashlight instead.

using UnityEngine;

namespace PuzzleKit
{
    /// <summary>
    /// A flashlight on the player camera. F toggles it. It trails the view slightly for a hand-held feel.
    /// Leave 'hasFlashlight' off to make the player find one (PuzzleItem with grantsFlashlight).
    /// </summary>
    public class PlayerFlashlight : MonoBehaviour
    {
        public bool hasFlashlight = true;
        public bool startOn = true;
        public float intensity = 2.4f, range = 11f, spotAngle = 52f, innerAngle = 22f;
        public Color color = new Color(1f, 0.94f, 0.82f);
        public float lag = 12f;

        Light spot;
        Transform rig;

        void Start() => EnsureLight();

        void EnsureLight()
        {
            if (spot) return;
            rig = new GameObject("FlashlightRig").transform;
            rig.SetParent(transform.parent ? transform.parent : transform, false);
            rig.position = transform.position;
            rig.rotation = transform.rotation;
            spot = new GameObject("Flashlight").AddComponent<Light>();
            spot.transform.SetParent(rig, false);
            spot.transform.localPosition = new Vector3(0.15f, -0.12f, 0.1f);
            spot.type = LightType.Spot;
            spot.intensity = intensity; spot.range = range;
            spot.spotAngle = spotAngle; spot.innerSpotAngle = innerAngle;
            spot.color = color;
            spot.shadows = LightShadows.Soft;
            spot.enabled = hasFlashlight && startOn;
        }

        public void Give()
        {
            EnsureLight();
            hasFlashlight = true;
            spot.enabled = true;
            PuzzleAudio.Play(null, "click", transform.position);
        }

        void LateUpdate()
        {
            if (!spot) return;
            rig.position = transform.position;
            rig.rotation = Quaternion.Slerp(rig.rotation, transform.rotation, Time.deltaTime * lag);
            if (hasFlashlight && !PuzzleModal.AnyOpen && PuzzleInput.FlashlightPressed())
            {
                spot.enabled = !spot.enabled;
                PuzzleAudio.Play(null, "click", transform.position, 0.6f);
            }
        }
    }
}
