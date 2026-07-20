#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Weave.Contracts;
using Weave.GameData;

namespace Weave.ReferenceCombat
{
    public enum ModifierStage
    {
        Base,
        Flat,
        PercentAdd,
        PercentMultiply,
        Clamp,
        Override
    }

    public readonly struct DamageModifier
    {
        public DamageModifier(ModifierStage stage, int value, int priority, string stableKey)
        {
            Stage = stage;
            Value = value;
            Priority = priority;
            StableKey = string.IsNullOrWhiteSpace(stableKey)
                ? throw new ArgumentException("Modifier stable key is required.", nameof(stableKey))
                : stableKey;
        }

        public ModifierStage Stage { get; }

        public int Value { get; }

        public int Priority { get; }

        public string StableKey { get; }
    }

    public sealed class StatusEffectDefinition : Definition
    {
        public StatusEffectDefinition(
            ContentId id,
            int durationTicks,
            int maximumStacks,
            int periodicDamage,
            ContentId? triggeredEffect,
            IEnumerable<DamageModifier> modifiers)
            : base(id)
        {
            if (durationTicks <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(durationTicks));
            }

            if (maximumStacks <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumStacks));
            }

            DurationTicks = durationTicks;
            MaximumStacks = maximumStacks;
            PeriodicDamage = periodicDamage;
            TriggeredEffect = triggeredEffect;
            var copy = new List<DamageModifier>(modifiers ?? throw new ArgumentNullException(nameof(modifiers)));
            copy.Sort(DamageModifierComparer.Instance);
            Modifiers = new ReadOnlyCollection<DamageModifier>(copy);
        }

        public int DurationTicks { get; }

        public int MaximumStacks { get; }

        public int PeriodicDamage { get; }

        public ContentId? TriggeredEffect { get; }

        public IReadOnlyList<DamageModifier> Modifiers { get; }
    }

    public sealed class CombatDefinition : Definition
    {
        public CombatDefinition(ContentId id, int heroHealth, int rivalHealth, ContentId strikeEffect)
            : base(id)
        {
            if (heroHealth <= 0 || rivalHealth <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(heroHealth));
            }

            HeroHealth = heroHealth;
            RivalHealth = rivalHealth;
            StrikeEffect = strikeEffect;
        }

        public int HeroHealth { get; }

        public int RivalHealth { get; }

        public ContentId StrikeEffect { get; }
    }

    internal sealed class DamageModifierComparer : IComparer<DamageModifier>
    {
        public static readonly DamageModifierComparer Instance = new DamageModifierComparer();

        public int Compare(DamageModifier left, DamageModifier right)
        {
            var stage = left.Stage.CompareTo(right.Stage);
            if (stage != 0)
            {
                return stage;
            }

            var priority = left.Priority.CompareTo(right.Priority);
            return priority != 0 ? priority : string.CompareOrdinal(left.StableKey, right.StableKey);
        }
    }
}
