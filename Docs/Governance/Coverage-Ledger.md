# Coverage Ledger

## Scope

The verified runtime provides a pure C# reference combat path and ViewModel binding, plus a Unity host with a validated Bootstrap entry and a real additive Reference Combat Arena, VContainer composition, centralized frame execution, persisted keyboard and gamepad Input System overrides, cancellable additive SceneFlow, semantic presentation cues, and a real UGUI and TMP page flow. A committed StrikeResolved event drives a StrikeImpact cue through replaceable pure C# Audio and VFX contracts into Addressables-backed AudioSource and ParticleSystem adapters. The UI Router owns page and Modal stacks across Overview, Combatant Details, and Strike Confirmation while the UGUI Backend remains replaceable. Localization Adapter replacement, durable accessibility preferences, owner-thread accessibility dispatch, and validated recoverable Reference Combat checkpoints are part of the verified runtime contract.

Networking and a general-purpose Simulation framework remain outside this delivery. Persistence, resource contracts, settings layering, local integrity checks, and replaceable resource backends are covered below. Unity Addressables wiring remains behind the resource adapter contract. Status effects remain owned by the reference combat product. The independent Beacon RuleSet proves RuleSet extension without becoming another status-effect consumer.

## Change Evidence

| Commit | Behavior | Automated Evidence |
|---|---|---|
| `ee5d061` | Stable Kernel and Contracts protocols | `PlatformProtocolTests` |
| `6ee8887` | Profile validation and module lifecycle ownership | `ModuleVerificationTests` |
| `e383997` | Ordered messaging and scoped subscription ownership | `MessagingVerificationTests` |
| `c72a067` | Pure C# profile composition and startup diagnostics | `TestCompositionTests` |
| `ecddea7` | Result, exception, and cancellation separation | `PlatformProtocolTests.FailureExceptionAndCancellationRemainDistinct` |
| `0029b45` | Idempotent Application command dispatch and session coordination | `ApplicationVerificationTests` |
| `67b69bb` | Immutable definitions and execution-time GameData version gate | `GameDataVerificationTests` |
| `aa70059` | Fixed-tick Simulation, snapshots, state hash, debt, synchronization, and replay | `SimulationReplayVerificationTests` |
| `3def377` | Explicit MessagePack AOT formatter and Unity runtime dependencies | `SimulationReplayVerificationTests.ReplayUsesRegisteredAotFormatterWithoutDynamicFallback` |
| `2cf6f84` | Reference combat status effects, Headless runner, replay fixtures, and extension RuleSet | `ReferenceCombatVerificationTests` |
| `ae6e413` | Captured aggregate state rejects background mutation | `ReferenceCombatVerificationTests.CapturedCombatantRejectsBackgroundMutation` |
| `896a9e2` | Application programming failures remain exceptions | `ApplicationVerificationTests.UnexpectedCommandHandlerFailureRemainsAnException` |
| `7913141` | Failing Seeds are minimized and persisted by the Headless TestKit | `ReferenceCombatVerificationTests.SeedExplorerMinimizesAndSavesFailureFixture` |
| `3a6538e` | Immutable GameData loading, manifest compatibility, and explicit AOT definition codec | `ContentPipelineTests.BinaryCodecIsDeterministicAndRoundTripsStructuredAndGraphDefinitions` |
| `98fc249` | UTF-8 CSV validation, dedicated graph compilation, references, ranges, probabilities, cycles, and wire-key compatibility | `ContentCompilerTests`; `ContentPipelineTests` |
| `ac7e79e` | Deterministic artifacts, manifest hashes, path safety, and recoverable atomic publishing | `ContentPipelineTests` |
| `cabcb66` | Manifest Definition artifact length and hash verification before registry creation | `ContentPipelineTests.ManifestHashAndLengthAreVerifiedBeforeRuntimeRegistryCreation` |
| `78e95b0` | Dedicated graph source file parser with strict UTF-8 and structured records | `ContentPipelineTests.FileAuthoringSourcesCompileIntoDefinitionsAndManifest` |
| `7e5afdc` | File authoring fixtures, graph artifact determinism, and Unity binding artifact/hash stability after asset moves | `ContentPipelineTests`; `UnityAssetBindingTests` |
| `1d4e2f7` | Graph source metadata uniqueness and UTF-8 BOM handling | `ContentPipelineTests.GraphSourceAcceptsUtfEightBomAndRejectsRepeatedMetadata` |
| `56d07a0` | Physical filesystem interruption restores the previous release | `ContentPipelineTests.PhysicalPublishFailureRestoresPreviousRelease` |
| `fae743d`, `f8d048e` | Failed Application transactions roll back state, replay, receipts and random streams; background results merge by stable domain key | Application, Simulation and Reference Combat regression tests |
| `042157a` | Bootstrap enters a real additive Combat Arena and SceneScope releases before scene unload | Bootstrap EditMode and PlayMode lifecycle tests |
| `12e9647` | Reference Combat checkpoints validate immutable DTOs, restore before UI startup, serialize writes and recover the last valid file | Product persistence tests and full PlayMode runtime |
| `3d9fba7` | Keyboard and gamepad overrides persist through Device settings; shutdown cannot deadlock on a pending checkpoint | Product input binding and persistence shutdown tests |
| Persistence and resource security contracts | Recoverable local saves, resource provider contracts, layered settings, and content integrity checks | Headless contract suite, Product checkpoint tests and AOT save golden fixture |
| `f2d74bd` | Pinned Input System and VContainer package resolution | Unity package lock with the VContainer commit hash |
| `bff401a` | Centralized frame loop, owner-thread dispatcher, and input command mapping | `WeavePlayerLoopTests`; `InputCommandAdapterTests` |
| `8f48068` | Committed typed events map to semantic cues without affecting authority | `ReferenceCombatPresentationTests`; `PresentationFrameSystemTests` |
| `b651070`, `9e88dab` | Additive SceneFlow cancellation, replacement, scope cleanup, and Unity thread ownership | `SceneFlowLifecycleTests` |
| `1aae7f0`, `37b1467` | Validated VContainer Root, unique Bootstrap Scene, safe rejection, and runtime component binding | `BootstrapCompositionTests`; `BootstrapScenePlayModeTests` |
| `bfff7b2` | Input reaches rules, committed events, and presentation through the centralized runtime | `RuntimeChainTests.InputCommandBecomesCommittedEventAndPresentationCue` |
| `64b3e87` | Sustained Tick Debt and dependency leakage are independently verified | `SimulationReplayVerificationTests`; `ArchitectureBoundaryTests` |
| `e90da27` | UI contracts, capability validation, screen scope ownership, and replaceable routing | `UIRouterContractTests` |
| `ed41bc9` | Reflection-free binding and pure C# reference combat overview ViewModel | `BindingContractTests`; `ReferenceCombatOverviewViewModelTests` |
| `0b03f0f` | Replaceable Localization Adapter and accessibility policy contracts | `LocalizationAccessibilityContractTests` |
| `1c5997d` | UI, Binding, and Localization contract verification | Unity EditMode contract suite |
| `c26f7d1` | UGUI and TMP Backend with a real Bootstrap overview flow | `ReferenceCombatOverviewPagePlayModeTests` |
| `66ad234` | RTL shaping, product fonts, durable preferences, and lifecycle and thread ownership fixes | Localization, accessibility, and page regression suites |
| `e79f59c` | Rendered page, preference persistence, lifecycle, memory, and Golden verification | UI page PlayMode and Golden suites |
| `94a8c66` | Early Backend capability rejection and missing-translation diagnostics | `MissingRequiredCapabilityRejectsBackendBeforeOpeningAnyScreen`; `MissingTranslationUsesDeclaredFallbackAndReportsDiagnostic` |
| `4f0e767` | Live Gamepad navigation, open-page Localization Adapter replacement, and managed collection observation | `RealPageSupportsLongRtlTextGamepadFocusAndReducedMotion`; `ReplacingLocalizationAdapterRerendersOpenPageDirectionFontAndText`; `RepeatedPageVisitsReleaseUnityObjectsAndBoundResources` |
| `37728a5` | Owned page and Modal stacks, route presence policy, lifecycle diagnostics, focus restoration, input blocking, cancellation cleanup, and Backend replacement release | `UIRouterContractTests` |
| `35d54e0` | Immutable Combatant Details and Strike Confirmation ViewModels with pure C# flow actions | `ReferenceCombatFlowViewModelTests` |
| `77467ac` | Real UGUI Overview to Details to confirmation flow with Gamepad Back, Submit, localization, RTL, Safe Area, and reduced motion | `ReferenceCombatNavigationPlayModeTests` |
| `b98ea96` | Modal isolation rejects page stack mutation, restores focus after failed entry, and blocks pointer input while preserving the rendered page | `OpenModalRejectsPageStackMutationUntilModalCloses`; `FailedModalEnterRestoresPageFocus`; `ModalCancelBlocksPageInputAndRestoresTriggerFocus` |
| `e5a6881` | Failed navigation restores focus only while the Router still owns the original entry and ignores late Enter completion after hard teardown | `CloseDuringDeferredModalEnterDoesNotRestoreReleasedPageFocus` |
| `fbb12c4` | Typed property, list, command, scheduler, and screen-context binding drive incremental Reference Combat rows and commands without reflection | `BindingCoreContractTests`; `UIRouterContractTests`; full UI regression |
| `c9434a8` | ContentId-backed Addressables Details and Confirmation views use owned handles, cancellable transitions, graceful close, stable focus, and product lifecycle release | `UIViewRouterContractTests`; `ReferenceCombatNavigationPlayModeTests`; full UI regression and Golden |
| `b2995b1` | Stable StrikeImpact ContentIds load real audio and VFX assets through the official Addressables adapter, with reproducible catalog and player-content builds | Addressables content build; `AddressablesAssetProviderTests`; StrikeImpact PlayMode |
| `c066794` | Bounded AudioSource and ParticleSystem adapters consume committed StrikeImpact cues with cancellation, policy skips, pooling, diagnostics, fault isolation, and deterministic disposal | `UnityAudioVfxBackendTests`; `RuntimeChainTests`; StrikeImpact PlayMode |
| `6466967` | Real StrikeImpact page-flow verification covers Addressables playback, preference isolation, capacity pressure, backend cancellation and failure, long-loop collection, and runtime resource release | `ReferenceCombatStrikeImpactPlayModeTests`; `UnityAudioVfxBackendTests`; `RuntimeChainTests`; `PresentationFrameSystemTests` |

## Fixed Demonstration

| Dimension | Value |
|---|---|
| Release | `release.reference` |
| RuleSet | `ruleset.reference-combat` |
| GameData | `gamedata.reference-combat` |
| Seed | `12648430` (`0xC0FFEE`) |
| Command | `ce6bc185-0df3-4e22-b196-487920e28a90`, `strike.reference-combat` |
| Golden replay | `Assets/Weave.ReferenceCombat/Tests/Fixtures/reference-combat-golden.msgpack` |
| Archived replay | `Assets/Weave.ReferenceCombat/Tests/Fixtures/reference-combat-archived.msgpack` |
| Saved failing seed | `Assets/Weave.ReferenceCombat/Tests/Fixtures/recursive-budget.seed` |

## Verification Baseline

| Gate | Command or Evidence | Result |
|---|---|---|
| Headless | `dotnet test Tools/Weave.Headless.Tests/Weave.Headless.Tests.csproj --configuration Release --no-restore -m:1` | Pass, 226 tests |
| Unity EditMode | `Build/ci-editmode-results.xml` | Pass, 259 tests |
| Unity PlayMode | `Build/ci-playmode-results.xml` | Pass, 32 tests, graphical Golden and acceptance capture included |
| Locked restore | `dotnet restore Tools/Weave.Headless.Tests/Weave.Headless.Tests.csproj --locked-mode` | Pass, SDK `9.0.301` and NuGet lock enforced |
| Repository baseline | `Tools/Verify-RepositoryBaseline.ps1` | Pass, Unity/SDK/package pins, asmdef boundary, third-party hashes and governance assets |
| UI View Contract | `Build/ui-view-contract-results.xml` | Pass, 5 tests |
| StrikeImpact PlayMode | `Build/strike-presentation-playmode-results.xml` | Pass, real Addressables audio and VFX, bounded churn, and release |
| Addressables content | `Build/strike-presentation-addressables.log` | Pass, player content built successfully with Addressables 1.21.21 |
| UI navigation Contract | `Build/ui-navigation-contract-results.xml` | Pass, 20 tests |
| UI navigation PlayMode | `Build/ui-navigation-playmode-results.xml` | Pass, 8 tests |
| UI page PlayMode | `Build/ui-page-regression-results.xml` | Pass, 7 tests |
| UI page Golden | `Build/ui-page-golden-results.xml`; `Assets/Product/Tests/Fixtures/desktop-landscape-reference-combat.png` | Pass, rendered desktop landscape reference matches the representative baseline |
| Unity compilation | Current EditMode and PlayMode result artifacts | Pass, Unity `2022.3.62f3c1`, C# `9.0` |
| Implementation naming | `Tools/Verify-ImplementationNaming.ps1` | Pass |
| Engine dependency boundary | `ArchitectureBoundaryTests.EngineIndependentSourcesAvoidUnityDependencies` | Pass |
| Assembly dependency boundary | `ArchitectureBoundaryTests.RuntimeAssemblyDefinitionsExcludeEngineReferences` | Pass |
| Replay serialization policy | Explicit `ReplayDocumentFormatter`; no dynamic type fallback | Pass |
| Metadata integrity | Unique package and product `.meta` GUID scan with asmdef JSON parse | Pass |
| Independent combinations | Reordered definitions and handlers, uneven frame deltas, duplicate command, recursive effect, background writes, missing GameData, archived fixture | Pass |

## Test Coverage

| Test Domain | Disposition | Evidence |
|---|---|---|
| Domain unit | Pass | `ModifierPipelineUsesDeclaredStageOrderAndStableKeys`; `RecursiveEffectBudgetRejectsWithoutPartialCommit` |
| Simulation scenario | Pass | `FrameDeltaPartitionDoesNotChangeCanonicalOutcome`; `RuntimeHandlerFailureDoesNotRollbackOrRedeliverCommittedEvents` |
| Headless and Seed Explorer | Pass | `FixedEvidenceCarriesPinnedVersionsSeedCommandAndContent`; `SavedRecursiveSeedReproducesBudgetRejection`; `SeedExplorerMinimizesAndSavesFailureFixture` |
| Replay | Pass | `GoldenReplayFixtureLoadsFromDiskAndReachesRecordedHash`; `ArchivedReplayVersionIsRejected` |
| Content authoring and compilation | Pass | `ContentPipelineTests.FileAuthoringSourcesCompileIntoDefinitionsAndManifest`; `ContentCompilerTests` |
| Content serialization and publishing | Pass | Golden fixtures, artifact ordering, manifest integrity, physical publish, interruption recovery |
| Unity Asset Binding | Pass | `UnityAssetBindingTests` compares binding bytes and Manifest hashes before and after GUID-preserving asset move |
| Unity runtime chain | Pass | `RuntimeChainTests.InputCommandBecomesCommittedEventAndPresentationCue`; `BootstrapScenePlayModeTests.BootstrapSceneStartsValidatedRuntime` |
| Scene lifecycle | Pass | `SceneFlowLifecycleTests` covers cancellation, timeout, late lease release, replacement and owner-thread rejection; `BootstrapScenePlayModeTests` proves real Arena activation, Scope release and scene unload |
| Product persistence | Pass | Reference Combat DTO validation, hash-protected atomic files, recovery fallback, checkpoint restore and post-restore continuation |
| Input rebinding | Pass | Stable action and binding identifiers preserve keyboard and gamepad overrides across map recreation; malformed settings fall back to defaults |
| Presentation authority | Pass | `ReferenceCombatPresentationTests` proves cue failures do not roll back or replay committed rules |
| Binding lifecycle | Pass | `RepeatedBindingLifetimeLeavesNoObserversConnected`; idempotent unbind and disposal checks |
| UI Router and Backend replacement | Pass | `ReplacingBackendClosesActiveScreenBeforeNewBackendUse`; `RouterReplacementPreservesBackendEventSystemAndFocus` |
| Page and Modal navigation | Pass | Push, Pop, Replace, Reset, route presence, stacked Modal Back priority, lifecycle ordering, failed-entry recovery, and page mutation rejection while a Modal is open |
| Pure C# ViewModel boundary | Pass | `ViewModelFieldsDoNotRetainUnityObjectsOrMutableDomainEntities`; immutable snapshot and identifier assertions |
| Combat flow ViewModels | Pass | Details selection remains immutable; confirmation Cancel sends no command; confirmation sends the strike command once and publishes its result |
| Localization fallback and replacement | Pass | `MissingTranslationUsesDeclaredFallbackAndReportsDiagnostic`; `ReplacingLocalizationAdapterPublishesNewLongRtlTextProfile`; `ReplacingLocalizationAdapterRerendersOpenPageDirectionFontAndText` |
| Accessibility persistence and dispatch | Pass | `DurableSelectionSurvivesCoordinatorRecreation`; `SynchronizationContextDispatcherPostsChangedToOwnerContext`; disposal cancellation tests; Remote-default precedence checks |
| Real UGUI and TMP page | Pass | Bootstrap overview flow binds localized immutable state through `UGUIScreenBackend` |
| Real UGUI vertical flow | Pass | Overview opens Combatant Details; Back restores page state and focus; confirmation Cancel and Confirm close the Modal; Confirm changes application state |
| Modal input and focus | Pass | Modal keeps Details rendered, blocks pointer and Gamepad Submit on the page, closes before page Back, and restores the initiating control |
| Visual, RTL, controller, and reduced motion | Pass | Long RTL text, product fonts, Safe Area, zero-duration reduced motion, live Gamepad navigation, and representative Golden rendering |
| Memory, GC, and resource release | Pass | Overview and navigation churn suites release Unity views, bindings, screen scopes, scenes, Backend EventSystem, and collectible managed references within declared budgets |

## Quality Coverage

### Unity Runtime Traceability

| Requirement | Commit | Test | Result Artifact | Verifier |
|---|---|---|---|---|
| QS-27 | `c72a067`, `bff401a` | `ProfileRunsWithoutAnEngineContainer`; `EngineIndependentAssembliesRejectContainerAndInputSystemDependencies` | `Build/unity-editmode-regression-results.xml` | Independent Verifier |
| QS-33 | `b651070`, `9e88dab` | `SceneFlowLifecycleTests` | `Build/unity-playmode-results.xml` | Independent Verifier |
| QS-39 | `64b3e87` | `SustainedTickDebtHonorsEveryFrameBudgetAndEventuallyAdvancesEveryTick` | `Build/unity-editmode-regression-results.xml` | Independent Verifier |
| QS-40 | `1aae7f0`, `bfff7b2`, `37b1467` | `BootstrapCompositionTests`; `BootstrapScenePlayModeTests` | `Build/unity-editmode-regression-results.xml`; `Build/unity-playmode-results.xml` | Independent Verifier |
| QS-42 | `bff401a`, `9e88dab`, `64b3e87` | `BackgroundThreadCannotRunThePlayerLoopOrDrainUnityWork`; `BackgroundSceneLoadIsRejectedBeforeUnityAccess`; `BackgroundResultsEnterOnlyThroughWriterSynchronizationPoint` | `Build/unity-editmode-regression-results.xml`; `Build/unity-playmode-results.xml` | Independent Verifier |
| Input to Presentation | `bfff7b2` | `InputCommandBecomesCommittedEventAndPresentationCue` | `Build/unity-editmode-regression-results.xml` | Independent Verifier |
| QS-13 | `e90da27`, `e79f59c`, `37728a5`, `77467ac`, `b98ea96`, `e5a6881`, `c066794`, `6466967` | Cancellation and late lease release; Push, Pop, Replace, Reset and Modal stacks; failed-entry recovery; teardown races; repeated page, scene, and presentation resource release | `Build/ui-navigation-contract-results.xml`; `Build/strike-presentation-full-editmode-results.xml`; `Build/strike-presentation-full-playmode-results.xml` | Independent Verifier |
| QS-14 | `e90da27`, `ed41bc9`, `94a8c66`, `35d54e0`, `77467ac` | Router and pure C# ViewModels remain reusable under test Backend replacement while application and rule state remain intact | `Build/ui-navigation-contract-results.xml`; `Build/strike-presentation-full-editmode-results.xml`; `Build/strike-presentation-full-playmode-results.xml` | Independent Verifier |
| QS-18 | `e79f59c`, `4f0e767`, `37728a5`, `77467ac` | Page and Modal churn releases views, bindings, scopes, scenes, EventSystem, and collectible managed references within declared memory budgets | `Build/ui-page-regression-results.xml`; `Build/ui-navigation-playmode-results.xml` | Independent Verifier |
| QS-21 | `0b03f0f`, `66ad234`, `e79f59c`, `94a8c66`, `4f0e767`, `77467ac` | Open-page Adapter replacement, missing-key diagnostics, long RTL text, product fonts, contextual shaping, Details and Modal layout, and Golden rendering | `Build/strike-presentation-full-editmode-results.xml`; `Build/strike-presentation-full-playmode-results.xml`; Golden artifact | Independent Verifier |
| QS-22 | `0b03f0f`, `66ad234`, `e79f59c`, `77467ac`, `c066794`, `6466967` | Durable preferences, owner-thread policy dispatch, cancellation, reduced motion, Safe Area, Gamepad Submit and Cancel, and reduced-motion VFX suppression without changing the committed strike | `Build/strike-presentation-full-editmode-results.xml`; `Build/strike-presentation-full-playmode-results.xml` | Independent Verifier |
| QS-23 | `e90da27`, `94a8c66`, `37728a5` | Required Backend capabilities reject before opening any route in the page catalog | `Build/ui-navigation-contract-results.xml`; `Build/strike-presentation-full-editmode-results.xml` | Independent Verifier |
| QS-32 | `ed41bc9`, `1c5997d`, `e79f59c`, `35d54e0`, `77467ac` | Binding rebind, unbind, idempotent disposal, observer release, pure ViewModel retention, and collectibility under navigation churn | `Build/strike-presentation-full-editmode-results.xml`; `Build/strike-presentation-full-playmode-results.xml` | Independent Verifier |

| Scenario | Disposition | Stable Contract | Evidence | Verifier |
|---|---|---|---|---|
| QS-01 | Pass | A Buff combat completes without Unity dependencies | `FixedEvidenceCarriesPinnedVersionsSeedCommandAndContent` | Independent Verifier |
| QS-02 | Pass | Pinned versions, Seed, commands, event history, and final hash replay identically | `GoldenReplayFixtureLoadsFromDiskAndReachesRecordedHash` | Independent Verifier |
| QS-04 | Pass | An independent product RuleSet is added without modifying reference combat internals | `IndependentRuleSetRunsWithoutCombatStatusEffectTypes` | Independent Verifier |
| QS-10 | Pass | Recursive effects stop at a declared budget and leave authoritative state unchanged | `RecursiveEffectBudgetRejectsWithoutPartialCommit`; saved failing Seed | Independent Verifier |
| QS-12 | Pass | Replay evidence identifies Release, RuleSet, GameData, Seed, and Command | Fixed demonstration and golden replay | Independent Verifier |
| QS-27 | Pass | Core composition has no Unity container dependency | `TestCompositionTests.ProfileRunsWithoutAnEngineContainer` | Independent Verifier |
| QS-33 | Pass | Cancelled or disposed scene loads release late leases and cannot recreate scoped objects | `SceneFlowLifecycleTests`; `Build/unity-playmode-results.xml` | Independent Verifier |
| QS-28 | Pass | Rule events and handlers use stable ordering independent of registration order | `ContentInsertionOrderDoesNotChangeCanonicalOutcome`; independent mixed handler order | Independent Verifier |
| QS-29 | Pass | Non-authoritative handler failures occur after commit and do not roll back or redeliver state | `RuntimeHandlerFailureDoesNotRollbackOrRedeliverCommittedEvents` | Independent Verifier |
| QS-34 | Pass | Equivalent input and frame partitioning produce the same authoritative hash | `FrameDeltaPartitionDoesNotChangeCanonicalOutcome`; replay golden | Independent Verifier |
| QS-36 | Pass | Messaging registries remain internal and tests consume public contracts | `MessagingVerificationTests.MessagingRegistriesRemainOutsideThePublicContract` | Independent Verifier |
| QS-37 | Pass | Business rejection returns stable Result/Error while programming failures remain exceptions | `RejectedCommandUsesStableErrorWithoutCommitOrReplay`; `UnexpectedCommandHandlerFailureRemainsAnException` | Independent Verifier |
| QS-38 | Pass | Strong identifiers expose no implicit cross-type conversion | `PlatformProtocolTests.StrongIdentifiersDoNotExposeCrossTypeConversions` | Independent Verifier |
| QS-39 | Pass | Every frame honors the catch-up budget while retained Tick Debt eventually advances every authoritative tick | `FrameBudgetRetainsAuthoritativeTickDebt`; `SustainedTickDebtHonorsEveryFrameBudgetAndEventuallyAdvancesEveryTick` | Independent Verifier |
| QS-40 | Pass | Profile, Composition, Manifest, and content rejection remain at the safe entry with bounded versioned diagnostics | `BootstrapCompositionTests`; `Build/unity-editmode-regression-results.xml` | Independent Verifier |
| QS-41 | Pass | Shared sources compile under the declared Headless and Unity language baseline | Headless and Unity verification baseline | Independent Verifier |
| QS-42 | Pass | Aggregate writes, PlayerLoop, SceneManager, and presentation are owner-thread only; background results enter at synchronization points | `CapturedCombatantRejectsBackgroundMutation`; `BackgroundResultAppearsOnlyAtSynchronizationPoint`; `BackgroundSceneLoadIsRejectedBeforeUnityAccess`; `BackgroundThreadCannotRunThePlayerLoopOrDrainUnityWork` | Independent Verifier |
| QS-05 | Pass | UTF-8 CSV and dedicated graph source files compile through validation into stable definitions | `ContentPipelineTests.FileAuthoringSourcesCompileIntoDefinitionsAndManifest`; malformed source tests | Independent Verifier |
| QS-06 | Pass | References, ranges, probabilities, graph topology, and wire-key compatibility reject invalid content before artifacts | `ContentCompilerTests`; graph and schema fixture tests | Independent Verifier |
| QS-07 | Pass | Manifest compatibility, artifact length, and SHA-256 are verified before runtime registry construction | `ContentPipelineTests.ManifestHashAndLengthAreVerifiedBeforeRuntimeRegistryCreation` | Independent Verifier |
| QS-30 | Pass | MessagePack and Manifest bytes remain stable under source row, column, graph node, and edge reordering | Content pipeline determinism tests and golden fixtures | Independent Verifier |
| QS-31 | Pass | Invalid content and interrupted publishing do not expose a partial release | Invalid build, physical publish, and recovery tests | Independent Verifier |
| QS-03 | Pass | Local save storage is replaceable through injected contracts | Save round trip and adapter composition tests | Independent Verifier |
| QS-06 | Pass | Stable ContentId mappings survive address changes | Addressables catalog contract fixture | Independent Verifier |
| QS-08 | Pass | Supported save schemas migrate explicitly and preserve source data on failure | Migration preservation and failure tests | Independent Verifier |
| QS-17 | Pass | Interrupted or corrupted local writes recover the last valid envelope; Reference Combat restores a validated immutable checkpoint and continues from it | Persistence and Product checkpoint tests | Independent Verifier |
| QS-18 | Partial | Handle cancellation, timeout, duplicate release, bounded cache diagnostics, shared in-flight loading, caller-isolated cancellation, retained preload scopes, SceneScope release and Product Addressables teardown are implemented. Dependency-graph deduplication, retry policy and catalog switching are not implemented. | Headless resource contracts (230/230); Bootstrap lifecycle assertion; Unity full re-verification pending Editor project lock release | Independent Verifier |

## Decision Conformance

| Decision | Disposition | Evidence |
|---|---|---|
| ADR-006 | Pass | Fixed tick, explicit Seed, named random streams, stable scheduling, bounded catch-up, snapshots, state hash, and MessagePack replay are implemented in pure C# |
| ADR-011/012/017/021/032 | Partial | ContentId resources, Addressables boundary, versioned saves, layered settings, integrity checks, deterministic JSON/AOT fixtures, Product checkpoint recovery, shared Addressables loads and retained preload scopes are implemented. Dependency-graph deduplication, retry policy and catalog switching remain open. | Headless contract suite and Product verification; Unity re-verification pending Editor project lock release |

## Risk Status

| Risk | Status | Evidence |
|---|---|---|
| R-05 | Mitigated | Reference combat and Beacon have separate RuleSet implementations; Simulation contains no product type branches |
| R-06 | Mitigated | Effect operation and recursion budgets produce diagnostics and draft rollback; failing Seed is preserved |
| R-10 | Mitigated | Stable sort keys, integer authoritative values, reordered containers, uneven frame deltas, golden replay, and state hashes are verified |
| R-17 | Mitigated | Headless owns settlement; runtime handlers consume committed events and cannot control authoritative progress |
| R-28 | Mitigated | Commands use Application dispatch, rule events use deterministic product dispatch, and runtime failures use isolated consumer semantics |
| R-42 | Mitigated | Frame catch-up is capped and Tick Debt remains observable until recovered |
| R-45 | Mitigated | Host, Aggregate, Entity, and Effect mutations enforce owner-thread writes; background data enters only at synchronization points |
| Save and content tampering | Mitigated | Hash verification precedes decode; migration failures preserve source; invalid signatures are rejected | Persistence and settings security tests |
| Resource lifetime drift | Mitigated | Idempotent release, caller-isolated shared-load cancellation, shared Lease reference counting, retained preload scopes, bounded provider cache, Audio/VFX capacity, pooled instance ownership, long-loop managed collection, and zero Addressables handles after runtime disposal are contract-tested | Headless resource contracts; Bootstrap lifecycle assertion; `UnityAudioVfxBackendTests`; `ReferenceCombatStrikeImpactPlayModeTests` |
| Presentation policy and backend failure drift | Mitigated | Mute, VFX disable, reduced motion, capacity rejection, backend failure, and cancellation remain presentation-only diagnostics and cannot roll back a committed strike | `RuntimeChainTests`; `UnityAudioVfxBackendTests`; `ReferenceCombatStrikeImpactPlayModeTests` |
| UI Binding lifetime drift | Mitigated | Rebind, unbind, idempotent disposal, observer release, and GC collectibility are verified under navigation churn |
| Backend compatibility late failure | Mitigated | Required capabilities are validated before any screen is opened; Backend replacement closes the active screen first |
| Modal input escape | Mitigated | Page stack mutation is rejected while a Modal is open; pointer and Gamepad attacks cannot invoke the blocked page; focus returns after close or failed entry |
| Localization glyph and RTL rendering | Mitigated | Static Noto product fonts, fallback chains, contextual Arabic shaping, mirrored layout, long-text coverage, and a representative Golden are verified |
| Accessibility policy override, thread, and lifetime drift | Mitigated | Durable user selection outranks Remote defaults; notifications return to the owner context; delayed restore and save are cancelled on disposal |

## Contract Boundaries

Snapshots capture immutable authoritative product state and its hash. This delivery does not claim resumable rollback from a snapshot because command receipt state, scheduler contents, and random stream state are not restored by `SnapshotStore`.

The base determinism contract is scoped to the declared Headless and Unity compatibility matrix. It does not claim lockstep networking, cross-architecture floating-point equivalence, Unity Physics determinism, or an IL2CPP player build. IL2CPP remains unverified until a supported target build runs in the release gate.

The UI delivery now includes typed property, list, and command binding, ContentId-backed View handles, Addressables ownership for the Details and Confirmation View assets, cancellable transitions, and graceful `CloseAsync`. It does not include generalized layers beyond page and Modal, deep links, view caching, virtual lists, a runtime UI diagnostics inspector or telemetry pipeline, or additional UI Backend adapters. View assets are Backend-specific by design; only Router, ViewModel, flow actions, and stable UI and Localization contracts are replaceable.

The presentation delivery is limited to StrikeImpact AudioSource and ParticleSystem adapters. It does not claim music direction, camera control, animation control, haptics, subtitles, remote content delivery, FMOD, Wwise, or another Audio/VFX Backend. Presentation asset handles and Unity objects remain adapter-owned; no ViewModel retains them.

## Content Closure Verification

The content closure was independently rechecked after implementation by `coverage_audit` and an independent verifier. The verifier actions were source-file parsing, CSV row and column reordering, graph node and edge reordering, repeated graph metadata, UTF-8 BOM handling, malformed references and cycles, wire-key reuse, invalid UTF-8, corrupted and trailing MessagePack, artifact path traversal, duplicate bindings, physical publishing, physical interruption recovery, and GUID-preserving Unity asset moves.

The reproducible commands are `dotnet test Tools/Weave.Headless.Tests/Weave.Headless.Tests.csproj --configuration Release --no-restore -m:1` and `./Tools/Verify-ImplementationNaming.ps1`. Current Unity EditMode evidence is stored in `Build/strike-presentation-full-editmode-results.xml`; current Unity PlayMode evidence is stored in `Build/strike-presentation-full-playmode-results.xml`. Addressables player-content evidence is stored in `Build/strike-presentation-addressables.log`. Golden content evidence is stored under `Packages/com.weave.platform/Tests/Fixtures/GameData/`, and rendered UI evidence is stored in `Assets/Product/Tests/Fixtures/desktop-landscape-reference-combat.png`. Independent verification reports Pass against the current committed content, UI, localization, accessibility, and StrikeImpact presentation closure.

## Current Delivery Evidence

## View Lifecycle Delivery

| Capability | Disposition | Evidence |
|---|---|---|
| ContentId View creation contract and ownership | Delivered | `IUIViewFactory`, `IUIViewHandle`, `UIViewDiagnostics`, and ContentId-bearing screen definitions keep public UI contracts free of Unity and Addressables types. Router-created handles are owned by `UIScreenScope` and release idempotently after late completion or close. |
| Cancellable transition and graceful close contract | Delivered | `IUITransitionDriver`, explicit Enter, Exit, Suspend, and Resume kinds, `UITransitionContext`, and `UIRouter.CloseAsync` separate navigation commitment from visual completion. `Close` remains non-blocking hard teardown. |
| UGUI Addressables adapter | Delivered | `AddressablesUGUIViewFactory` uses the existing `IAssetProvider`, releases asset handles after binding or instantiation failure, and keeps the prefab root behind `IUIViewHandle`. `CanvasGroupTransitionDriver` blocks interaction independently of alpha and observes reduced motion. |
| View factory cancellation and disposal verification | Verified | `UIViewRouterContractTests` covers successful ContentId creation, transition-before-commit, cancelled Enter, failed Exit ownership, late view disposal, and graceful close cleanup. |
| Product Details and Confirmation Addressables prefabs | Delivered | The reference combat flow resolves both Backend-specific prefabs through the Addressables catalog, binds their typed ViewModels, applies page and Modal presentation semantics, preserves focus, and releases instances and asset handles. |
| Deferred UI scope | Not implemented | Generalized layers, deep links, view caching, virtual lists, extra backends, and an editor diagnostics inspector remain outside this delivery. |

## Typed Binding Delivery

| Capability | Disposition | Evidence |
|---|---|---|
| Typed bindable state | Delivered | `BindableProperty<T>` exposes read-only observation, versioning, comparer-based change suppression, reentrant notification serialization, and idempotent cleanup. |
| Typed bindable collection | Delivered | `BindableList<T>` emits Add, Remove, Move, Replace, and Reset changes with immutable reset snapshots and collection versions. |
| Typed command state | Delivered | `BindableCommand` exposes eligibility, execution state, cancellation, rejection while active, and stable success, cancellation, and failure results. |
| Binding scheduling | Delivered | `ImmediateBindingScheduler` supports deterministic pure C# use; `OwnerThreadBindingScheduler` coalesces slots through the existing owner-thread dispatcher. |
| Binding lifecycle | Delivered | `BindingScope` owns property and collection observations, replaces same-slot leases safely, and cancels pending scheduled work during disposal. |
| Typed screen request | Delivered | Generic screen definitions and requests validate binding-context type before a Backend open operation. |
| Reference Combat binding flow | Delivered | Combatant rows receive incremental mutations; selection updates detail availability; Details and confirmation buttons use commands; removed selections use an explicit focus fallback. |
| Binding verification | Verified | `BindingCoreContractTests`, `UIRouterContractTests`, full Unity EditMode, navigation PlayMode, and the representative Golden exercise property, list, command, scheduler, incremental rows, focus, and disposal behavior. |

The UI boundary intentionally still excludes generalized layers, deep links, view caching, virtual lists, generalized diffing, additional Backends, and an Editor diagnostics inspector.

`dotnet test Tools/Weave.Headless.Tests/Weave.Headless.Tests.csproj --configuration Release --no-restore -m:1` passes 226 tests. The unified Unity verification passes 259 EditMode tests in `Build/ci-editmode-results.xml` and 32 graphical PlayMode tests in `Build/ci-playmode-results.xml`. The focused View Router Contract passes 5 tests, navigation PlayMode passes 9 tests including acceptance capture, the Golden passes in graphical mode, and the Addressables player-content build succeeds. The representative desktop landscape rendering is nonblank and passes the declared visual tolerance against its baseline.

The replaceable UI Backend and Localization Adapter are exercised through real page and Modal navigation, cancellation, capability rejection, open-page text and layout replacement, scene changes, long RTL content, Gamepad and pointer input isolation, reduced motion, preference persistence, owner-thread dispatch, Backend replacement, and repeated navigation. The overview loop covers 128 visits with an 8 MiB retained-memory threshold; the Details and Modal loop covers 32 visits with a 12 MiB threshold. Both force managed collection and verify release of bindings, screen scopes, Unity objects, scenes, and the persistent Backend EventSystem. ViewModels remain pure C# and retain neither Unity objects nor mutable Domain Entities.

The StrikeResolved to StrikeImpact loop verifies authoritative health change before observing Addressables-backed audio and VFX diagnostics. Audio and VFX capacity remain bounded at 16, mute and disabled or reduced-motion policies skip work without changing the committed result, backend failures stay isolated in presentation diagnostics, and loading cancellation releases pending capacity. A 128-cue loop forces managed collection under an 8 MiB retained-memory budget, then runtime disposal leaves zero active Addressables handles, AudioSources, and ParticleSystems.
