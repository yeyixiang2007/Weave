#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace Weave.Modules
{
    public enum AuthorityModel
    {
        Local,
        Server,
        Shared
    }

    public enum DeterminismLevel
    {
        Unspecified,
        BestEffort,
        Deterministic
    }

    public enum ServiceLifetime
    {
        Singleton,
        Transient
    }

    public sealed class ModuleDependency
    {
        public ModuleDependency(string moduleId, VersionRequirement version)
        {
            ModuleId = RequireName(moduleId, nameof(moduleId));
            Version = version;
        }

        public string ModuleId { get; }

        public VersionRequirement Version { get; }

        private static string RequireName(string value, string parameterName)
        {
            return string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Module identifier is required.", parameterName)
                : value.Trim();
        }
    }

    public sealed class ServiceDeclaration
    {
        public ServiceDeclaration(Type serviceType, Type implementationType, ServiceLifetime lifetime = ServiceLifetime.Singleton)
        {
            ServiceType = serviceType ?? throw new ArgumentNullException(nameof(serviceType));
            ImplementationType = implementationType ?? throw new ArgumentNullException(nameof(implementationType));
            Lifetime = lifetime;
        }

        public Type ServiceType { get; }

        public Type ImplementationType { get; }

        public ServiceLifetime Lifetime { get; }
    }

    public sealed class ModuleManifest
    {
        public ModuleManifest(
            string id,
            SemanticVersion version,
            Type implementationType,
            AuthorityModel authority,
            DeterminismLevel determinism,
            IEnumerable<string>? capabilities = null,
            IEnumerable<ModuleDependency>? dependencies = null,
            IEnumerable<ServiceDeclaration>? services = null)
        {
            Id = string.IsNullOrWhiteSpace(id)
                ? throw new ArgumentException("Module identifier is required.", nameof(id))
                : id.Trim();
            Version = version;
            ImplementationType = implementationType ?? throw new ArgumentNullException(nameof(implementationType));
            Authority = authority;
            Determinism = determinism;
            Capabilities = NormalizeCapabilities(capabilities);
            Dependencies = (dependencies ?? Array.Empty<ModuleDependency>()).ToArray();
            Services = (services ?? Array.Empty<ServiceDeclaration>()).ToArray();
        }

        public string Id { get; }

        public SemanticVersion Version { get; }

        public Type ImplementationType { get; }

        public AuthorityModel Authority { get; }

        public DeterminismLevel Determinism { get; }

        public IReadOnlyList<string> Capabilities { get; }

        public IReadOnlyList<ModuleDependency> Dependencies { get; }

        public IReadOnlyList<ServiceDeclaration> Services { get; }

        private static IReadOnlyList<string> NormalizeCapabilities(IEnumerable<string>? capabilities)
        {
            if (capabilities == null)
            {
                return Array.Empty<string>();
            }

            return capabilities
                .Where(capability => !string.IsNullOrWhiteSpace(capability))
                .Select(capability => capability.Trim())
                .Distinct(StringComparer.Ordinal)
                .OrderBy(capability => capability, StringComparer.Ordinal)
                .ToArray();
        }
    }

    public sealed class ModuleProfile
    {
        public ModuleProfile(string name, IEnumerable<ModuleManifest> modules)
        {
            Name = string.IsNullOrWhiteSpace(name)
                ? throw new ArgumentException("Profile name is required.", nameof(name))
                : name.Trim();
            Modules = (modules ?? throw new ArgumentNullException(nameof(modules))).ToArray();
        }

        public string Name { get; }

        public IReadOnlyList<ModuleManifest> Modules { get; }
    }
}
