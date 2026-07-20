#nullable enable

using Weave.Contracts;
using Weave.Kernel;

namespace Weave.GameData
{
    public static class GameDataErrors
    {
        public const string VersionMissingCode = "gamedata.version_missing";
        public const string VersionMismatchCode = "gamedata.version_mismatch";
        public const string DefinitionMissingCode = "gamedata.definition_missing";
        public const string DefinitionTypeMismatchCode = "gamedata.definition_type_mismatch";

        public static Error VersionMissing()
        {
            return new Error(VersionMissingCode, ErrorCategory.Compatibility,
                "A game data version is required before rule execution.", false);
        }

        public static Error VersionMismatch(GameDataVersion required, GameDataVersion available)
        {
            return new Error(VersionMismatchCode, ErrorCategory.Compatibility,
                $"Game data version '{required}' was required, but '{available}' is available.", false);
        }

        public static Error DefinitionMissing(ContentId id)
        {
            return new Error(DefinitionMissingCode, ErrorCategory.NotFound,
                $"Definition '{id}' is not registered.", false);
        }

        public static Error DefinitionTypeMismatch<TDefinition>(ContentId id)
            where TDefinition : Definition
        {
            return new Error(DefinitionTypeMismatchCode, ErrorCategory.Compatibility,
                $"Definition '{id}' is not a {typeof(TDefinition).FullName}.", false);
        }
    }
}
