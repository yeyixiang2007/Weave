#nullable enable

using System;
using System.Collections.Generic;
using Weave.Contracts;

namespace Weave.ReferenceCombat
{
    public readonly struct SavedCombatant
    {
        public SavedCombatant(EntityId id, int health)
        {
            Id = id;
            Health = health;
        }

        public EntityId Id { get; }

        public int Health { get; }
    }

    public readonly struct SavedStatusEffect
    {
        public SavedStatusEffect(
            ContentId definitionId,
            EntityId source,
            EntityId target,
            int stacks,
            int remainingTicks)
        {
            DefinitionId = definitionId;
            Source = source;
            Target = target;
            Stacks = stacks;
            RemainingTicks = remainingTicks;
        }

        public ContentId DefinitionId { get; }
        public EntityId Source { get; }
        public EntityId Target { get; }
        public int Stacks { get; }
        public int RemainingTicks { get; }
    }

    public sealed class ReferenceCombatSaveData
    {
        public ReferenceCombatSaveData(
            long nextEventSequence,
            IReadOnlyList<SavedCombatant> combatants,
            IReadOnlyList<SavedStatusEffect> effects)
        {
            NextEventSequence = nextEventSequence;
            Combatants = combatants == null
                ? throw new ArgumentNullException(nameof(combatants))
                : new List<SavedCombatant>(combatants).AsReadOnly();
            Effects = effects == null
                ? throw new ArgumentNullException(nameof(effects))
                : new List<SavedStatusEffect>(effects).AsReadOnly();
        }

        public long NextEventSequence { get; }
        public IReadOnlyList<SavedCombatant> Combatants { get; }
        public IReadOnlyList<SavedStatusEffect> Effects { get; }

        public bool TryValidate(out string code, out string message)
        {
            if (NextEventSequence < 0)
            {
                code = "reference-combat.save.event_sequence";
                message = "The saved event sequence cannot be negative.";
                return false;
            }

            var combatantIds = new HashSet<EntityId>();
            foreach (var combatant in Combatants)
            {
                if (!combatantIds.Add(combatant.Id) || combatant.Health < 0 || combatant.Health > 1000000)
                {
                    code = "reference-combat.save.combatant";
                    message = "Saved combatants must be unique and have bounded health.";
                    return false;
                }
            }

            if (combatantIds.Count == 0)
            {
                code = "reference-combat.save.combatants_missing";
                message = "The save must contain at least one combatant.";
                return false;
            }

            foreach (var effect in Effects)
            {
                if (string.IsNullOrWhiteSpace(effect.DefinitionId.Value)
                    || !combatantIds.Contains(effect.Source)
                    || !combatantIds.Contains(effect.Target)
                    || effect.Stacks <= 0
                    || effect.Stacks > 1024
                    || effect.RemainingTicks <= 0
                    || effect.RemainingTicks > 1000000)
                {
                    code = "reference-combat.save.effect";
                    message = "Saved effects must reference known combatants and use bounded positive values.";
                    return false;
                }
            }

            code = string.Empty;
            message = string.Empty;
            return true;
        }
    }
}
