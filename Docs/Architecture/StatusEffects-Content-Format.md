# Status Effects Content Format

Git-owned CSV and EffectGraph files are the source of truth. `ContentId` is stable and lowercase.

`Tables/Status.csv`

```csv
ContentId,Schema,Lifetime,DurationTicks,IntervalTicks,Stacking,MaximumStacks,Tags,ConflictGroup,DispelTags,ImmunityTags
burn,Status,FixedTicks,3,1,AddStacks,3,fire;harmful,temperature,cleanse,fireproof
```

`Tables/StatusTrigger.csv`

```csv
ContentId,Schema,StatusId,Signal,CustomSignalId,Priority,Condition,EffectGraphId
burn.interval,StatusTrigger,burn,Interval,,10,,burn.interval.graph
```

`Tables/StatusModifier.csv`

```csv
ContentId,Schema,StatusId,StatId,Stage,Operation,Value,Priority
burn.damage,StatusModifier,burn,health,1,AddFlat,-3,10
```

`Graphs/burn.effectgraph.csv` uses the existing pipe-delimited graph source. Its graph record has `GraphType` set to `effectgraph`; action nodes use `Action`, `TargetId`, optional `Argument`, optional `OperationId`, and `TargetFanout` from 1 through 64. `InvokeOperation` nodes must name an operation registered by the product composition. Node IDs are action stable keys: same-priority actions execute by this ordinal key, not source-file order.

Each `Apply`, `Advance`, or external signal runs as one status transaction. The graph cannot override recursion, signal, or operation budgets; composition owns those budgets for the entire trigger chain. Graph actions create deferred intents. The RuleSet applies those intents, lifecycle signals, and the next status snapshot atomically only after the chain succeeds.

```csv
Record|ContentId|GraphType|NodeId|TargetNodeId|EdgeKind|ValueKey|Value|RequiresAcyclic
graph|burn.interval.graph|effectgraph|||||||true
node|burn.interval.graph|effectgraph|damage|||Action|InvokeOperation|
node|burn.interval.graph|effectgraph|damage|||TargetId|damage.operation|
node|burn.interval.graph|effectgraph|damage|||OperationId|damage.operation|
node|burn.interval.graph|effectgraph|damage|||TargetFanout|1|
```

Unity BatchMode invokes the same runner as the workbench:

```powershell
& $env:UNITY_EDITOR_PATH -batchmode -nographics -projectPath . -executeMethod Weave.Editor.Build.ContentBuildBatchMode.BuildFromCommandLine -weaveContentProject <absolute-project-json> -weaveContentProfile release -weaveContentOutput <absolute-output-directory> -quit
```
