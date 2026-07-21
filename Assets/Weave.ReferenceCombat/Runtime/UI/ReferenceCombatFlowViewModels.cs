#nullable enable

using System;
using System.Threading.Tasks;
using Weave.Binding;
using Weave.Contracts;

namespace Weave.ReferenceCombat.UI
{
    public interface IReferenceCombatFlowActions
    {
        void RequestCombatantDetails(EntityId combatantId);

        void RequestDetailsBack();

        void RequestStrikeConfirmation(EntityId attacker, EntityId target);

        void CompleteStrikeConfirmation(StrikeConfirmationResult result);
    }

    public sealed class CombatantDetailsSnapshot : IEquatable<CombatantDetailsSnapshot>
    {
        public CombatantDetailsSnapshot(
            EntityId combatantId,
            int health,
            bool isAvailable,
            bool isAttacker,
            bool canRequestStrike)
        {
            CombatantId = combatantId;
            Health = health;
            IsAvailable = isAvailable;
            IsAttacker = isAttacker;
            CanRequestStrike = canRequestStrike;
        }

        public EntityId CombatantId { get; }

        public int Health { get; }

        public bool IsAvailable { get; }

        public bool IsAttacker { get; }

        public bool CanRequestStrike { get; }

        public bool Equals(CombatantDetailsSnapshot? other)
        {
            return other != null
                && CombatantId.Equals(other.CombatantId)
                && Health == other.Health
                && IsAvailable == other.IsAvailable
                && IsAttacker == other.IsAttacker
                && CanRequestStrike == other.CanRequestStrike;
        }

        public override bool Equals(object? obj) => Equals(obj as CombatantDetailsSnapshot);

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = CombatantId.GetHashCode();
                hash = (hash * 397) ^ Health;
                hash = (hash * 397) ^ IsAvailable.GetHashCode();
                hash = (hash * 397) ^ IsAttacker.GetHashCode();
                return (hash * 397) ^ CanRequestStrike.GetHashCode();
            }
        }
    }

    public sealed class ReferenceCombatDetailsPageViewModel : IDisposable
    {
        private readonly EntityId _attacker;
        private readonly EntityId _combatantId;
        private readonly IReferenceCombatFlowActions _flowActions;
        private readonly ObservableSnapshot<CombatantDetailsSnapshot> _snapshot;
        private readonly BindableProperty<CombatantDetailsSnapshot> _details;
        private readonly BindableCommand _back;
        private readonly BindableCommand _requestStrike;
        private bool _isDisposed;

        public ReferenceCombatDetailsPageViewModel(
            EntityId attacker,
            EntityId combatantId,
            IReferenceCombatFlowActions flowActions)
        {
            _attacker = attacker;
            _combatantId = combatantId;
            _flowActions = flowActions ?? throw new ArgumentNullException(nameof(flowActions));
            var initial = CreateUnavailableSnapshot();
            _snapshot = new ObservableSnapshot<CombatantDetailsSnapshot>(initial);
            _details = new BindableProperty<CombatantDetailsSnapshot>(initial);
            _back = new BindableCommand(
                _ =>
                {
                    RequestBack();
                    return Task.CompletedTask;
                });
            _requestStrike = new BindableCommand(
                _ =>
                {
                    RequestStrikeConfirmation();
                    return Task.CompletedTask;
                },
                () => _details.Current.CanRequestStrike);
        }

        public IReadOnlyObservableSnapshot<CombatantDetailsSnapshot> Snapshot => _snapshot;

        public IReadOnlyBindable<CombatantDetailsSnapshot> Details => _details;

        public IBindableCommand BackCommand => _back;

        public IBindableCommand RequestStrikeCommand => _requestStrike;

        public void Refresh(ReferenceCombatState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            ThrowIfDisposed();
            if (!state.Combatants.TryGetValue(_combatantId, out var combatant))
            {
                Publish(CreateUnavailableSnapshot());
                return;
            }

            var isAttacker = _combatantId.Equals(_attacker);
            Publish(new CombatantDetailsSnapshot(
                _combatantId,
                combatant.Health,
                isAvailable: true,
                isAttacker,
                canRequestStrike: !isAttacker));
        }

        public void RequestBack()
        {
            ThrowIfDisposed();
            _flowActions.RequestDetailsBack();
        }

        public bool RequestStrikeConfirmation()
        {
            ThrowIfDisposed();
            if (!_snapshot.Current.CanRequestStrike)
            {
                return false;
            }

            _flowActions.RequestStrikeConfirmation(_attacker, _combatantId);
            return true;
        }

        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            _requestStrike.Dispose();
            _back.Dispose();
            _details.Dispose();
            _snapshot.Dispose();
        }

        private CombatantDetailsSnapshot CreateUnavailableSnapshot()
        {
            var isAttacker = _combatantId.Equals(_attacker);
            return new CombatantDetailsSnapshot(
                _combatantId,
                health: 0,
                isAvailable: false,
                isAttacker,
                canRequestStrike: false);
        }

        private void Publish(CombatantDetailsSnapshot snapshot)
        {
            _details.TrySet(snapshot);
            _requestStrike.RefreshCanExecute();
            _snapshot.Publish(snapshot);
        }

        private void ThrowIfDisposed()
        {
            if (_isDisposed)
            {
                throw new ObjectDisposedException(nameof(ReferenceCombatDetailsPageViewModel));
            }
        }
    }

    public enum StrikeConfirmationOutcome
    {
        Confirmed,
        Cancelled
    }

    public sealed class StrikeConfirmationResult : IEquatable<StrikeConfirmationResult>
    {
        public StrikeConfirmationResult(
            EntityId attacker,
            EntityId target,
            StrikeConfirmationOutcome outcome)
        {
            Attacker = attacker;
            Target = target;
            Outcome = outcome;
        }

        public EntityId Attacker { get; }

        public EntityId Target { get; }

        public StrikeConfirmationOutcome Outcome { get; }

        public bool Equals(StrikeConfirmationResult? other)
        {
            return other != null
                && Attacker.Equals(other.Attacker)
                && Target.Equals(other.Target)
                && Outcome == other.Outcome;
        }

        public override bool Equals(object? obj) => Equals(obj as StrikeConfirmationResult);

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = Attacker.GetHashCode();
                hash = (hash * 397) ^ Target.GetHashCode();
                return (hash * 397) ^ (int)Outcome;
            }
        }
    }

    public sealed class StrikeConfirmationViewModel : IDisposable
    {
        private readonly EntityId _attacker;
        private readonly EntityId _target;
        private readonly IReferenceCombatOverviewCommands _commands;
        private readonly IReferenceCombatFlowActions _flowActions;
        private readonly BindableProperty<bool> _isCompleteBinding;
        private readonly BindableCommand _confirm;
        private readonly BindableCommand _cancel;
        private bool _isComplete;
        private bool _isDisposed;

        public StrikeConfirmationViewModel(
            EntityId attacker,
            EntityId target,
            IReferenceCombatOverviewCommands commands,
            IReferenceCombatFlowActions flowActions)
        {
            if (attacker.Equals(target))
            {
                throw new ArgumentException("A combatant cannot strike itself.", nameof(target));
            }

            _attacker = attacker;
            _target = target;
            _commands = commands ?? throw new ArgumentNullException(nameof(commands));
            _flowActions = flowActions ?? throw new ArgumentNullException(nameof(flowActions));
            _isCompleteBinding = new BindableProperty<bool>(false);
            _confirm = new BindableCommand(
                _ =>
                {
                    Confirm();
                    return Task.CompletedTask;
                },
                () => !_isComplete);
            _cancel = new BindableCommand(
                _ =>
                {
                    Cancel();
                    return Task.CompletedTask;
                },
                () => !_isComplete);
        }

        public EntityId Attacker => _attacker;

        public EntityId Target => _target;

        public bool IsComplete => _isComplete;

        public IReadOnlyBindable<bool> Completion => _isCompleteBinding;

        public IBindableCommand ConfirmCommand => _confirm;

        public IBindableCommand CancelCommand => _cancel;

        public bool Confirm()
        {
            ThrowIfDisposed();
            if (_isComplete)
            {
                return false;
            }

            _commands.RequestStrike(_attacker, _target);
            Complete(StrikeConfirmationOutcome.Confirmed);
            return true;
        }

        public bool Cancel()
        {
            ThrowIfDisposed();
            if (_isComplete)
            {
                return false;
            }

            Complete(StrikeConfirmationOutcome.Cancelled);
            return true;
        }

        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            _cancel.Dispose();
            _confirm.Dispose();
            _isCompleteBinding.Dispose();
        }

        private void Complete(StrikeConfirmationOutcome outcome)
        {
            _isComplete = true;
            _isCompleteBinding.TrySet(true);
            _confirm.RefreshCanExecute();
            _cancel.RefreshCanExecute();
            _flowActions.CompleteStrikeConfirmation(new StrikeConfirmationResult(
                _attacker,
                _target,
                outcome));
        }

        private void ThrowIfDisposed()
        {
            if (_isDisposed)
            {
                throw new ObjectDisposedException(nameof(StrikeConfirmationViewModel));
            }
        }
    }
}
