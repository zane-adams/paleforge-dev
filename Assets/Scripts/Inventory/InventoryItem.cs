using System;
using UnityEngine;

// One thing the player is carrying. Made by ItemPickup when it's picked up.
[Serializable]
public class InventoryItem
{
    public enum Kind { Item, Flashlight }

    public string id;
    public string displayName;
    [TextArea] public string description;
    public Kind kind;
    [Tooltip("How it's first turned when shown in the inventory and the examine screen.")]
    public Vector3 viewRotation = new Vector3(15f, -35f, 0f);

    [NonSerialized] public GameObject model;   // a hidden copy of how it looks
    [NonSerialized] public Texture icon;
}
