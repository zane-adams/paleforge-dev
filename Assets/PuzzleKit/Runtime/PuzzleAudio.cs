// PuzzleKit — PuzzleAudio.cs: Plays a sound: your own clip if set, otherwise PuzzleKit's default from
//   Resources/PuzzleKitSounds. Used by the Puzzle Test Room.

using System.Collections.Generic;
using UnityEngine;

namespace PuzzleKit
{
    /// <summary>
    /// Plays a sound at a position. If you assign your own clip it's used, otherwise the matching
    /// default from Resources/PuzzleKitSounds (click, beep, error, locked, unlock, solved, creak,
    /// pickup, place, lever, power_on, tick, slide).
    /// </summary>
    public static class PuzzleAudio
    {
        static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        public static float masterVolume = 1f;

        public static void Play(AudioClip custom, string fallback, Vector3 pos, float volume = 1f)
        {
            var clip = custom ? custom : Get(fallback);
            if (clip) AudioSource.PlayClipAtPoint(clip, pos, volume * masterVolume);
        }

        public static AudioClip Get(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (!cache.TryGetValue(name, out var clip))
            {
                clip = Resources.Load<AudioClip>("PuzzleKitSounds/" + name);
                cache[name] = clip;
            }
            return clip;
        }
    }
}
