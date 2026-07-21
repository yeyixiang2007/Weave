# Modules

`Weave.Modules` defines module manifests, semantic versions, lifecycle contracts, and host diagnostics.

## Architecture

`ModuleHost` loads declared module manifests in stable order and coordinates startup/shutdown. Modules expose capabilities through contracts rather than reaching into sibling implementations.

## Boundaries

The module system is pure C# and does not load Unity assets or vendor services. Product composition supplies concrete module registrations.

## Key files

| File | Responsibility |
| --- | --- |
| `ModuleHost.cs` | Lifecycle orchestration. |
| `ModuleManifest.cs` | Module declaration. |
| `SemanticVersion.cs` | Version comparison. |
| `ModuleDiagnostics.cs` | Startup and lifecycle diagnostics. |

## Testing

Cover duplicate IDs, version compatibility, stable lifecycle order, failure recovery, and shutdown.
