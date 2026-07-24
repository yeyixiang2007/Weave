# Weave Editor Automation Tool Catalog

## Status

This document defines the target catalog for typed Unity Editor automation. It refines the Editor Automation and MCP architecture in `Weave-Architecture-Design.md`; it does not claim that these tools are implemented.

The catalog is intended for Codex, EditorWindow, CLI, tests, and BatchMode callers through the same `IEditorToolGateway`. AI is a caller, not an execution authority. Every tool remains useful without an AI client.

## Design Decision

Public tools use explicit domain-oriented ToolIds. The Gateway keeps the stable `list`, `describe`, and `invoke` operations, while each registered tool owns an independent descriptor, typed input and output schema, access level, required Editor state, timeout, idempotency policy, and confirmation policy.

A single universal mutation tool is rejected. It would hide permissions, state requirements, and version behavior inside an unbounded payload and would reduce MCP discoverability. Implementations may still reuse a small set of internal engines for queries, scene mutations, asset mutations, registered jobs, and destructive operations.

An atomic tool represents one cohesive Unity Editor intent that preserves an invariant. It does not necessarily represent one property assignment. For example, `ugui.create-button` may create a valid RectTransform, Image, Button, and TMP label hierarchy in one Undo group. Low-level component tools remain available for precise repair.

## Implementation Model

| Layer | Responsibility |
|---|---|
| `Weave.Editor.Automation.Contracts` | Pure C# descriptor, invocation, result, schema, reference, access, effect, risk, profile, revision, and error protocols |
| `Weave.Editor.Automation.Core` | Explicit registry, schema validation, version selection, profile policy, CorrelationId handling, preview binding, and audit routing |
| `Weave.Unity.Editor.Automation` | Unity main-thread scheduler, Editor state observation, Undo, Dirty state, AssetDatabase scopes, reload recovery, and concrete platform tools |
| Domain adapters | Registered component, importer, graph, package, rendering, and product schemas that prevent arbitrary serialized mutation |
| Product automation | Stable product-language constructors and validators built on internal engines rather than recursive MCP calls |
| Automation browser | Descriptor, availability, preview, invocation, audit, and session inspection for humans |
| MCP Sidecar | Local stdio protocol mapping and authenticated project-session transport without UnityEditor references |

Public ToolIds are intentionally broader than the implementation engine count. Scene mutation, Asset mutation, registered jobs, destructive operations, query indexing, preview generation, and audit persistence are deep internal services shared by many tools.

Tool behavior does not become less strict in a prototype. Profiles can change availability, approved roots, budgets, confirmation, and required validators, but the same ToolId and ToolVersion retain the same input meaning, side effects, error semantics, and result shape.

## Naming

ToolIds use lowercase domain and intent segments such as `scene.create`, `component.add`, and `ugui.create-button`. Tool versions live in descriptor metadata and never appear in ToolIds, type names, paths, or assembly names.

Backend-specific tools state the Backend in the ToolId. `ugui.*`, `tmp.*`, and `ui-toolkit.*` create Backend-specific assets and do not promise View asset portability.

Package-specific tools are registered only when their package capability is present. An unavailable package removes its tools from discovery instead of producing late runtime failures.

## Common Contract

### Descriptor

Every immutable base tool descriptor declares:

| Field | Contract |
|---|---|
| `ToolId` | Stable semantic identifier |
| `ToolVersion` | Independently evolved semantic version |
| `InputSchema` | Closed structured schema with bounded collections |
| `OutputSchema` | Structured result and affected-object schema |
| `Access` | One closed resource boundary: `ReadOnly`, `SceneWrite`, `AssetWrite`, `ProjectWrite`, or `External` |
| `Effects` | Closed flags such as `SessionState`, `OutputWrite`, `LongRunning`, `Reloading`, `Process`, `Network`, and `Secrets` |
| `Risk` | `Routine`, `Review`, `Destructive`, or `Privileged` |
| `Maturity` | `Experimental`, `Qualified`, or `Deprecated` with evidence reference |
| `RequiredEditorState` | Explicit EditMode, PlayMode, loaded Scene, compilation, import, Prefab Stage, and package requirements |
| `Timeout` | Deadline and cancellation behavior |
| `Idempotency` | Read, ensure, create, update, job, or destructive semantics |
| `Confirmation` | `Direct`, `PreviewRequired`, or `ExplicitRequired` |
| `Availability` | Required Unity version, package capabilities, render pipeline, and supported Automation Profiles |

An immutable `AutomationProfilePolicy` declares approved roots, visible ToolIds, access allowlists, effect allowlists, confirmation floors, maturity floors, budgets, required validators, and audit retention. A profile can hide a tool or make access more restrictive, confirmation stronger, budgets smaller, and validation broader. It cannot weaken the base Descriptor, add an unsupported profile, lower Risk or Effects, or change input, output, timeout, idempotency, and error semantics.

`list` and `describe` return an `EffectiveToolDescriptor` containing the base Descriptor, effective policy, `BaseDescriptorHash`, `PolicyHash`, and `EffectiveDescriptorHash`. MCP schemas and availability are generated from this effective view. A policy change invalidates outstanding previews and invocations that have not begun execution.

### Invocation

Every invocation contains `ToolId`, `ToolVersion`, typed `Payload`, `CorrelationId`, `ProjectId`, `SessionId`, `AutomationProfileId`, `BaseDescriptorHash`, `PolicyHash`, `EffectiveDescriptorHash`, and optional `ExpectedRevision`. Callers never supply an assembly-qualified handler type.

`AutomationProfileId` must exactly match the profile fixed by the authenticated Editor session. A caller cannot select, upgrade, or replace its profile through invocation payload, MCP arguments, a change set, or a promotion request.

`ExpectedRevision` protects human and concurrent automation edits. A stale Scene, Asset, Prefab, component, or settings revision returns `stale_revision` before mutation.

### Result

Every result contains:

| Field | Contract |
|---|---|
| `Outcome` | `Succeeded`, `Rejected`, `Failed`, `Cancelled`, or `OutcomeUnknown` |
| `ErrorCode` | Stable machine-readable error when not successful |
| `Message` | Human-readable summary without being the protocol |
| `Payload` | Typed output defined by the descriptor |
| `TraceId` | Correlates Gateway, Unity, MCP, and audit diagnostics |
| `AffectedObjects` | Stable references, change kinds, revisions, Dirty state, and save requirement |
| `RetryAdvice` | Whether a fresh state read may be retried safely |
| `UndoToken` | Invocation-owned revert token when an Undo group remains valid |

### References

Persistent targets use closed reference types:

| Reference | Use |
|---|---|
| `ProjectId` | Selects the normalized project root |
| `AssetGuid` | Identifies an Asset independently of its path |
| `SceneGuid` | Identifies a saved Scene Asset |
| `GlobalObjectId` | Identifies a persistent Scene or Prefab object |
| `ContentId` | Identifies runtime content independently of address |
| `SessionObjectRef` | Identifies an unsaved or transient object only in the current Editor session |
| `ApprovedAssetPath` | Project-relative path under an allowlisted root |
| `ApprovedOutputLocation` | Allowlisted generated report, screenshot, or build output location |

Unity InstanceID is allowed only inside a single Editor session and is never returned as a persistent reference. Absolute paths, parent traversal, symlink escape, arbitrary URI, and caller-selected network endpoints are rejected.

### Structured Values

Generic property tools accept a closed value union: boolean, integer, finite floating point, string, enum, color, vector, quaternion, rectangle, bounds, layer mask, curve, gradient, Asset reference, Scene object reference, and an explicitly registered managed-reference variant.

`component.set-property` is not an arbitrary SerializedProperty gateway. Component type, property identifier, value type, validation, and mutability must be registered by a component adapter. Script identity, hidden ownership fields, and unsupported managed references cannot be modified.

## Mutation Semantics

Every Scene mutation runs on the Unity main thread in one invocation-owned Undo group. Failure reverts that group before returning whenever Unity reports a known outcome. The result identifies Dirty Scenes and whether an explicit `scene.save` remains necessary.

Asset creation and importer updates use `AssetDatabase` editing scopes, complete required imports, and return stable GUIDs. They do not implicitly modify unrelated Assets or save open Scenes.

No write with `OutcomeUnknown` is replayed automatically. After Domain Reload, compilation, import interruption, Editor shutdown, or transport loss, the caller must inspect current state and decide using a new CorrelationId.

`scene.revert-invocation` and `asset.revert-invocation` may revert only effects owned by the referenced invocation and supported by the relevant adapter. A general-purpose undo or redo tool is prohibited because it could revert a human or another caller's work.

`change-set.preview`, `scene-change-set.apply`, and `asset-change-set.apply` may group registered tools only when they share one resource boundary, compatible target revisions, one Undo or Asset editing boundary, and one reload boundary. A change set cannot cross source compilation, package resolution, platform switching, player build, Addressables build, lighting bake, or Domain Reload.

## Standard Profile

The standard MCP profile exposes read tools, bounded Scene writes, and allowlisted Asset writes. Destructive Asset operations, Project settings, package changes, platform switching, builds, signing, publishing, and external processes are not enabled by default.

| Confirmation | Meaning |
|---|---|
| `Direct` | Bounded and reversible operation may execute after validation |
| `PreviewRequired` | Caller must present and bind a preview hash before apply |
| `ExplicitRequired` | Separate human authorization is required for the exact targets and effect summary |

`External` means the operation controls Editor session state, writes an approved output artifact, or starts a registered job outside ordinary Scene and Asset serialization. It does not grant process, network, or secret access. `Effects` and per-profile allowlists distinguish safe session actions and captures from builds, package resolution, signing, and publishing.

| Effect | Meaning |
|---|---|
| `SessionState` | Changes Selection, Scene View, Game View, PlayMode, preview, or other nonserialized Editor state |
| `OutputWrite` | Writes only to a declared `ApprovedOutputLocation` |
| `LongRunning` | Owns a cancellable or observable Editor job |
| `Reloading` | May compile, import, switch platform, resolve packages, or trigger Domain Reload |
| `Process` | Invokes only a registered executable adapter with fixed arguments and environment policy |
| `Network` | Contacts only a registered service adapter and fixed endpoint policy |
| `Secrets` | Uses secret handles inside an approved provider without returning secret material |

The standard profile may allow `SessionState`, bounded `OutputWrite`, and selected `LongRunning` tools. It denies `Process`, `Network`, `Secrets`, and unreviewed `Reloading` effects even when the caller can invoke other `External` tools.

## Automation Profiles

The same ToolIds, base descriptors, handlers, and result contracts serve prototypes and production. Profiles produce effective descriptors by restricting availability, approved roots, confirmation, budgets, validation, and audit retention; they do not fork tool behavior or create a second API.

| Profile | Purpose | Writable roots | Policy |
|---|---|---|---|
| `Prototype` | Fast disposable gameplay, scene, UI, and presentation experiments | Approved prototype Scene and Asset roots | Routine Scene writes and semantic constructors remain direct only when their base Descriptor is Direct; explicitly enabled Experimental tools may run only in prototype roots; destructive, Project, package, build, network, and secret effects remain disabled |
| `Production` | Reviewable product content and durable project assets | Approved product and package roots owned by the current module | Only Qualified tools are available; expected revisions are mandatory for existing targets; saves, moves, importer changes, dependency changes, and broad writes require bound previews and full audit |
| `Release` | Verified build, signing, channel, and publishing operations | Immutable artifact and approved output roots | Only registered build and release requests are accepted; explicit authorization, artifact hashes, environment isolation, and retained audit are mandatory |

Prototype mode is not an unsafe mode. It never enables arbitrary source, SerializedProperty, file, Shell, MenuItem, reflection, package registry, network, or ProjectSettings access. It gains speed from constrained roots, smaller validation sets, disposable Assets, semantic recipes, and shorter audit retention.

Production mode does not reinterpret prototype Assets as production-ready. Promotion is an explicit reviewed operation that validates dependencies, ownership, names, GUID preservation, content mappings, localization, UI layout, accessibility, performance budgets, tests, and generated artifacts before writing a product root.

Release mode is a separate capability boundary rather than a stronger production toggle. A Production session cannot acquire signing, publishing, secret, or arbitrary external process authority through payload values.

### Prototype Workspace

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `prototype.inspect` | Read prototype roots, Assets, Scenes, dependencies, validation state, and provenance | ReadOnly | Direct |
| `prototype.create-workspace` | Create an approved disposable workspace and provenance record | AssetWrite | Direct |
| `prototype.reset-workspace` | Remove only invocation-owned prototype content after exact preview | AssetWrite | ExplicitRequired |
| `prototype.preview-promotion` | Consume existing immutable evidence and produce a production-target map, dependency closure, validation report, and bound preview hash | ReadOnly | Direct |
| `prototype.promote` | Copy or move approved prototype Assets into product roots using the bound promotion plan from a Production session | AssetWrite | ExplicitRequired |
| `prototype.archive` | Export provenance and selected prototype evidence to an approved output location | External | PreviewRequired |

`prototype.preview-promotion` is available in Prototype and Production sessions but does not run tests, builds, captures, imports, or generators. It consumes existing immutable evidence by artifact hash. The preview hash binds source revisions, dependency closure, validation and evidence hashes, copy or move disposition, destination ownership, and exact target paths.

`prototype.promote` is Qualified and discoverable only in an authenticated Production session. Its prototype source root is read-only to the promotion executor, while its destination is restricted to the current module's owned product root. It preserves existing GUIDs only when moving an Asset within the same project. Copies receive new GUIDs and must remap references through registered adapters. It cannot cross source compilation, package resolution, Project settings, signing, or publishing boundaries.

### Qualification

A tool becomes `Qualified` only after its descriptor and MCP schema agree, positive and negative contract tests pass, Unity owner-thread execution is proven, Undo or compensating behavior is tested, reload and cancellation outcomes are classified, approved-root escape is rejected, Player build isolation is verified, and audit output is redacted. Mutating tools additionally require idempotency and stale-revision tests; long-running tools require cancellation and artifact ownership tests.

Promotion validates only content and Asset readiness. It never upgrades an Experimental tool to Qualified, bypasses a missing production adapter, or converts an unconfirmed tool outcome into a successful production change.

## Gateway And Session

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `editor.status` | Read connection, compilation, import, PlayMode, Scene, Prefab Stage, and profile state | ReadOnly | Direct |
| `editor.capabilities` | Read installed packages, render pipeline, platform modules, and registered adapters | ReadOnly | Direct |
| `tool.list` | List available descriptors for the current session and profile | ReadOnly | Direct |
| `tool.describe` | Read one descriptor, schema, examples, and error contract | ReadOnly | Direct |
| `invocation.inspect` | Read status and audit summary by CorrelationId or TraceId | ReadOnly | Direct |
| `invocation.cancel` | Request cancellation of an invocation-owned cancellable job | External | Direct |
| `scene.revert-invocation` | Revert only a valid Scene Undo group owned by one invocation | SceneWrite | PreviewRequired |
| `asset.revert-invocation` | Revert only a valid Asset edit owned by one invocation and supported by its adapter | AssetWrite | PreviewRequired |
| `change-set.preview` | Validate a bounded set of registered invocations and produce a preview hash | ReadOnly | Direct |
| `scene-change-set.apply` | Apply a compatible previewed Scene change set under one Undo boundary | SceneWrite | PreviewRequired |
| `asset-change-set.apply` | Apply a compatible previewed Asset change set under one Asset editing boundary | AssetWrite | PreviewRequired |

`invocation.cancel` is the single cancellation Owner for running tests, builds, imports, bakes, captures, and other registered jobs. It routes to the original tool's typed cancellation and cleanup adapter, preserves the original access and effect policy, and returns that tool's terminal artifact state. Domain-specific cancel aliases are not registered.

## Selection, Views, And PlayMode

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `selection.inspect` | Read current Editor selection as stable references | ReadOnly | Direct |
| `selection.set` | Set session-local selection without mutating content | External | Direct |
| `scene-view.inspect` | Read Scene View camera, pivot, mode, and overlays | ReadOnly | Direct |
| `scene-view.frame-target` | Frame a stable target or bounds | External | Direct |
| `scene-view.set-camera` | Set Scene View position, rotation, size, and projection | External | Direct |
| `game-view.inspect` | Read active Game View resolution and display | ReadOnly | Direct |
| `game-view.set-resolution` | Select a registered Game View resolution | External | Direct |
| `playmode.inspect` | Read PlayMode, pause, frame, and transition state | ReadOnly | Direct |
| `playmode.enter` | Enter PlayMode and await a declared readiness condition | External | ExplicitRequired |
| `playmode.exit` | Exit PlayMode and await stable EditMode | External | Direct |
| `playmode.pause` | Pause or resume the current PlayMode session | External | Direct |
| `playmode.advance-frame` | Advance one paused PlayerLoop frame | External | Direct |

## Project And Packages

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `project.inspect` | Read Unity version, product identity, active target, pipelines, and relevant settings | ReadOnly | Direct |
| `project.validate` | Run registered project, profile, assembly, package, and Player isolation validators | ReadOnly | Direct |
| `runtime-profile.validate` | Validate one Runtime Profile, capabilities, adapters, and composition requirements | ReadOnly | Direct |
| `content.validate` | Validate authored content, references, schemas, resources, and publish readiness | ReadOnly | Direct |
| `project.inspect-tags-layers` | Read tags, layers, sorting layers, and rendering layers | ReadOnly | Direct |
| `project.set-tag-layer` | Add or update a registered tag, layer, or sorting layer | ProjectWrite | ExplicitRequired |
| `project.inspect-quality` | Read quality levels and active pipeline Assets | ReadOnly | Direct |
| `project.set-quality-setting` | Change an allowlisted quality setting | ProjectWrite | ExplicitRequired |
| `project.inspect-player-settings` | Read allowlisted Player settings | ReadOnly | Direct |
| `project.set-player-setting` | Change one allowlisted Player setting | ProjectWrite | ExplicitRequired |
| `project.set-scripting-define` | Change defines for an explicit target group | ProjectWrite | ExplicitRequired |
| `project.inspect-build-scenes` | Read enabled and disabled build Scenes | ReadOnly | Direct |
| `project.add-build-scene` | Add or enable a Scene in build settings | ProjectWrite | PreviewRequired |
| `project.remove-build-scene` | Disable or remove a Scene from build settings | ProjectWrite | PreviewRequired |
| `package.list` | Read resolved packages and locked versions | ReadOnly | Direct |
| `package.inspect` | Read one package source, version, dependencies, samples, and capabilities | ReadOnly | Direct |
| `package.add` | Add a pinned approved package source | ProjectWrite | ExplicitRequired |
| `package.remove` | Remove a package after dependency preview | ProjectWrite | ExplicitRequired |
| `package.import-sample` | Import a declared package sample into an approved root | AssetWrite | PreviewRequired |

Arbitrary manifest mutation, floating package versions, and caller-provided registries are prohibited.

## Scenes

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `scene.list` | List loaded and project Scenes with GUID, path, state, and revision | ReadOnly | Direct |
| `scene.inspect` | Read Scene metadata, roots, dependencies, Dirty state, and validation summary | ReadOnly | Direct |
| `scene.search` | Query Scene objects by registered type, name, tag, layer, component, or hierarchy criteria | ReadOnly | Direct |
| `scene.create` | Create a Scene from an approved empty or registered template | AssetWrite | Direct |
| `scene.open` | Open a Scene using Single or Additive mode | SceneWrite | PreviewRequired |
| `scene.close` | Close a Scene with an explicit save policy | SceneWrite | PreviewRequired |
| `scene.set-active` | Set the active loaded Scene | SceneWrite | Direct |
| `scene.save` | Save a loaded Scene at its existing Asset path using a preview bound to all Dirty objects | AssetWrite | PreviewRequired |
| `scene.save-as` | Save a Scene to a new approved Asset path | AssetWrite | PreviewRequired |
| `scene.duplicate` | Duplicate a saved Scene and preserve stable Asset references | AssetWrite | PreviewRequired |
| `scene.move-object` | Move an object between loaded Scenes | SceneWrite | PreviewRequired |
| `scene.delete` | Delete a Scene Asset after reference and build-list preview | AssetWrite | ExplicitRequired |

## GameObjects And Transforms

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `game-object.inspect` | Read hierarchy, Transform, flags, components, Prefab relation, and revision | ReadOnly | Direct |
| `game-object.search` | Search loaded Scenes or a Prefab Stage by bounded criteria | ReadOnly | Direct |
| `scene.create-game-object` | Create an empty GameObject under an optional parent | SceneWrite | Direct |
| `game-object.create-primitive` | Create a registered Unity primitive with canonical components | SceneWrite | Direct |
| `game-object.rename` | Rename one object | SceneWrite | Direct |
| `game-object.set-active` | Set active state | SceneWrite | Direct |
| `game-object.set-tag` | Assign an existing tag | SceneWrite | Direct |
| `game-object.set-layer` | Assign an existing layer with explicit child propagation | SceneWrite | Direct |
| `game-object.set-static-flags` | Set registered static flags | SceneWrite | Direct |
| `game-object.reparent` | Change parent with explicit world-position preservation | SceneWrite | Direct |
| `game-object.set-sibling-index` | Change hierarchy order within the same parent | SceneWrite | Direct |
| `game-object.duplicate` | Duplicate an object hierarchy under an explicit parent | SceneWrite | Direct |
| `game-object.destroy` | Destroy an object hierarchy after affected-object preview | SceneWrite | ExplicitRequired |
| `transform.inspect` | Read local and world Transform values | ReadOnly | Direct |
| `transform.set-local` | Set local position, rotation, and scale as one validated value | SceneWrite | Direct |
| `transform.set-world` | Set world position and rotation with explicit scale handling | SceneWrite | Direct |
| `transform.reset` | Reset registered local Transform fields | SceneWrite | Direct |
| `transform.align-to-object` | Align selected Transform fields to another stable target | SceneWrite | Direct |
| `transform.distribute` | Distribute bounded sibling targets along an axis or interval | SceneWrite | PreviewRequired |
| `transform.snap` | Snap bounded targets to a registered grid policy | SceneWrite | PreviewRequired |
| `rect-transform.set-layout` | Set anchors, pivot, offsets, size, and anchored position coherently | SceneWrite | Direct |
| `rect-transform.copy-layout` | Copy a validated RectTransform layout between targets | SceneWrite | Direct |

## Components

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `component.list-types` | List registered component adapters and writable properties | ReadOnly | Direct |
| `component.inspect` | Read one component through its registered typed adapter | ReadOnly | Direct |
| `component.add` | Add an allowlisted component and satisfy declared dependencies | SceneWrite | Direct |
| `component.reset` | Reset a component through its adapter defaults | SceneWrite | PreviewRequired |
| `component.set-enabled` | Set enabled state for a compatible component | SceneWrite | Direct |
| `component.set-property` | Set one registered typed property | SceneWrite | Direct |
| `component.patch-properties` | Apply a coherent registered property patch | SceneWrite | Direct |
| `component.bind-reference` | Bind a registered Asset or Scene object reference | SceneWrite | Direct |
| `component.copy-values` | Copy compatible registered values between components | SceneWrite | PreviewRequired |
| `component.reorder` | Move a component within valid component ordering constraints | SceneWrite | Direct |
| `component.remove` | Remove one component after dependency preview | SceneWrite | ExplicitRequired |
| `missing-component.scan` | Find missing scripts and broken component references | ReadOnly | Direct |
| `scene.remove-missing-components` | Remove confirmed missing component entries from loaded Scene objects | SceneWrite | ExplicitRequired |
| `prefab.remove-missing-components` | Remove confirmed missing component entries from a Prefab Asset | AssetWrite | ExplicitRequired |

## Prefabs

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `prefab.inspect` | Read Prefab type, hierarchy, source, instances, overrides, and dependencies | ReadOnly | Direct |
| `prefab.open-stage` | Open a Prefab in Prefab Stage | External | Direct |
| `prefab.close-stage` | Close Prefab Stage with explicit save policy | External | PreviewRequired |
| `prefab.create` | Create a Prefab Asset from a Scene hierarchy | AssetWrite | PreviewRequired |
| `prefab.create-variant` | Create a variant from a Prefab Asset | AssetWrite | Direct |
| `prefab.instantiate` | Instantiate a Prefab under an explicit Scene parent | SceneWrite | Direct |
| `prefab.apply-overrides` | Apply selected instance overrides to the source Asset | AssetWrite | PreviewRequired |
| `prefab.revert-overrides` | Revert selected instance overrides | SceneWrite | PreviewRequired |
| `prefab.set-property-override` | Set one registered override without changing the source | SceneWrite | Direct |
| `prefab.unpack` | Unpack an instance with explicit outermost or complete behavior | SceneWrite | ExplicitRequired |
| `prefab.save` | Save a Dirty Prefab Stage or loaded Prefab contents using a bound Dirty-object preview | AssetWrite | PreviewRequired |
| `prefab.replace-instance` | Replace an instance while mapping registered references | SceneWrite | PreviewRequired |
| `prefab.delete` | Delete a Prefab Asset after instance and dependency preview | AssetWrite | ExplicitRequired |

## UGUI And TMP

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `ugui.ensure-event-system` | Ensure one compatible EventSystem and input module for the target scope | SceneWrite | Direct |
| `ugui.create-canvas` | Create a Canvas with registered render-mode defaults | SceneWrite | Direct |
| `ugui.configure-canvas` | Configure render mode, camera, sorting, and pixel behavior | SceneWrite | Direct |
| `ugui.configure-canvas-scaler` | Configure scale mode and reference resolution | SceneWrite | Direct |
| `ugui.create-panel` | Create a canonical panel hierarchy | SceneWrite | Direct |
| `ugui.create-image` | Create Image UI with optional Sprite reference | SceneWrite | Direct |
| `ugui.create-raw-image` | Create RawImage UI with optional Texture reference | SceneWrite | Direct |
| `ugui.create-button` | Create a canonical Button and TMP label hierarchy | SceneWrite | Direct |
| `ugui.create-toggle` | Create a canonical Toggle hierarchy | SceneWrite | Direct |
| `ugui.create-slider` | Create a canonical Slider hierarchy | SceneWrite | Direct |
| `ugui.create-scrollbar` | Create a canonical Scrollbar hierarchy | SceneWrite | Direct |
| `ugui.create-scroll-view` | Create viewport, mask, content, and registered scrollbars | SceneWrite | Direct |
| `ugui.create-dropdown` | Create a TMP-backed Dropdown hierarchy | SceneWrite | Direct |
| `ugui.create-input-field` | Create a TMP-backed InputField hierarchy | SceneWrite | Direct |
| `ugui.configure-selectable` | Configure transition, colors, graphics, and interactability | SceneWrite | Direct |
| `ugui.set-navigation` | Configure explicit or automatic selectable navigation | SceneWrite | Direct |
| `ugui.set-graphic-raycast` | Configure raycast target and padding | SceneWrite | Direct |
| `ugui.configure-layout-group` | Configure horizontal, vertical, or grid layout | SceneWrite | Direct |
| `ugui.configure-layout-element` | Configure preferred, minimum, and flexible size | SceneWrite | Direct |
| `ugui.configure-content-size-fitter` | Configure content-driven sizing | SceneWrite | Direct |
| `ugui.configure-aspect-ratio-fitter` | Configure aspect mode and ratio | SceneWrite | Direct |
| `ugui.configure-mask` | Configure Mask or RectMask behavior | SceneWrite | Direct |
| `ugui.configure-scroll-rect` | Configure axes, inertia, elasticity, viewport, and content | SceneWrite | Direct |
| `ugui.validate-layout` | Detect cycles, conflicting drivers, clipped text, overlap, and missing navigation | ReadOnly | Direct |
| `tmp.create-text` | Create TextMeshProUGUI with registered font and style defaults | SceneWrite | Direct |
| `tmp.set-content` | Set literal or Localization-key content | SceneWrite | Direct |
| `tmp.set-style` | Set registered typography, alignment, color, and spacing | SceneWrite | Direct |
| `tmp.set-layout` | Set wrapping, margins, auto-size bounds, and direction policy | SceneWrite | Direct |
| `tmp.set-overflow` | Set an explicit overflow mode | SceneWrite | Direct |
| `tmp.set-font` | Assign a TMP font and fallback policy | SceneWrite | Direct |
| `tmp.create-font-asset` | Create a TMP font Asset from an approved source font | AssetWrite | PreviewRequired |
| `tmp.rebuild-font-atlas` | Rebuild a dynamic or declared atlas character set | AssetWrite | PreviewRequired |
| `tmp.set-fallbacks` | Set validated font fallback references | AssetWrite | PreviewRequired |

## UI Toolkit

UI Toolkit tools are package- and product-policy conditional. They manipulate typed VisualTreeAsset, StyleSheet, PanelSettings, and UIDocument relationships, not arbitrary UXML or USS text.

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `ui-toolkit.inspect-document` | Read UIDocument, panel, tree, styles, and named elements | ReadOnly | Direct |
| `ui-toolkit.create-document` | Create a UIDocument and bind approved Assets | SceneWrite | Direct |
| `ui-toolkit.create-tree` | Create a typed VisualTreeAsset from a registered template | AssetWrite | Direct |
| `ui-toolkit.add-element` | Add a registered element type under a stable element key | AssetWrite | Direct |
| `ui-toolkit.set-attributes` | Set registered typed element attributes | AssetWrite | Direct |
| `ui-toolkit.set-classes` | Add or remove declared USS classes | AssetWrite | Direct |
| `ui-toolkit.create-style-sheet` | Create a StyleSheet from a registered token set | AssetWrite | Direct |
| `ui-toolkit.set-style-rule` | Set an allowlisted typed style rule | AssetWrite | Direct |
| `ui-toolkit.validate-layout` | Validate element keys, bindings, focus, overflow, and responsive constraints | ReadOnly | Direct |

## Sprites, Tilemaps, And Two-Dimensional Content

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `sprite.inspect` | Read Sprite metadata, border, pivot, mesh, packing, and source Texture | ReadOnly | Direct |
| `sprite.create-atlas` | Create a SpriteAtlas and configure registered packing settings | AssetWrite | PreviewRequired |
| `sprite-atlas.add-packables` | Add Asset references to an atlas | AssetWrite | PreviewRequired |
| `sprite-atlas.remove-packables` | Remove Asset references from an atlas | AssetWrite | PreviewRequired |
| `sprite-renderer.create` | Create and configure a SpriteRenderer object | SceneWrite | Direct |
| `sorting-group.create` | Add and configure a SortingGroup | SceneWrite | Direct |
| `tilemap.create` | Create Grid and Tilemap hierarchy with renderer and collider options | SceneWrite | Direct |
| `tilemap.create-palette` | Create a palette under an approved Asset root | AssetWrite | Direct |
| `tilemap.create-tile` | Create a Tile Asset from a Sprite reference | AssetWrite | Direct |
| `tilemap.paint-cells` | Paint a bounded cell set with typed Tile references | SceneWrite | PreviewRequired |
| `tilemap.fill-region` | Fill a bounded rectangular or declared shape region | SceneWrite | PreviewRequired |
| `tilemap.clear-region` | Clear a bounded region | SceneWrite | PreviewRequired |

## Rendering, Materials, And Shaders

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `renderer.inspect` | Read renderer type, materials, bounds, sorting, shadows, and pipeline compatibility | ReadOnly | Direct |
| `renderer.assign-scene-materials` | Assign a complete validated material slot list to a loaded Scene renderer | SceneWrite | PreviewRequired |
| `prefab.set-renderer-materials` | Assign a complete validated material slot list to a Prefab renderer | AssetWrite | PreviewRequired |
| `renderer.configure-shadowing` | Configure cast, receive, probe, and motion-vector settings | SceneWrite | Direct |
| `renderer.configure-sorting` | Configure sorting layer and order | SceneWrite | Direct |
| `mesh-filter.assign` | Assign a Mesh Asset to a MeshFilter | SceneWrite | Direct |
| `mesh-renderer.configure` | Configure MeshRenderer materials, probes, shadows, and rendering flags | SceneWrite | Direct |
| `skinned-mesh-renderer.configure` | Configure Mesh, bones, root, bounds, quality, and rendering flags | SceneWrite | PreviewRequired |
| `lod-group.configure` | Configure LOD levels, renderer membership, fade behavior, and bounds | SceneWrite | PreviewRequired |
| `material.inspect` | Read Shader, properties, keywords, queue, passes, and dependencies | ReadOnly | Direct |
| `material.create` | Create a Material for a compatible Shader | AssetWrite | Direct |
| `material.duplicate` | Duplicate a Material Asset | AssetWrite | Direct |
| `material.set-property` | Set a property validated against Shader metadata | AssetWrite | Direct |
| `material.set-keyword` | Set a declared local or global Material keyword | AssetWrite | Direct |
| `material.set-render-queue` | Set a bounded compatible render queue | AssetWrite | Direct |
| `render-texture.create` | Create a RenderTexture Asset with validated dimensions and format | AssetWrite | Direct |
| `render-texture.configure` | Configure size, format, depth, mip, anti-aliasing, and dimension | AssetWrite | PreviewRequired |
| `shader.inspect` | Read Shader metadata, properties, passes, tags, and pipeline support | ReadOnly | Direct |
| `shader.find-compatible-properties` | Map compatible properties between two Shaders without mutating Assets | ReadOnly | Direct |
| `shader-graph.create` | Create a graph from a registered render-pipeline template | AssetWrite | PreviewRequired |
| `shader-graph.set-property` | Add or update a typed blackboard property | AssetWrite | Direct |
| `shader-graph.validate` | Validate graph compile state and target pipeline | ReadOnly | Direct |

Graph node and edge editing requires a dedicated versioned graph schema and is not provided through generic SerializedObject mutation.

## Cameras, Lighting, And Volumes

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `camera.create` | Create a Camera with a registered gameplay or UI preset | SceneWrite | Direct |
| `camera.configure` | Configure projection, clipping, clear, culling, depth, and target | SceneWrite | Direct |
| `camera.align-to-view` | Align a Camera to the current Scene View | SceneWrite | Direct |
| `light.create` | Create a registered Light type | SceneWrite | Direct |
| `light.configure` | Configure color, intensity, range, shadows, baking, and masks | SceneWrite | Direct |
| `reflection-probe.create` | Create and configure a ReflectionProbe | SceneWrite | Direct |
| `light-probe-group.create` | Create a LightProbeGroup with bounded positions | SceneWrite | Direct |
| `volume-profile.create` | Create a VolumeProfile Asset under an approved root | AssetWrite | Direct |
| `volume.create` | Create a global or local Volume and bind an existing VolumeProfile | SceneWrite | Direct |
| `volume.add-override` | Add and configure a registered pipeline Volume override | AssetWrite | Direct |
| `lighting-settings.create` | Create LightingSettings under an approved root | AssetWrite | Direct |
| `lighting-settings.assign` | Assign LightingSettings to a Scene | SceneWrite | Direct |
| `lighting.inspect-bake` | Read bake readiness, state, output, duration, and errors | ReadOnly | Direct |
| `lighting.bake` | Start a registered lighting bake job | External | ExplicitRequired |
| `lighting.clear-bake` | Remove generated lighting data after preview | AssetWrite | ExplicitRequired |
| `occlusion.configure` | Configure registered occlusion parameters | SceneWrite | PreviewRequired |
| `occlusion.bake` | Start an occlusion bake job | External | ExplicitRequired |
| `occlusion.clear` | Remove generated occlusion data after preview | AssetWrite | ExplicitRequired |
| `cinemachine.create-camera` | Create a Cinemachine camera for an installed compatible package | SceneWrite | Direct |
| `cinemachine.set-targets` | Bind Follow, LookAt, or tracked targets | SceneWrite | Direct |
| `cinemachine.configure-brain` | Configure a Cinemachine Brain and its default Scene blend behavior | SceneWrite | Direct |
| `cinemachine-blend-asset.create` | Create a registered custom blend Asset | AssetWrite | PreviewRequired |

## Animation And Timeline

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `animation-clip.inspect` | Read bindings, curves, events, settings, and referenced objects | ReadOnly | Direct |
| `animation-clip.create` | Create an AnimationClip Asset | AssetWrite | Direct |
| `animation-clip.set-settings` | Configure looping, root motion, and cycle settings | AssetWrite | Direct |
| `animation-clip.set-curve` | Add or replace a typed curve binding | AssetWrite | PreviewRequired |
| `animation-clip.remove-curve` | Remove a curve binding | AssetWrite | PreviewRequired |
| `animation-clip.add-event` | Add a registered event identifier and typed payload | AssetWrite | PreviewRequired |
| `animation-clip.remove-event` | Remove a selected animation event | AssetWrite | PreviewRequired |
| `animator-controller.create` | Create an AnimatorController Asset | AssetWrite | Direct |
| `animator-controller.add-parameter` | Add a uniquely named typed parameter | AssetWrite | Direct |
| `animator-controller.remove-parameter` | Remove a parameter after transition preview | AssetWrite | PreviewRequired |
| `animator-controller.add-layer` | Add a configured Animator layer | AssetWrite | Direct |
| `animator-controller.add-state` | Add a state with stable state key and position | AssetWrite | Direct |
| `animator-controller.set-state-motion` | Assign Clip or BlendTree motion | AssetWrite | Direct |
| `animator-controller.add-transition` | Add a transition with registered conditions | AssetWrite | Direct |
| `animator-controller.configure-transition` | Configure timing, interruption, exit, and conditions | AssetWrite | PreviewRequired |
| `animator-controller.assign-avatar-mask` | Assign an AvatarMask to a layer | AssetWrite | Direct |
| `blend-tree.create` | Create a one-dimensional, two-dimensional, or direct BlendTree in a controller | AssetWrite | Direct |
| `blend-tree.add-child` | Add a Motion child with typed threshold, position, or direct parameter | AssetWrite | Direct |
| `blend-tree.configure-child` | Configure a selected child Motion and blend values | AssetWrite | PreviewRequired |
| `blend-tree.remove-child` | Remove a selected child after state usage preview | AssetWrite | PreviewRequired |
| `animator.assign-controller` | Assign a controller and optional Avatar to an Animator | SceneWrite | Direct |
| `avatar-mask.create` | Create a registered humanoid or Transform mask | AssetWrite | PreviewRequired |
| `timeline.create-asset` | Create a Timeline Asset | AssetWrite | Direct |
| `timeline.create-director` | Create a PlayableDirector and bind an existing Timeline Asset | SceneWrite | Direct |
| `timeline.add-track` | Add a registered track type | AssetWrite | Direct |
| `timeline.add-clip` | Add a registered clip type with bounded timing | AssetWrite | Direct |
| `timeline.set-binding` | Bind a track to a stable Scene object | SceneWrite | Direct |
| `timeline.add-marker` | Add a registered marker and payload | AssetWrite | Direct |
| `constraint.create` | Add and configure a registered Animation Rigging or Unity constraint | SceneWrite | Direct |

Animation event functions, custom playable types, and constraint types must be explicitly registered. Arbitrary method names are prohibited.

## Audio

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `audio-clip.inspect` | Read duration, channels, frequency, load state, and importer summary | ReadOnly | Direct |
| `audio-source.create` | Create an AudioSource and assign an optional Clip or Mixer group | SceneWrite | Direct |
| `audio-source.configure` | Configure playback, spatial, rolloff, priority, routing, and bypass settings | SceneWrite | Direct |
| `audio-listener.ensure` | Ensure a bounded listener policy in the target Scene | SceneWrite | Direct |
| `audio-mixer.inspect` | Read groups, snapshots, exposed parameters, and effects | ReadOnly | Direct |
| `audio-mixer.create` | Create an AudioMixer Asset | AssetWrite | Direct |
| `audio-mixer.create-group` | Create a child Mixer group | AssetWrite | Direct |
| `audio-mixer.create-snapshot` | Create a snapshot from current registered values | AssetWrite | Direct |
| `audio-mixer.expose-parameter` | Expose a stable approved parameter | AssetWrite | PreviewRequired |
| `audio-mixer.configure-effect` | Add or configure an allowlisted effect | AssetWrite | PreviewRequired |
| `audio.preview` | Play an invocation-owned Editor preview of an AudioClip | External | Direct |
| `audio.stop-preview` | Stop invocation-owned Editor audio preview | External | Direct |

## VFX And Particles

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `particle-system.create` | Create a ParticleSystem with registered defaults | SceneWrite | Direct |
| `particle-system.inspect` | Read module state, renderer, materials, and budget summary | ReadOnly | Direct |
| `particle-system.configure-module` | Configure one typed registered particle module | SceneWrite | Direct |
| `particle-system.configure-renderer` | Configure render mode, materials, sorting, and alignment | SceneWrite | Direct |
| `particle-system.preview` | Play an invocation-owned Scene View preview | External | Direct |
| `particle-system.stop-preview` | Stop invocation-owned preview and restore state | External | Direct |
| `trail-renderer.create` | Create and configure a TrailRenderer | SceneWrite | Direct |
| `line-renderer.create` | Create and configure a LineRenderer | SceneWrite | Direct |
| `vfx-graph.create` | Create a Visual Effect Graph from a registered template | AssetWrite | PreviewRequired |
| `vfx-graph.set-exposed-property` | Add or update a typed exposed property | AssetWrite | Direct |
| `vfx-component.assign-graph` | Assign a graph and typed exposed values | SceneWrite | Direct |
| `vfx.validate-budget` | Validate particle, renderer, texture, and pool budgets using registered policy | ReadOnly | Direct |

Visual Effect Graph topology editing requires a dedicated graph schema and cannot use arbitrary serialized paths.

## Physics And Navigation

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `physics.add-collider` | Add a registered three-dimensional Collider type | SceneWrite | Direct |
| `physics.configure-collider` | Configure shape, trigger, material, and contact settings | SceneWrite | Direct |
| `physics.configure-rigidbody` | Add or configure Rigidbody mass, drag, constraints, interpolation, and collision | SceneWrite | Direct |
| `physics.add-joint` | Add a registered Joint type and bind stable references | SceneWrite | Direct |
| `physics.configure-joint` | Configure a registered Joint through a typed adapter | SceneWrite | Direct |
| `physics-material.create` | Create and configure a PhysicMaterial | AssetWrite | Direct |
| `physics.configure-collision-matrix` | Change registered layer collision pairs | ProjectWrite | ExplicitRequired |
| `physics.validate` | Detect invalid scale, collider, rigidbody, joint, and layer combinations | ReadOnly | Direct |
| `physics2d.add-collider` | Add a registered Collider2D type | SceneWrite | Direct |
| `physics2d.configure-rigidbody` | Add or configure Rigidbody2D | SceneWrite | Direct |
| `physics2d.add-joint` | Add and configure a registered Joint2D | SceneWrite | Direct |
| `physics2d-material.create` | Create and configure a PhysicsMaterial2D | AssetWrite | Direct |
| `navigation.add-surface` | Add and configure an installed AI Navigation surface | SceneWrite | Direct |
| `navigation.add-modifier` | Add and configure a navigation modifier | SceneWrite | Direct |
| `navigation.add-link` | Add and configure a navigation link | SceneWrite | Direct |
| `navigation.inspect-build` | Read source bounds, agent policy, state, and generated data | ReadOnly | Direct |
| `navigation.build-nav-mesh` | Build registered navigation data | External | ExplicitRequired |
| `navigation.clear-nav-mesh` | Remove generated navigation data | AssetWrite | ExplicitRequired |

## Terrain And World Building

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `terrain-data.create` | Create TerrainData with validated dimensions and resolutions | AssetWrite | PreviewRequired |
| `terrain.create` | Create a Terrain object and bind existing TerrainData | SceneWrite | Direct |
| `terrain.inspect` | Read resolution, bounds, layers, trees, details, and memory estimate | ReadOnly | Direct |
| `terrain.assign-data` | Assign TerrainData to a Terrain | SceneWrite | Direct |
| `terrain.import-heightmap` | Import an approved heightmap into bounded terrain dimensions | AssetWrite | PreviewRequired |
| `terrain.export-heightmap` | Export height data to an approved output location | External | Direct |
| `terrain.set-layers` | Set TerrainLayer references and tiling | AssetWrite | PreviewRequired |
| `terrain.paint-heights` | Apply a bounded typed height patch | AssetWrite | PreviewRequired |
| `terrain.paint-texture` | Apply a bounded typed splat patch | AssetWrite | PreviewRequired |
| `terrain.paint-holes` | Apply a bounded typed hole mask | AssetWrite | PreviewRequired |
| `terrain.add-tree-prototype` | Register a tree Prefab prototype | AssetWrite | PreviewRequired |
| `terrain.paint-trees` | Add or remove bounded tree instances | AssetWrite | PreviewRequired |
| `terrain.add-detail-prototype` | Register a detail prototype | AssetWrite | PreviewRequired |
| `terrain.paint-details` | Apply a bounded detail-density patch | AssetWrite | PreviewRequired |
| `probuilder.create-shape` | Create an installed ProBuilder registered shape | SceneWrite | Direct |
| `probuilder.edit-mesh` | Apply a bounded typed mesh operation | SceneWrite | PreviewRequired |

Large world operations declare affected bounds, cell or sample limits, estimated memory, and cancellation behavior before mutation.

## Assets And Folders

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `asset.search` | Search by GUID, approved path, type, label, name, dependency, or ContentId | ReadOnly | Direct |
| `asset.inspect` | Read importer, labels, dependencies, references, sub-assets, revision, and validation | ReadOnly | Direct |
| `asset.list-dependencies` | Read direct or transitive dependencies with edge kinds | ReadOnly | Direct |
| `asset.list-references` | Read known reverse references from indexed project sources | ReadOnly | Direct |
| `asset.resolve-guid` | Resolve GUID to current approved path and type | ReadOnly | Direct |
| `asset.get-labels` | Read Asset labels | ReadOnly | Direct |
| `asset.create-folder` | Create a folder under an approved Asset root | AssetWrite | Direct |
| `asset.rename` | Rename an Asset without changing its GUID | AssetWrite | PreviewRequired |
| `asset.move` | Move an Asset without changing its GUID | AssetWrite | PreviewRequired |
| `asset.duplicate` | Duplicate an Asset and return its new GUID | AssetWrite | Direct |
| `asset.set-labels` | Replace or patch registered labels | AssetWrite | Direct |
| `asset.add-sub-asset` | Add a registered typed sub-asset | AssetWrite | PreviewRequired |
| `asset.remove-sub-asset` | Remove a selected sub-asset after reference preview | AssetWrite | ExplicitRequired |
| `asset.reimport` | Reimport selected Assets with bounded recursive behavior | External | PreviewRequired |
| `asset.refresh` | Request AssetDatabase refresh and await stable import state | External | PreviewRequired |
| `asset.replace-references` | Replace indexed compatible references after exact preview | AssetWrite | ExplicitRequired |
| `asset.delete` | Delete Assets after reverse-reference, Addressables, build, and VCS-state preview | AssetWrite | ExplicitRequired |

Asset mutation tools never edit Unity YAML as text.

## Importers And Presets

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `importer.inspect` | Read typed importer settings and platform overrides | ReadOnly | Direct |
| `texture-importer.configure` | Configure type, color space, alpha, mipmaps, compression, and overrides | AssetWrite | PreviewRequired |
| `sprite-importer.configure` | Configure Sprite mode, pixels per unit, mesh, pivot, border, and packing tag | AssetWrite | PreviewRequired |
| `sprite-importer.set-slices` | Set a validated named Sprite rect collection | AssetWrite | PreviewRequired |
| `model-importer.configure` | Configure scale, mesh, material, rig, blend shape, and optimization policy | AssetWrite | PreviewRequired |
| `model-importer.set-animation-clips` | Set named clip ranges and loop policies | AssetWrite | PreviewRequired |
| `model-importer.configure-avatar` | Configure humanoid, generic, or legacy Avatar policy | AssetWrite | PreviewRequired |
| `audio-importer.configure` | Configure load, compression, quality, sample, ambisonic, and platform overrides | AssetWrite | PreviewRequired |
| `video-importer.configure` | Configure transcode, codec, resolution, audio, and platform overrides | AssetWrite | PreviewRequired |
| `material-importer.configure` | Configure model material import, naming, search, extraction, and remaps | AssetWrite | PreviewRequired |
| `preset.inspect` | Read Preset type and recorded properties | ReadOnly | Direct |
| `preset.apply-to-scene` | Apply a compatible Preset to explicit loaded Scene targets | SceneWrite | PreviewRequired |
| `preset.apply-to-asset` | Apply a compatible Preset to explicit Asset targets | AssetWrite | PreviewRequired |
| `preset.create` | Create a Preset from an approved target type and property policy | AssetWrite | PreviewRequired |

Importer tools use versioned DTOs. They do not expose raw importer SerializedProperty paths.

## Scriptable Data And Controlled Source Templates

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `scriptable-object.list-types` | List explicitly registered creatable ScriptableObject types | ReadOnly | Direct |
| `scriptable-object.create` | Create a registered ScriptableObject with typed initial data | AssetWrite | Direct |
| `scriptable-object.inspect` | Read one registered ScriptableObject schema and values | ReadOnly | Direct |
| `scriptable-object.set-property` | Set one registered typed property | AssetWrite | Direct |
| `scriptable-object.patch-properties` | Apply one coherent typed patch | AssetWrite | PreviewRequired |
| `script.create-from-template` | Instantiate an approved source template with bounded identifiers | ProjectWrite | ExplicitRequired |
| `assembly-definition.create-from-template` | Instantiate an approved asmdef template under an approved root | ProjectWrite | ExplicitRequired |
| `source-generation.inspect` | Read generated-source state and diagnostics | ReadOnly | Direct |

The Gateway does not accept arbitrary source text or arbitrary JSON/YAML. Codex edits source through workspace tools; Unity automation observes compilation, resolves MonoScript Assets after reload, and performs typed Scene or Asset binding.

## Addressables, Localization, And Input

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `addressables.inspect` | Read settings, profiles, builders, groups, entries, labels, and diagnostics | ReadOnly | Direct |
| `addressables.list-groups` | List groups and schemas | ReadOnly | Direct |
| `addressables.inspect-entry` | Read GUID, address, labels, group, ContentId mapping, and dependencies | ReadOnly | Direct |
| `addressables.create-group` | Create a group from a registered schema preset | AssetWrite | PreviewRequired |
| `addressables.assign-group` | Move or add Asset GUIDs to a group | AssetWrite | PreviewRequired |
| `addressables.set-address` | Set an address while preserving ContentId ownership rules | AssetWrite | PreviewRequired |
| `addressables.set-labels` | Replace or patch registered labels | AssetWrite | Direct |
| `addressables.remove-entry` | Remove an entry after ContentId and dependency preview | AssetWrite | ExplicitRequired |
| `addressables.configure-profile-variable` | Set an allowlisted profile variable | ProjectWrite | ExplicitRequired |
| `addressables.validate` | Validate duplicates, missing Assets, ContentId mappings, groups, and profiles | ReadOnly | Direct |
| `addressables.build-content` | Build content with a registered builder and output policy | External | ExplicitRequired |
| `addressables.clean-content` | Clean selected generated content after exact preview | External | ExplicitRequired |
| `localization.inspect` | Read locales, table collections, shared keys, entries, fonts, and dependencies | ReadOnly | Direct |
| `localization.add-locale` | Add an approved Locale Asset | AssetWrite | PreviewRequired |
| `localization.create-table-collection` | Create a String or Asset Table collection | AssetWrite | PreviewRequired |
| `localization.set-entry` | Set a typed table entry for an explicit locale | AssetWrite | Direct |
| `localization.assign-shared-key` | Create or assign a stable shared key | AssetWrite | PreviewRequired |
| `localization.validate` | Validate missing keys, fallbacks, fonts, glyphs, RTL, and Asset variants | ReadOnly | Direct |
| `input-actions.inspect` | Read action maps, actions, bindings, schemes, and generated wrapper state | ReadOnly | Direct |
| `input-actions.create` | Create an InputActionAsset | AssetWrite | Direct |
| `input-actions.add-map` | Add a uniquely named action map | AssetWrite | Direct |
| `input-actions.add-action` | Add a typed action | AssetWrite | Direct |
| `input-actions.add-binding` | Add a validated binding, composite, processors, and interactions | AssetWrite | Direct |
| `input-actions.add-control-scheme` | Add a scheme with required and optional devices | AssetWrite | PreviewRequired |
| `input-actions.validate` | Validate duplicates, missing controls, schemes, navigation, and generated code | ReadOnly | Direct |

## Tests, Diagnostics, And Captures

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `tests.list` | List EditMode and PlayMode tests with filters and assembly metadata | ReadOnly | Direct |
| `tests.run` | Run a bounded test selection and produce a structured artifact | External | Direct |
| `tests.inspect-result` | Read result counts, failures, logs, duration, and artifact location | ReadOnly | Direct |
| `coverage.run` | Run registered coverage configuration | External | PreviewRequired |
| `console.read` | Read filtered, bounded, deduplicated Console entries | ReadOnly | Direct |
| `console.clear` | Clear the current session Console | External | Direct |
| `compilation.inspect` | Read compiler state, assemblies, diagnostics, and latest reload | ReadOnly | Direct |
| `compilation.request` | Request compilation after workspace changes and await stable Editor state | External | PreviewRequired |
| `asset-database.inspect` | Read refresh, import worker, pending import, and cache state | ReadOnly | Direct |
| `dependency.audit` | Run registered assembly, Asset, package, and content dependency checks | ReadOnly | Direct |
| `serialization.validate` | Validate missing references, unsupported managed references, and serialization errors | ReadOnly | Direct |
| `screenshot.capture` | Capture a typed Game View, Scene View, or stable Camera source at an approved resolution | External | Direct |
| `golden.compare` | Compare captures using a registered metric, threshold, and baseline Asset | ReadOnly | Direct |
| `profiler.capture` | Capture bounded CPU, rendering, audio, physics, or memory profiler data | External | PreviewRequired |
| `memory.capture-snapshot` | Capture a memory snapshot to an approved output location | External | ExplicitRequired |
| `editor-log.read-tail` | Read bounded, redacted Editor log records for the current session | ReadOnly | Direct |
| `resource-leak.validate` | Run registered Scene, UI, Addressables, Audio, or VFX release checks | External | PreviewRequired |

Logs and artifacts redact tokens, credentials, absolute home paths, sensitive payloads, and unrelated process data.

## Build And Release

These tools use the same Gateway contract but are absent from the standard MCP profile.

| ToolId | Intent | Access | Confirmation |
|---|---|---|---|
| `build.inspect-targets` | Read installed target support and registered build profiles | ReadOnly | Direct |
| `build.validate` | Validate profile, Scenes, content, packages, signing readiness, and output policy | ReadOnly | Direct |
| `build.switch-platform` | Switch the active build platform and await import completion | ProjectWrite | ExplicitRequired |
| `build.create-player` | Build a Player from a registered immutable build request | External | ExplicitRequired |
| `build.inspect-report` | Read structured build duration, size, warnings, files, and hashes | ReadOnly | Direct |
| `release.inspect-manifest` | Read an immutable release manifest and artifact hashes | ReadOnly | Direct |
| `release.create-manifest` | Create a manifest only from verified registered artifacts | External | ExplicitRequired |
| `release.sign` | Invoke an approved external signing provider without exposing secrets | External | ExplicitRequired |
| `release.publish` | Publish immutable artifacts through an approved release adapter | External | ExplicitRequired |
| `release.move-channel` | Move an approved channel pointer to an existing immutable release | External | ExplicitRequired |
| `release.rollback-channel` | Move a channel pointer to a previously verified release | External | ExplicitRequired |

Build, signing, and publishing tools never accept arbitrary commands, executable paths, environment variables, or network destinations.

## Weave Framework Tools

`weave.*` tools expose framework contracts and evidence rather than arbitrary Unity state. They are platform tools: a product may invoke them, but it may not redefine their input meaning, validation rules, or result schema. Product-specific construction remains in the Product Tools section.

The status below distinguishes an underlying capability already present in this repository from an Automation adapter that still needs to be registered. `Available` means the framework already has a stable implementation that an Editor Tool may wrap; it does not mean the MCP Tool is implemented or exposed yet.

### Runtime Composition

| ToolId | Intent | Access | Confirmation | Status |
|---|---|---|---|---|
| `weave.runtime-profile.inspect` | Read one Runtime Profile, declared composition asset, enabled adapters, and startup diagnostics | ReadOnly | Direct | Available: RuntimeProfileAsset and Bootstrap diagnostics |
| `weave.runtime-profile.validate` | Validate profile identity, composition assignment, required capabilities, and Player-build isolation | ReadOnly | Direct | Adapter required |
| `weave.modules.inspect` | Read registered Module Manifests, versions, capabilities, dependencies, and lifecycle state | ReadOnly | Direct | Available: ModuleHost contracts |
| `weave.modules.validate` | Validate duplicate IDs, semantic-version compatibility, dependency order, and capability requirements | ReadOnly | Direct | Adapter required |

These tools inspect the active Profile and explicit Module Manifest registrations only. They do not scan arbitrary assemblies, create modules by reflection, or mutate VContainer registrations.

### Content And Status Effects

| ToolId | Intent | Access | Confirmation | Status |
|---|---|---|---|---|
| `weave.content-project.create` | Create a schema-backed Content Project in an approved root | AssetWrite | PreviewRequired | Available: ContentProjectScaffolder |
| `weave.content-project.inspect` | Read project schema, source roots, profiles, operation IDs, input fingerprint, and artifact state | ReadOnly | Direct | Available: ContentProjectLoader and Workbench contracts |
| `weave.content-project.validate` | Validate CSV and graph sources, schemas, content references, and profile policy | ReadOnly | Direct | Available: ContentBuildRunner |
| `weave.content-project.build-preview` | Compile valid content into a fingerprinted preview artifact set | External | PreviewRequired | Available: ContentBuildRunner |
| `weave.content-project.publish` | Publish the current validated artifact set using the declared Content Project profile | External | ExplicitRequired | Available: ContentProjectWorkbench and AtomicContentPublisher |
| `weave.status-effects.compile` | Compile one approved Content Project into typed Status Effect definitions and diagnostics | ReadOnly | Direct | Available: StatusEffectContentCompiler |
| `weave.status-effects.inspect` | Read typed Status Effect lifetime, stacking, duration, modifiers, triggers, and source diagnostics | ReadOnly | Direct | Available: Command Panel Status Effects tab catalog |
| `weave.status-effects.validate` | Validate definitions, trigger graph limits, operation references, and deterministic root-transaction budgets | ReadOnly | Direct | Available: StatusEffectDefinitionValidator; adapter required for project-level report |

`weave.content-project.publish` must bind the preview's input fingerprint, profile, artifact hashes, and current source revisions. A new source read, schema read, or profile change invalidates the prior preview. Status Effect tools operate on compiled definitions and diagnostics; they never edit source CSV, graph JSON, or serialized runtime objects through an unbounded payload.

### Content Integrity And Compatibility

| ToolId | Intent | Access | Confirmation | Status |
|---|---|---|---|---|
| `weave.content-manifest.inspect` | Read a Content Manifest's release, schema, GameData, compatibility range, artifact, and binding metadata | ReadOnly | Direct | Available: ContentManifestJsonCodec |
| `weave.content-manifest.validate` | Validate manifest structure, artifact hashes, compatibility range, ContentId bindings, and approved artifact locations | ReadOnly | Direct | Available: ContentIntegrityVerifier; adapter required for full report |
| `weave.gamedata.validate` | Decode compiled GameData with the AOT codec and report schema, definition, graph, and serialization failures | ReadOnly | Direct | Available: GameDataBinaryCodec and GameDataSerializationPolicy |

Compatibility tools do not repair a manifest, assign a new version, or replace an artifact. Creating a new release manifest remains a Release-profile operation and must consume verified immutable artifacts.

### Unity Content Bindings

| ToolId | Intent | Access | Confirmation | Status |
|---|---|---|---|---|
| `weave.asset-bindings.inspect` | Read ContentId-to-Unity Asset binding records, GUIDs, addresses, labels, and ownership metadata | ReadOnly | Direct | Available: UnityAssetBindingCatalog |
| `weave.asset-bindings.validate` | Validate missing Assets, duplicate ContentIds, unsupported bindings, and catalog consistency | ReadOnly | Direct | Available: UnityAssetBindingCatalogValidator |
| `weave.asset-bindings.export` | Export validated bindings as deterministic content artifact inputs | External | PreviewRequired | Available: UnityAssetBindingExporter |

Binding tools use ContentId and AssetGuid as their persistent identity. They must not accept caller-supplied AssetDatabase paths as authority, and they may not make an Addressables entry valid merely by assigning an address.

### Simulation And Replay Evidence

| ToolId | Intent | Access | Confirmation | Status |
|---|---|---|---|---|
| `weave.replay.inspect` | Read Replay header, version metadata, command envelope count, snapshots, and result hashes | ReadOnly | Direct | Available: ReplayBinaryCodec and Replay contracts |
| `weave.replay.validate` | Decode a Replay with registered codecs and report compatibility, payload, or version failures | ReadOnly | Direct | Available: ReplayBinaryCodec and ReplayCommandRegistry |
| `weave.replay.verify` | Run a registered headless replay verifier and return committed state hashes, event evidence, and mismatch diagnostics | External | PreviewRequired | Adapter required; supported by Simulation and Replay test infrastructure |
| `weave.simulation.inspect` | Read registered simulation session tick, phase, seed identity, budget policy, and snapshot availability | ReadOnly | Direct | Adapter required |
| `weave.simulation.verify-determinism` | Execute a bounded registered verification scenario under fixed seed and tick partitioning, then compare state hashes and event order | External | PreviewRequired | Adapter required; supported by SimulationReplayVerificationTests |

Replay tools never inject Command instances, alter an active session, or treat presentation timing, Unity references, or transport payloads as replay evidence. Verification scenarios are explicitly registered by a RuleSet or TestKit and run headlessly; no generic "execute simulation" tool is exposed.

### Runtime Lifecycle Diagnostics

| ToolId | Intent | Access | Confirmation | Status |
|---|---|---|---|---|
| `weave.scene-flow.inspect` | Read the active route, SceneScope, scene lease, owned resources, and most recent transition failure | ReadOnly | Direct | Adapter required; supported by SceneFlowCoordinator and SceneScope |
| `weave.player-loop.inspect` | Read registered Weave frame systems, phase order, frame ownership, and recent frame diagnostics | ReadOnly | Direct | Adapter required; supported by WeavePlayerLoop |
| `weave.simulation.tick-debt.inspect` | Read simulation tick debt, catch-up budget, dropped or deferred work, and observer diagnostics | ReadOnly | Direct | Adapter required; supported by SimulationFrameSystem and ITickDebtObserver |

Lifecycle diagnostics only inspect active composition state. They cannot add frame systems, advance a simulation, force a Scene transition, or dispose a live scope.

### Localization, Accessibility, And Input

| ToolId | Intent | Access | Confirmation | Status |
|---|---|---|---|---|
| `weave.localization.inspect` | Read registered locales, fallback chain, resolved text profile, missing-key diagnostics, and RTL or font fallback state | ReadOnly | Direct | Adapter required; supported by LocalizationSession and ILocalizationDiagnostics |
| `weave.localization.validate` | Validate required locale coverage, fallback resolution, formatted arguments, and registered font or asset variants | ReadOnly | Direct | Adapter required |
| `weave.accessibility.inspect-policy` | Read effective accessibility defaults, remote policy, protected user-choice boundaries, and persisted preference schema | ReadOnly | Direct | Adapter required; supported by AccessibilityPolicyCoordinator |
| `weave.accessibility.validate` | Validate policy precedence, supported settings, persistence migration, and event dispatch requirements | ReadOnly | Direct | Adapter required |
| `weave.input-mapping.inspect` | Read Input Context routes, action-to-Command mappings, command metadata requirements, and active adapter state | ReadOnly | Direct | Adapter required; supported by InputCommandMap and InputCommandAdapter |
| `weave.input-mapping.validate` | Validate duplicate routes, unmapped required actions, Command factory failures, and context transition coverage | ReadOnly | Direct | Adapter required |

Accessibility tools expose policy and schema diagnostics, never another user's preference values. Input tools inspect and validate mappings; they do not submit Commands or mutate authoritative state.

### Runtime Inspection And Save Operations

| ToolId | Intent | Access | Confirmation | Status |
|---|---|---|---|---|
| `weave.ui-router.inspect` | Read page and modal stacks, screen lifecycle, backend identity, and active view, binding, handle, and scope counts | ReadOnly | Direct | Available: UIRouter diagnostics and Workbench registry |
| `weave.ui-router.validate` | Validate screen catalog uniqueness, backend capabilities, binding-context compatibility, lifecycle policy, and route-layer constraints | ReadOnly | Direct | Available: UIScreenCatalog and UIBackendValidator; adapter required for active composition report |
| `weave.save-stores.inspect` | Read registered managed save stores and slot metadata without reading secret material or raw save payloads | ReadOnly | Direct | Available: IManagedSaveStore and Command Panel Saves tab |
| `weave.save-slot.validate` | Validate one declared slot's envelope, schema, content integrity, and registered validator result without returning raw player data | ReadOnly | Direct | Available: SaveEnvelope codec and ISaveValidator contracts |
| `weave.save-slot.preview-migration` | Load a declared slot through registered migrations and return source/target schema, required steps, compatibility, and a bound preview | ReadOnly | Direct | Available: SaveMigrationRegistry; adapter required |
| `weave.save-conflicts.inspect` | Read registered conflict candidates, timestamps, versions, and resolver recommendation for one declared store and slot | ReadOnly | Direct | Adapter required; supported by SaveCoordinator and ISaveConflictResolver |
| `weave.save-slot.backup` | Create a backup through a registered store for one declared slot | External | PreviewRequired | Available: IManagedSaveStore |
| `weave.save-slot.delete` | Delete one declared slot through its registered store after an exact slot preview | External | ExplicitRequired | Available: IManagedSaveStore |

### Resource Lifecycle

| ToolId | Intent | Access | Confirmation | Status |
|---|---|---|---|---|
| `weave.resources.inspect-cache` | Read registered asset-provider cache entries, reference counts, byte budgets, pending operations, and eviction diagnostics | ReadOnly | Direct | Adapter required; supported by IAssetProvider implementations |
| `weave.resources.inspect-preload-scope` | Read a registered preload scope's requested ContentIds, resolved handles, ownership, and release state | ReadOnly | Direct | Adapter required; supported by AssetPreloadScope |
| `weave.resources.validate-lifecycle` | Run a bounded registered resource lifecycle check for duplicate loads, cancellation, handle release, and cache-budget conformance | External | PreviewRequired | Adapter required; supported by resource contracts and leak tests |

Save tools address a registered store ID and declared slot ID, never an arbitrary filesystem location. Destructive operations remain store-owned, return auditable slot metadata, and do not expose credentials, cloud endpoints, or raw player data in result payloads.

### Registration Rules

- These ToolIds belong to the Weave platform catalog and are registered by explicit Automation modules; no caller chooses a handler type or a RuleSet implementation through payload data.
- An `Available` underlying capability still requires a descriptor, typed request/result mapper, profile policy, audit redaction, and positive and negative contract tests before becoming `Qualified`.
- Framework tools may compose Workbench, validator, compiler, Replay, or runtime diagnostics services directly. They must not call public MCP tools recursively.
- Product modules extend the framework through product-language ToolIds and may invoke these framework services internally, but must not reuse `weave.*` names for product-specific behavior.

## Product Tools

Product-specific tools live under `Assets/Product/Editor/Automation`, use the same descriptors and Gateway, and operate in stable product language. Examples include encounter creation, wave editing, card catalog validation, Buff graph compilation, combat sandbox setup, localization fixture creation, and representative page assembly.

Product tools should compose internal engines, not call public MCP tools recursively. A product tool owns one domain invariant and returns the same structured affected-object and revision information as platform tools.

## Common Recipes

### New Scene With A Button

```text
scene.create
scene.open
ugui.create-canvas
ugui.ensure-event-system
ugui.create-button
rect-transform.set-layout
ugui.validate-layout
scene.save
screenshot.capture
```

`ugui.create-button` is preferred over manually adding Button dependencies. The lower-level component path remains available when repairing a noncanonical hierarchy.

### Prefab From A Scene Object

```text
game-object.inspect
missing-component.scan
prefab.create
prefab.inspect
asset.list-dependencies
```

### Imported Character Setup

```text
model-importer.configure
model-importer.configure-avatar
model-importer.set-animation-clips
animator-controller.create
animator-controller.add-state
animator-controller.set-state-motion
animator.assign-controller
prefab.create
```

### Addressable Presentation Asset

```text
asset.inspect
importer.inspect
addressables.create-group
addressables.assign-group
addressables.set-labels
addressables.validate
addressables.build-content
```

### UI Localization And Accessibility Check

```text
localization.validate
ugui.validate-layout
game-view.set-resolution
playmode.enter
screenshot.capture
golden.compare
playmode.exit
```

## Stable Error Codes

The common error vocabulary includes:

| ErrorCode | Meaning |
|---|---|
| `invalid_payload` | Input failed schema or semantic validation |
| `permission_denied` | Current profile or caller lacks required access |
| `confirmation_required` | Required preview or explicit authorization is missing or stale |
| `tool_unavailable` | Tool is not registered in the current capability set |
| `package_unavailable` | Required optional package is absent or incompatible |
| `target_not_found` | Stable target no longer exists |
| `target_ambiguous` | Query must resolve to one target but found several |
| `stale_revision` | Target changed since caller inspection or preview |
| `editor_state_conflict` | Editor state violates the descriptor requirement |
| `compilation_in_progress` | Compilation prevents safe execution |
| `import_in_progress` | Asset import prevents safe execution |
| `playmode_active` | Tool requires EditMode |
| `prefab_stage_conflict` | Prefab Stage state makes the target ambiguous or unsafe |
| `would_overwrite` | Existing content would be replaced without authorization |
| `dependency_conflict` | A remove, move, or replacement violates known dependencies |
| `validation_failed` | Registered domain validation rejected the operation |
| `cancelled` | Invocation acknowledged cancellation before a committed effect |
| `timeout` | Deadline elapsed with a known noncommitted outcome |
| `domain_reload` | Reload interrupted the operation with known recovery semantics |
| `outcome_unknown` | Side effect cannot be confirmed and must not be replayed automatically |
| `unity_api_failure` | Unity API failed after validated dispatch |

## Prohibited Tools

The catalog never exposes:

- arbitrary C# compilation or execution;
- arbitrary Shell, process, PowerShell, or terminal execution;
- arbitrary MenuItem invocation;
- reflection-based method or type execution;
- arbitrary file, YAML, JSON, manifest, registry, or ProjectSettings text writes;
- arbitrary network requests, package registries, URLs, or upload destinations;
- generic undo or redo of work not owned by the invocation;
- unrestricted SerializedProperty or managed-reference mutation;
- automatic replay of an unknown write outcome;
- use of InstanceID as a persistent target;
- secrets, tokens, signing material, or unredacted sensitive logs in results.

## Verification Checklist

The catalog is ready for implementation only when the following contracts have owners and tests:

- Descriptor and MCP schema are generated from one source and compare equal.
- Every public ToolId has an independent access, state, timeout, idempotency, confirmation, and availability declaration.
- Unity API access is proven to run only on the owner thread.
- Scene mutations are invocation-owned Undo groups and report Dirty and save state.
- Asset mutations preserve GUID behavior and cannot escape approved roots.
- Preview hashes bind exact targets, revisions, and effect summaries.
- Stale revisions reject before side effects.
- Domain Reload restores discovery without replaying unknown writes.
- Wrong project, process, session, token, or ambiguous multi-project target rejects before dispatch.
- Optional package tools disappear from discovery when their capability is unavailable.
- Tool assemblies and the MCP Sidecar remain outside Player builds.
- Sidecar assemblies do not reference UnityEditor and do not directly mutate project files.
- Standard MCP profile excludes destructive, Project, package, build, signing, publishing, and arbitrary external capabilities.
- Logs and audit records are structured and redact secrets and sensitive payloads.
- Common recipes are covered by EditMode, PlayMode, screenshot, reload, cancellation, and release tests appropriate to their effects.

## Catalog Governance

A new tool is justified when it owns a distinct permission, Editor state, idempotency, timeout, package capability, or domain invariant. A new tool is not justified merely to alias an existing payload.

Tools that delete, overwrite, alter Project settings, modify package resolution, start a build, sign, publish, or contact an external service require an accepted security and recovery decision before registration.

The catalog may expand by adding descriptors and adapters without expanding `IEditorToolGateway`. Public tools remain explicit; internal engines remain implementation details and are never mapped directly to MCP.
