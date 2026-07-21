#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Weave.Binding;
using Weave.Contracts;

namespace Weave.ReferenceCombat.UI
{
    public interface IReferenceCombatOverviewCommands
    {
        void RequestStrike(EntityId attacker, EntityId target);
    }

    public sealed class CombatantOverview : IEquatable<CombatantOverview>
    {
        public CombatantOverview(EntityId combatantId, int health, bool isAttacker, bool isSelected)
        {
            CombatantId = combatantId;
            Health = health;
            IsAttacker = isAttacker;
            IsSelected = isSelected;
        }

        public EntityId CombatantId { get; }

        public int Health { get; }

        public bool IsAttacker { get; }

        public bool IsSelected { get; }

        public bool Equals(CombatantOverview? other)
        {
            return other != null
                && CombatantId.Equals(other.CombatantId)
                && Health == other.Health
                && IsAttacker == other.IsAttacker
                && IsSelected == other.IsSelected;
        }

        public override bool Equals(object? obj) => Equals(obj as CombatantOverview);

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = CombatantId.GetHashCode();
                hash = (hash * 397) ^ Health;
                hash = (hash * 397) ^ IsAttacker.GetHashCode();
                return (hash * 397) ^ IsSelected.GetHashCode();
            }
        }
    }

    public sealed class CombatantSelection : IEquatable<CombatantSelection>
    {
        public CombatantSelection(EntityId? target)
        {
            Target = target;
        }

        public EntityId? Target { get; }

        public bool Equals(CombatantSelection? other) =>
            other != null && Nullable.Equals(Target, other.Target);

        public override bool Equals(object? obj) => Equals(obj as CombatantSelection);

        public override int GetHashCode() => Target.GetHashCode();
    }

    public sealed class ReferenceCombatOverviewSnapshot : IEquatable<ReferenceCombatOverviewSnapshot>
    {
        private readonly ReadOnlyCollection<CombatantOverview> _combatants;

        public ReferenceCombatOverviewSnapshot(
            IEnumerable<CombatantOverview> combatants,
            EntityId? selectedTarget,
            bool canRequestStrike)
        {
            if (combatants == null)
            {
                throw new ArgumentNullException(nameof(combatants));
            }

            _combatants = new List<CombatantOverview>(combatants).AsReadOnly();
            SelectedTarget = selectedTarget;
            CanRequestStrike = canRequestStrike;
        }

        public IReadOnlyList<CombatantOverview> Combatants => _combatants;

        public EntityId? SelectedTarget { get; }

        public bool CanRequestStrike { get; }

        public bool Equals(ReferenceCombatOverviewSnapshot? other)
        {
            if (other == null
                || !Nullable.Equals(SelectedTarget, other.SelectedTarget)
                || CanRequestStrike != other.CanRequestStrike
                || _combatants.Count != other._combatants.Count)
            {
                return false;
            }

            for (var index = 0; index < _combatants.Count; index++)
            {
                if (!_combatants[index].Equals(other._combatants[index]))
                {
                    return false;
                }
            }

            return true;
        }

        public override bool Equals(object? obj) => Equals(obj as ReferenceCombatOverviewSnapshot);

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = SelectedTarget.GetHashCode();
                hash = (hash * 397) ^ CanRequestStrike.GetHashCode();
                foreach (var combatant in _combatants)
                {
                    hash = (hash * 397) ^ combatant.GetHashCode();
                }

                return hash;
            }
        }
    }

    public sealed class ReferenceCombatOverviewPageViewModel : IDisposable
    {
        private readonly EntityId _attacker;
        private readonly IReferenceCombatOverviewCommands _commands;
        private readonly IReferenceCombatFlowActions? _flowActions;
        private readonly ObservableSnapshot<ReferenceCombatOverviewSnapshot> _snapshot;
        private readonly BindableList<CombatantOverview> _combatants;
        private readonly BindableProperty<CombatantSelection> _selectedTarget;
        private readonly BindableCommand _openDetails;
        private ReferenceCombatOverviewSnapshot _sourceSnapshot;
        private bool _isDisposed;

        public ReferenceCombatOverviewPageViewModel(
            EntityId attacker,
            IReferenceCombatOverviewCommands commands)
            : this(attacker, commands, flowActions: null)
        {
        }

        public ReferenceCombatOverviewPageViewModel(
            EntityId attacker,
            IReferenceCombatOverviewCommands commands,
            IReferenceCombatFlowActions? flowActions)
        {
            _attacker = attacker;
            _commands = commands ?? throw new ArgumentNullException(nameof(commands));
            _flowActions = flowActions;
            _sourceSnapshot = new ReferenceCombatOverviewSnapshot(
                Array.Empty<CombatantOverview>(),
                selectedTarget: null,
                canRequestStrike: false);
            _snapshot = new ObservableSnapshot<ReferenceCombatOverviewSnapshot>(_sourceSnapshot);
            _combatants = new BindableList<CombatantOverview>();
            _selectedTarget = new BindableProperty<CombatantSelection>(new CombatantSelection(null));
            _openDetails = new BindableCommand(
                _ =>
                {
                    var selectedTarget = _selectedTarget.Current.Target;
                    if (selectedTarget.HasValue)
                    {
                        RequestCombatantDetails(selectedTarget.Value);
                    }

                    return Task.CompletedTask;
                },
                () => _flowActions != null && _selectedTarget.Current.Target.HasValue);
        }

        public IReadOnlyObservableSnapshot<ReferenceCombatOverviewSnapshot> Snapshot => _snapshot;

        public IReadOnlyBindableList<CombatantOverview> Combatants => _combatants;

        public IReadOnlyBindable<CombatantSelection> Selection => _selectedTarget;

        public IBindableCommand OpenDetailsCommand => _openDetails;

        public void Refresh(ReferenceCombatState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            ThrowIfDisposed();
            var combatants = new List<CombatantOverview>(state.Combatants.Count);
            foreach (var pair in state.Combatants)
            {
                combatants.Add(new CombatantOverview(
                    pair.Key,
                    pair.Value.Health,
                    pair.Key.Equals(_attacker),
                    isSelected: false));
            }

            var selectedTarget = IsSelectable(combatants, _sourceSnapshot.SelectedTarget)
                ? _sourceSnapshot.SelectedTarget
                : null;
            Publish(combatants, selectedTarget);
        }

        public bool SelectTarget(EntityId target)
        {
            ThrowIfDisposed();
            if (!IsSelectable(_sourceSnapshot.Combatants, target))
            {
                return false;
            }

            Publish(_sourceSnapshot.Combatants, target);
            return true;
        }

        public void ClearSelection()
        {
            ThrowIfDisposed();
            Publish(_sourceSnapshot.Combatants, selectedTarget: null);
        }

        public bool RequestCombatantDetails(EntityId combatantId)
        {
            ThrowIfDisposed();
            if (_flowActions == null || !ContainsCombatant(_sourceSnapshot.Combatants, combatantId))
            {
                return false;
            }

            _flowActions.RequestCombatantDetails(combatantId);
            return true;
        }

        public bool RequestStrike()
        {
            ThrowIfDisposed();
            if (!_sourceSnapshot.CanRequestStrike || !_sourceSnapshot.SelectedTarget.HasValue)
            {
                return false;
            }

            _commands.RequestStrike(_attacker, _sourceSnapshot.SelectedTarget.Value);
            return true;
        }

        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            _openDetails.Dispose();
            _selectedTarget.Dispose();
            _combatants.Dispose();
            _snapshot.Dispose();
        }

        private void Publish(IEnumerable<CombatantOverview> source, EntityId? selectedTarget)
        {
            var combatants = new List<CombatantOverview>();
            foreach (var combatant in source)
            {
                combatants.Add(new CombatantOverview(
                    combatant.CombatantId,
                    combatant.Health,
                    combatant.IsAttacker,
                    selectedTarget.HasValue && combatant.CombatantId.Equals(selectedTarget.Value)));
            }

            _sourceSnapshot = new ReferenceCombatOverviewSnapshot(
                combatants,
                selectedTarget,
                selectedTarget.HasValue);
            SynchronizeCombatants(combatants);
            _selectedTarget.TrySet(new CombatantSelection(selectedTarget));
            _openDetails.RefreshCanExecute();
            _snapshot.Publish(_sourceSnapshot);
        }

        private bool IsSelectable(IReadOnlyList<CombatantOverview> combatants, EntityId? target)
        {
            if (!target.HasValue || target.Value.Equals(_attacker))
            {
                return false;
            }

            foreach (var combatant in combatants)
            {
                if (combatant.CombatantId.Equals(target.Value))
                {
                    return true;
                }
            }

            return false;
        }

        private void SynchronizeCombatants(IReadOnlyList<CombatantOverview> desired)
        {
            var index = 0;
            while (index < desired.Count)
            {
                var current = _combatants.Snapshot;
                if (index >= current.Count)
                {
                    _combatants.Add(desired[index]);
                }
                else if (current[index].CombatantId.Equals(desired[index].CombatantId))
                {
                    if (!current[index].Equals(desired[index]))
                    {
                        _combatants.Replace(index, desired[index]);
                    }
                }
                else
                {
                    var existingIndex = FindCombatantIndex(current, desired[index].CombatantId, index + 1);
                    if (existingIndex >= 0)
                    {
                        _combatants.Move(existingIndex, index);
                        if (!_combatants.Snapshot[index].Equals(desired[index]))
                        {
                            _combatants.Replace(index, desired[index]);
                        }
                    }
                    else
                    {
                        _combatants.Add(desired[index]);
                        _combatants.Move(_combatants.Snapshot.Count - 1, index);
                    }
                }

                index++;
            }

            while (_combatants.Snapshot.Count > desired.Count)
            {
                _combatants.RemoveAt(_combatants.Snapshot.Count - 1);
            }
        }

        private static int FindCombatantIndex(
            IReadOnlyList<CombatantOverview> combatants,
            EntityId combatantId,
            int startIndex)
        {
            for (var index = startIndex; index < combatants.Count; index++)
            {
                if (combatants[index].CombatantId.Equals(combatantId))
                {
                    return index;
                }
            }

            return -1;
        }

        private static bool ContainsCombatant(
            IReadOnlyList<CombatantOverview> combatants,
            EntityId combatantId)
        {
            foreach (var combatant in combatants)
            {
                if (combatant.CombatantId.Equals(combatantId))
                {
                    return true;
                }
            }

            return false;
        }

        private void ThrowIfDisposed()
        {
            if (_isDisposed)
            {
                throw new ObjectDisposedException(nameof(ReferenceCombatOverviewPageViewModel));
            }
        }
    }
}
