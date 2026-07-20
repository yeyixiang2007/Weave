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
        public const string ClientVersionUnsupportedCode = "gamedata.client_version_unsupported";
        public const string RuleSetVersionUnsupportedCode = "gamedata.ruleset_version_unsupported";
        public const string SchemaVersionUnsupportedCode = "gamedata.schema_version_unsupported";
        public const string SchemaVersionMismatchCode = "gamedata.schema_version_mismatch";
        public const string BundleVersionMismatchCode = "gamedata.bundle_version_mismatch";
        public const string BinaryInvalidCode = "gamedata.binary_invalid";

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

        public static Error ClientVersionUnsupported(
            CompatibilityVersion available,
            CompatibilityVersion minimum)
        {
            return new Error(ClientVersionUnsupportedCode, ErrorCategory.Compatibility,
                $"Client version '{available}' is older than required version '{minimum}'.", false);
        }

        public static Error RuleSetVersionUnsupported(
            CompatibilityVersion available,
            CompatibilityRange supported)
        {
            return new Error(RuleSetVersionUnsupportedCode, ErrorCategory.Compatibility,
                $"Rule set version '{available}' is outside supported range '{supported}'.", false);
        }

        public static Error SchemaVersionUnsupported(
            GameDataSchemaVersion available,
            GameDataSchemaVersion required)
        {
            return new Error(SchemaVersionUnsupportedCode, ErrorCategory.Compatibility,
                $"Schema version '{available}' does not satisfy required version '{required}'.", false);
        }

        public static Error SchemaVersionMismatch(
            GameDataSchemaVersion bundle,
            GameDataSchemaVersion schema,
            GameDataSchemaVersion required)
        {
            return new Error(SchemaVersionMismatchCode, ErrorCategory.Compatibility,
                $"Bundle schema '{bundle}', loaded schema '{schema}', and required schema '{required}' do not match.", false);
        }

        public static Error BundleVersionMismatch(GameDataVersion bundle, GameDataVersion manifest)
        {
            return new Error(BundleVersionMismatchCode, ErrorCategory.Compatibility,
                $"Bundle game data version '{bundle}' does not match manifest version '{manifest}'.", false);
        }

        public static Error BinaryInvalid(string message)
        {
            return new Error(BinaryInvalidCode, ErrorCategory.Corruption, message, false);
        }
    }
}
