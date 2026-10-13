using UnityEngine;

// Put this on a floor (or rug, stairs, etc.) to choose which footstep sounds play on it.
// Floors without it are guessed from their material name (wood, carpet), otherwise concrete.
public class FootstepSurface : MonoBehaviour
{
    public enum Kind { Concrete, Wood, Carpet }
    public Kind surface = Kind.Concrete;
}
