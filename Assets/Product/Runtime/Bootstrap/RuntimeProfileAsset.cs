#nullable enable

using System;
using System.Collections.Generic;
using UnityEngine;
using Weave.Contracts;

namespace Weave.Unity.Bootstrap
{
    [CreateAssetMenu(menuName = "Weave/Runtime Profile", fileName = "RuntimeProfile")]
    public sealed class RuntimeProfileAsset : ScriptableObject
    {
        [SerializeField] private string profileName = "reference-combat-local";
        [SerializeField] private string releaseVersion = "release.reference";
        [SerializeField] private string ruleSetVersion = "ruleset.reference-combat";
        [SerializeField] private string gameDataVersion = "gamedata.reference-combat";
        [SerializeField] private string saveVersion = "save.reference-combat";
        [SerializeField] private string replayVersion = "replay.reference-combat";
        [SerializeField] private int diagnosticCapacity = 64;
        [SerializeField] private ProductCompositionAsset? productComposition;

        public string ProfileName => profileName;

        public int DiagnosticCapacity => diagnosticCapacity;

        public ProductCompositionAsset? ProductComposition => productComposition;

        public bool TryGetVersion(out VersionMetadata version)
        {
            try
            {
                version = new VersionMetadata(
                    releaseVersion,
                    ruleSetVersion,
                    gameDataVersion,
                    saveVersion,
                    replayVersion);
                return true;
            }
            catch (ArgumentException)
            {
                version = default;
                return false;
            }
        }

        public IReadOnlyList<StartupDiagnostic> ValidateForStartup()
        {
            var diagnostics = new List<StartupDiagnostic>();
            var version = TryGetVersion(out var declaredVersion)
                ? declaredVersion
                : UnavailableVersion;

            if (string.IsNullOrWhiteSpace(profileName))
            {
                diagnostics.Add(CreateDiagnostic(
                    "bootstrap.profile.name_required",
                    "Runtime profile name is required.",
                    version));
            }

            if (!TryGetVersion(out _))
            {
                diagnostics.Add(CreateDiagnostic(
                    "bootstrap.profile.version_required",
                    "Runtime profile version metadata is incomplete.",
                    version));
            }

            if (diagnosticCapacity <= 0)
            {
                diagnostics.Add(CreateDiagnostic(
                    "bootstrap.profile.diagnostic_capacity_invalid",
                    "Runtime profile diagnostic capacity must be positive.",
                    version));
            }

            if (productComposition == null)
            {
                diagnostics.Add(CreateDiagnostic(
                    "bootstrap.profile.composition_required",
                    "Runtime profile requires a product composition.",
                    version));
            }

            return diagnostics;
        }

        private static StartupDiagnostic CreateDiagnostic(string code, string message, VersionMetadata version) =>
            new StartupDiagnostic(
                DateTimeOffset.UtcNow,
                StartupDiagnosticSeverity.Error,
                code,
                message,
                new TraceId(Guid.NewGuid()),
                version);

        internal static VersionMetadata UnavailableVersion { get; } = new VersionMetadata(
            "release.unavailable",
            "ruleset.unavailable",
            "gamedata.unavailable",
            "save.unavailable",
            "replay.unavailable");
    }
}
