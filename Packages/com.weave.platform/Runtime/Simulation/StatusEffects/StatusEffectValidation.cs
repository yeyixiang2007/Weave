#nullable enable

using System;
using System.Collections.Generic;
using Weave.Contracts;

namespace Weave.Simulation.StatusEffects
{
    public interface IStatusOperationExecutor
    {
        ContentId OperationId { get; }
        void Execute(in StatusOperationRequest request);
    }

    public sealed class StatusOperationRegistry
    {
        private readonly Dictionary<ContentId, IStatusOperationExecutor> _executors = new Dictionary<ContentId, IStatusOperationExecutor>();

        public void Register(IStatusOperationExecutor executor)
        {
            if (executor == null) throw new ArgumentNullException(nameof(executor));
            if (_executors.ContainsKey(executor.OperationId)) throw new InvalidOperationException("Status operation identifiers must be unique.");
            _executors.Add(executor.OperationId, executor);
        }

        public bool Contains(ContentId operationId) => _executors.ContainsKey(operationId);

        public void Execute(in StatusOperationRequest request)
        {
            if (!_executors.TryGetValue(request.OperationId, out var executor)) throw new InvalidOperationException("No registered status operation matches '" + request.OperationId.Value + "'.");
            executor.Execute(request);
        }
    }

    public static class StatusEffectDefinitionValidator
    {
        public static IReadOnlyList<string> Validate(StatusEffectDefinition definition, StatusOperationRegistry operations)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            if (operations == null) throw new ArgumentNullException(nameof(operations));
            var errors = new List<string>();
            var modifierKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var modifier in definition.Modifiers)
            {
                if (!modifierKeys.Add(modifier.StableKey)) errors.Add("modifier.key.duplicate:" + modifier.StableKey);
            }

            foreach (var trigger in definition.Triggers)
            {
                var actionKeys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var action in trigger.Actions)
                {
                    if (!actionKeys.Add(action.StableKey)) errors.Add("action.key.duplicate:" + action.StableKey);
                    if (action.Kind == StatusActionKind.InvokeOperation && !operations.Contains(action.TargetId!.Value)) errors.Add("operation.missing:" + action.TargetId.Value.Value);
                    if (action.Kind == StatusActionKind.ApplyStatus && action.TargetId!.Value.Equals(definition.Id)) errors.Add("action.self-application:" + definition.Id.Value);
                }
            }

            return errors.AsReadOnly();
        }
    }
}
