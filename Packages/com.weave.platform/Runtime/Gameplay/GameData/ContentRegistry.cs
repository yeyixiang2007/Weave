#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.GameData
{
    public sealed class ContentRegistry
    {
        private readonly IReadOnlyDictionary<ContentId, Definition> _definitionsById;

        public ContentRegistry(GameDataVersion version, IEnumerable<Definition> definitions)
        {
            if (!version.IsSpecified)
            {
                throw new ArgumentException("Game data version is required.", nameof(version));
            }

            if (definitions == null)
            {
                throw new ArgumentNullException(nameof(definitions));
            }

            var sortedDefinitions = new SortedDictionary<ContentId, Definition>();
            foreach (var definition in definitions)
            {
                if (definition == null)
                {
                    throw new ArgumentException("Definitions cannot contain null values.", nameof(definitions));
                }

                if (sortedDefinitions.ContainsKey(definition.Id))
                {
                    throw new ArgumentException(
                        $"Definition '{definition.Id}' is registered more than once.", nameof(definitions));
                }

                sortedDefinitions.Add(definition.Id, definition);
            }

            Version = version;
            _definitionsById = new ReadOnlyDictionary<ContentId, Definition>(sortedDefinitions);
            Definitions = new ReadOnlyCollection<Definition>(new List<Definition>(sortedDefinitions.Values));
        }

        public GameDataVersion Version { get; }

        public IReadOnlyList<Definition> Definitions { get; }

        public Result VerifyForExecution(GameDataVersion? requiredVersion)
        {
            if (!requiredVersion.HasValue || !requiredVersion.Value.IsSpecified)
            {
                return Result.Failure(GameDataErrors.VersionMissing());
            }

            return requiredVersion.Value == Version
                ? Result.Success()
                : Result.Failure(GameDataErrors.VersionMismatch(requiredVersion.Value, Version));
        }

        public bool TryGet<TDefinition>(ContentId id, out TDefinition definition)
            where TDefinition : Definition
        {
            if (_definitionsById.TryGetValue(id, out var registered)
                && registered is TDefinition typedDefinition)
            {
                definition = typedDefinition;
                return true;
            }

            definition = null!;
            return false;
        }

        public Result<TDefinition> Resolve<TDefinition>(ContentId id)
            where TDefinition : Definition
        {
            if (!_definitionsById.TryGetValue(id, out var registered))
            {
                return Result<TDefinition>.Failure(GameDataErrors.DefinitionMissing(id));
            }

            return registered is TDefinition typedDefinition
                ? Result<TDefinition>.Success(typedDefinition)
                : Result<TDefinition>.Failure(GameDataErrors.DefinitionTypeMismatch<TDefinition>(id));
        }
    }
}
