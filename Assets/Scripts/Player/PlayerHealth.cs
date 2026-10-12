using System;
using UnityEngine;

// Resident Evil style health: a hidden number shown to the player only as
// FINE, CAUTION or DANGER.
public class PlayerHealth : MonoBehaviour
{
    public enum Condition { Fine, Caution, Danger }

    public float maxHealth = 100f;
    [Tooltip("Below this fraction of max health you are in CAUTION.")]
    [Range(0f, 1f)] public float cautionBelow = 0.66f;
    [Tooltip("Below this fraction of max health you are in DANGER.")]
    [Range(0f, 1f)] public float dangerBelow = 0.33f;

    public float Current { get; private set; }
    public float Fraction => maxHealth > 0f ? Current / maxHealth : 0f;
    public bool IsDead => Current <= 0f;

    public Condition State
    {
        get
        {
            float f = Fraction;
            if (f < dangerBelow) return Condition.Danger;
            if (f < cautionBelow) return Condition.Caution;
            return Condition.Fine;
        }
    }

    public event Action<float> Damaged;              // amount
    public event Action<float> Healed;               // amount
    public event Action<Condition> ConditionChanged;
    public event Action Died;
    public event Action Revived;

    // Something that can soften incoming blows (the knife's guard). Gets the damage, returns what's actually taken.
    [NonSerialized] public Func<float, float> DamageFilter;

    void Awake()
    {
        Current = maxHealth;
    }

    public void TakeDamage(float amount)
    {
        if (IsDead || amount <= 0f) return;
        if (DamageFilter != null) amount = DamageFilter(amount);
        if (amount <= 0f) return;

        Condition before = State;
        Current = Mathf.Max(0f, Current - amount);

        Damaged?.Invoke(amount);
        if (State != before) ConditionChanged?.Invoke(State);
        if (IsDead) Died?.Invoke();
    }

    // For herbs, first aid sprays, etc.
    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f) return;

        Condition before = State;
        Current = Mathf.Min(maxHealth, Current + amount);

        Healed?.Invoke(amount);
        if (State != before) ConditionChanged?.Invoke(State);
    }

    // Full health again (used on respawn).
    public void Revive()
    {
        Current = maxHealth;
        Revived?.Invoke();
        ConditionChanged?.Invoke(State);
    }

    // Right-click the component header in Play mode to test.
    [ContextMenu("Test: Take 20 Damage")]
    void TestDamage() => TakeDamage(20f);

    [ContextMenu("Test: Heal 30")]
    void TestHeal() => Heal(30f);
}