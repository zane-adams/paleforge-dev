using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Taking a certain item brings the Enforcer: a moment later he's right behind one of this room's doors,
// and he comes straight through it (smashing it open) after you.
//
// Setup:
//   1. Put this on any object (e.g. the morgue room).
//   2. Trigger Item: the Item Pickup that sets it off (e.g. the key in the locker).
//      Or drag in the Morgue Locker instead, and its Item is used.
//   3. Enforcer: drag him in. He's switched off at the start and only appears for the ambush
//      (untick Hide Until Ambush to leave him in the level).
//   4. Room Doors: the doors he can come through. He picks one away from you, in front of you if he can.
public class EnforcerAmbush : MonoBehaviour
{
    [Header("Trigger")]
    [Tooltip("The item that sets it off when you pick it up.")]
    public ItemPickup triggerItem;
    [Tooltip("Or: a morgue locker. Its Item sets it off.")]
    public MorgueLocker fromLocker;

    [Header("Enforcer")]
    public CreatureAI enforcer;
    [Tooltip("Keep him out of the level (switched off) until the ambush brings him in.")]
    public bool hideUntilAmbush = true;
    [Tooltip("The doors of the room he can come through.")]
    public List<Door> roomDoors = new List<Door>();
    [Tooltip("Seconds after you take the item before he arrives at the door.")]
    public float delay = 1.5f;
    [Tooltip("After you take the item, he waits until you walk up to one of the room doors, then comes through that one.")]
    public bool waitUntilNearDoor = true;
    [Tooltip("How close to a door you have to get (metres).")]
    public float nearDoorDistance = 4f;
    [Tooltip("How far behind the door he starts (metres).")]
    public float behindDoor = 2f;
    [Tooltip("He won't pick a door closer to you than this (metres).")]
    public float minDistanceFromYou = 3f;

    [Header("Sound (optional)")]
    [Tooltip("A sting when you take the item (a bang, a heavy footstep, music...).")]
    public AudioClip sting;
    [Range(0f, 1f)] public float volume = 1f;

    public bool Fired { get; private set; }

    private Transform player;
    private ItemPickup watching;

    void Awake()
    {
        // before anything starts, so he never shows up early
        if (hideUntilAmbush && enforcer) enforcer.gameObject.SetActive(false);
    }

    void Start()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p) player = p.transform;
        watching = triggerItem ? triggerItem : (fromLocker ? fromLocker.item : null);
        if (watching) watching.PickingUp += OnTaken;
        else Debug.LogWarning($"EnforcerAmbush '{name}': set Trigger Item (or From Locker, with an Item).", this);
        if (!enforcer) Debug.LogWarning($"EnforcerAmbush '{name}': drag the Enforcer in.", this);
    }

    void OnDestroy()
    {
        if (watching) watching.PickingUp -= OnTaken;
    }

    void OnTaken()
    {
        if (Fired || !enforcer) return;
        Fired = true;
        if (watching) watching.PickingUp -= OnTaken;
        StartCoroutine(Arrive());
    }

    IEnumerator Arrive()
    {
        bool waits = waitUntilNearDoor && roomDoors.Exists(d => d);
        if (sting && !waits) AudioSource.PlayClipAtPoint(sting, player ? player.position : transform.position, volume);
        yield return new WaitForSeconds(Mathf.Max(0f, delay));
        // (the game is paused while the item is examined; this waits until you're back)
        while (GameMenu.Open) yield return null;

        Door door = null;
        if (waits)
        {
            // armed: nothing happens until you head for a way out
            while ((door = NearDoor()) == null || GameMenu.Open) yield return null;
            if (sting) AudioSource.PlayClipAtPoint(sting, player ? player.position : transform.position, volume);
        }
        else door = PickDoor();
        Vector3 you = player ? player.position : transform.position;
        Vector3 spot;
        if (door)
        {
            // just outside the door, on the far side from you
            Vector3 away = door.Center - you;
            away.y = 0f;
            away = away.sqrMagnitude > 0.0001f ? away.normalized : -door.transform.forward;
            spot = door.Center + away * behindDoor;
            spot.y = door.transform.position.y;
        }
        else
        {
            Debug.LogWarning($"EnforcerAmbush '{name}': no Room Doors set, so he just comes for you from where he is.", this);
            spot = enforcer.transform.position;
        }

        NavMeshAgent agent = enforcer.GetComponent<NavMeshAgent>();
        if (NavMesh.SamplePosition(spot, out NavMeshHit hit, 2.5f, NavMesh.AllAreas)) spot = hit.position;
        Vector3 face = (door ? door.Center : you) - spot;
        face.y = 0f;
        Quaternion faceRot = face.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(face) : enforcer.transform.rotation;
        if (!enforcer.gameObject.activeSelf)
        {
            // first appearance: put him in place before switching him on, so he starts (and calls home) right there
            enforcer.transform.SetPositionAndRotation(spot, faceRot);
            enforcer.gameObject.SetActive(true);
        }
        else
        {
            if (agent && agent.isOnNavMesh) agent.Warp(spot);
            else enforcer.transform.position = spot;
            enforcer.transform.rotation = faceRot;
        }

        yield return null;   // let him settle (and start, if he was switched off)
        // he heard you: he heads for you, and smashes through the closed door on the way
        enforcer.Hunt(player ? player.position : you);
    }

    // The room door you're close to, if any.
    Door NearDoor()
    {
        if (!player) return null;
        Door best = null;
        float bestDist = nearDoorDistance;
        foreach (Door d in roomDoors)
        {
            if (!d) continue;
            Vector3 to = d.Center - player.position;
            to.y = 0f;
            float dist = to.magnitude;
            if (dist < bestDist) { bestDist = dist; best = d; }
        }
        return best;
    }

    // A door away from you, ideally one you're facing (so you see him come through).
    Door PickDoor()
    {
        Door best = null;
        float bestScore = float.MinValue;
        Vector3 you = player ? player.position : transform.position;
        Vector3 look = player ? player.forward : Vector3.forward;
        look.y = 0f;
        foreach (Door d in roomDoors)
        {
            if (!d) continue;
            Vector3 to = d.Center - you;
            to.y = 0f;
            float dist = to.magnitude;
            float score = (dist >= minDistanceFromYou ? 10f : 0f) + Vector3.Dot(look.normalized, to.normalized) * 3f + Random.value;
            if (score > bestScore) { bestScore = score; best = d; }
        }
        return best;
    }
}
