using System;
using System.Collections.Generic;
using UnityEngine;

// The items that can be combined in the inventory, and what they make.
// Put this on any object in the scene (the Player is fine) and fill in the recipes.
// In the inventory: select an item, press C (Triangle on a controller), then pick the other item.
public class ItemCombos : MonoBehaviour
{
    [Serializable]
    public class Recipe
    {
        [Tooltip("One of the two items.")]
        [KeyItem] public string itemA = "Industrial Cleaner";
        [Tooltip("The other item.")]
        [KeyItem] public string itemB = "Compound Y";

        [Tooltip("The name of what they make.")]
        public string resultName = "Solvent";
        [TextArea(2, 4)] public string resultDescription = "Industrial cleaner mixed with Compound Y. Strong enough to eat through the yellow growth.";
        [Tooltip("Optional. An object with the look of the result (e.g. a spray bottle). Its look is copied for the inventory, so it can be switched off in the scene. Empty = it keeps the look of the first item.")]
        public GameObject resultLook;
        public Vector3 resultViewRotation = new Vector3(15f, -35f, 0f);

        // a hidden copy of the look, taken when the game starts, so it still works after the
        // original is picked up or destroyed (e.g. the Result Look is one of the items being combined)
        [NonSerialized] public GameObject lookCopy;
        public GameObject Look => lookCopy ? lookCopy : resultLook;
    }

    public List<Recipe> recipes = new List<Recipe> { new Recipe() };

    private static readonly List<ItemCombos> all = new List<ItemCombos>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => all.Clear();

    void Awake()
    {
        Transform holder = null;
        foreach (Recipe r in recipes)
        {
            if (r == null || !r.resultLook) continue;
            if (!holder)
            {
                holder = new GameObject("Item Combos (result looks)").transform;
                holder.SetParent(transform, false);
                holder.gameObject.SetActive(false);
            }
            r.lookCopy = ModelUtil.MakeTemplate(r.resultLook, holder);
        }
    }

    void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    void OnDisable() => all.Remove(this);

    // The recipe that combines these two (either order), or null.
    public static Recipe Find(InventoryItem a, InventoryItem b)
    {
        if (a == null || b == null || a == b) return null;
        foreach (ItemCombos c in all)
            foreach (Recipe r in c.recipes)
                if (r != null && ((Is(a, r.itemA) && Is(b, r.itemB)) || (Is(a, r.itemB) && Is(b, r.itemA))))
                    return r;
        return null;
    }

    static bool Is(InventoryItem item, string name) =>
        !string.IsNullOrEmpty(name) && (item.id == name || item.displayName == name);
}
