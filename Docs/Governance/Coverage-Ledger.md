# Coverage Ledger

## Scope

Platform Skeleton and Stable Protocols provides engine-independent contracts, module profile validation, explicit lifecycle ownership, bounded startup diagnostics, ordered local messaging, and a pure C# test composition.

Binding, Integration Event Bus, persistence, resources, telemetry, networking, and rule-state commit isolation are outside this delivery.

## Change Evidence

| Commit | Behavior | Automated Evidence |
|---|---|---|
| `ee5d061` | Stable Kernel and Contracts protocols | `PlatformProtocolTests` |
| `6ee8887` | Profile validation and module lifecycle ownership | `ModuleVerificationTests` |
| `e383997` | Ordered messaging and scoped subscription ownership | `MessagingVerificationTests` |
| `c72a067` | Pure C# profile composition and startup diagnostics | `TestCompositionTests` |
| `ecddea7` | Result, exception, and cancellation separation | `PlatformProtocolTests.FailureExceptionAndCancellationRemainDistinct` |

## Verification Baseline

| Gate | Command or Evidence | Result |
|---|---|---|
| Headless contracts | `dotnet test Tools/Weave.Headless.Tests/Weave.Headless.Tests.csproj --configuration Release` | Pass, nineteen tests |
| Unity EditMode contracts | `Build/platform-test-results.xml` | Pass, nineteen tests |
| Unity compilation | `Build/platform-unity-tests.log` | Pass, Unity `2022.3.62f3c1`, C# `9.0` |
| Implementation naming | `Tools/Verify-ImplementationNaming.ps1` | Pass |
| Engine dependency boundary | `ArchitectureBoundaryTests.EngineIndependentSourcesAvoidUnityDependencies` | Pass |
| Assembly dependency boundary | `ArchitectureBoundaryTests.RuntimeAssemblyDefinitionsExcludeEngineReferences` | Pass |
| Metadata integrity | Unique package `.meta` GUID scan and asmdef JSON parse | Pass |

## Quality Coverage

| Scenario | Disposition | Stable Contract | Evidence | Commit | Verifier | Closure Target |
|---|---|---|---|---|---|---|
| QS-27 | Pass | Core composition has no Unity container dependency | `TestCompositionTests.ProfileRunsWithoutAnEngineContainer` | `c72a067` | Independent Verifier | Complete |
| QS-28 | Contract Baseline | Envelopes and handlers use explicit stable ordering keys | `MessagingVerificationTests.DomainDispatchUsesEnvelopeAndHandlerStableOrder` | `e383997` | Independent Verifier | Deterministic Rules Closure |
| QS-29 | Contract Baseline | Runtime handlers continue after ordinary failures and report ordered failure details | `MessagingVerificationTests.RuntimeDispatchAggregatesFailuresAfterHealthyHandlersRun` | `e383997` | Independent Verifier | Deterministic Rules Closure |
| QS-36 | Pass | Messaging registries remain internal and tests consume public contracts | `MessagingVerificationTests.MessagingRegistriesRemainOutsideThePublicContract` | `e383997` | Independent Verifier | Complete |
| QS-37 | Pass | Expected failure, programming error, and cancellation remain distinct | `PlatformProtocolTests.FailureExceptionAndCancellationRemainDistinct`; `ModuleVerificationTests.StartupCancellationDisposesCreatedModulesInReverseDependencyOrder` | `ecddea7`, `6ee8887` | Independent Verifier | Complete |
| QS-38 | Pass | Strong identifiers expose no implicit cross-type conversion | `PlatformProtocolTests.StrongIdentifiersDoNotExposeCrossTypeConversions` | `ee5d061` | Independent Verifier | Complete |
| QS-40 | Pass | Rejected profiles produce bounded structured startup diagnostics with version context | `TestCompositionTests.RejectedProfileProducesBufferedStartupDiagnostics`; `PlatformProtocolTests.BootstrapDiagnosticsRemainBoundedAndFlushInOrder` | `c72a067`, `ee5d061` | Independent Verifier | Complete |
| QS-41 | Pass | Shared sources compile under the declared C# baseline in Headless and Unity hosts | Headless and Unity verification baseline | `c72a067` | Independent Verifier | Complete |
| QS-42 | Deferred | Thread ownership and explicit synchronization points require a real rule-state writer | No platform placeholder was introduced | Not applicable | Rules Runtime owner | Deterministic Rules Closure |

## Contract Boundaries

QS-28 does not claim authoritative state commit ordering or state-hash stability. QS-29 does not claim isolation between committed authoritative state and non-authoritative consumers. Those guarantees require the real rule-state writer and are assigned to Deterministic Rules Closure.

QS-42 remains deferred because this delivery has no aggregate writer or background adapter result entering rule state. Introducing a scheduler placeholder would not provide valid evidence.
