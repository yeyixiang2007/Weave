#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Weave.Editor.Build;
using Weave.Editor.Core;
using Weave.Simulation.StatusEffects;

namespace Weave.Editor.Workbench
{
    public interface IStatusEffectWorkbenchCatalog
    {
        string Id { get; }
        IReadOnlyList<StatusEffectDefinition> Effects { get; }
        IReadOnlyList<ContentDiagnostic> Diagnostics { get; }
    }

    public static class StatusEffectWorkbenchCatalogs
    {
        private static readonly Dictionary<string, IStatusEffectWorkbenchCatalog> Catalogs = new Dictionary<string, IStatusEffectWorkbenchCatalog>(StringComparer.Ordinal);
        public static void Register(IStatusEffectWorkbenchCatalog catalog)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            if (string.IsNullOrWhiteSpace(catalog.Id)) throw new ArgumentException("A status effect catalog identifier is required.", nameof(catalog));
            if (!Catalogs.TryAdd(catalog.Id, catalog)) throw new InvalidOperationException("Status effect catalog identifiers must be unique.");
        }
        internal static IReadOnlyDictionary<string, IStatusEffectWorkbenchCatalog> Registered => Catalogs;
    }

    public static class StatusEffectsProjectCommands
    {
        public static bool TryOpen()
        {
            var path = EditorUtility.OpenFilePanel("Open Status Effects Project", Application.dataPath, "json");
            if (string.IsNullOrWhiteSpace(path)) return false;
            try
            {
                var project = new ContentProjectLoader().Load(path);
                var result = new ContentBuildRunner().CompileStatusEffects(project);
                StatusEffectWorkbenchCatalogs.Register(new CompiledStatusEffectCatalog(project.Definition.ProjectId, result));
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Open Status Effects Project", exception.Message, "OK");
                return false;
            }
        }

        private sealed class CompiledStatusEffectCatalog : IStatusEffectWorkbenchCatalog
        {
            public CompiledStatusEffectCatalog(string id, StatusEffectContentCompilationResult result) { Id = id; Effects = result.Definitions; Diagnostics = result.Diagnostics; }
            public string Id { get; }
            public IReadOnlyList<StatusEffectDefinition> Effects { get; }
            public IReadOnlyList<ContentDiagnostic> Diagnostics { get; }
        }
    }

    public sealed class StatusEffectsCommandPanelTab : ICommandPanelTab
    {
        public const string TabId = "status-effects";
        private Vector2 _scroll;
        private string _search = string.Empty;

        public string Id => TabId;
        public string DisplayName => "Status Effects";

        public void Draw(CommandPanelContext context)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Open Status Effects Project")) { if (StatusEffectsProjectCommands.TryOpen()) context.Notify("Status Effects project opened"); }
                GUILayout.FlexibleSpace();
            }
            _search = EditorGUILayout.TextField("Search", _search ?? string.Empty);
            if (StatusEffectWorkbenchCatalogs.Registered.Count == 0)
            {
                EditorGUILayout.HelpBox("No compiled StatusEffects catalog is registered. Register a catalog from content composition after validating and compiling Git sources.", MessageType.Info);
                return;
            }
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var catalog in StatusEffectWorkbenchCatalogs.Registered)
            {
                EditorGUILayout.LabelField(catalog.Key, EditorStyles.boldLabel);
                foreach (var effect in catalog.Value.Effects)
                {
                    if (!string.IsNullOrEmpty(_search) && effect.Id.Value.IndexOf(_search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    DrawEffect(effect);
                }
                foreach (var diagnostic in catalog.Value.Diagnostics)
                {
                    EditorGUILayout.HelpBox(diagnostic.Code + " " + diagnostic.Message, diagnostic.Severity == ContentDiagnosticSeverity.Error ? MessageType.Error : MessageType.Warning);
                    if (GUILayout.Button("Open Diagnostic Source", EditorStyles.miniButton)) UnityEditorInternal.InternalEditorUtility.OpenFileAtLineExternal(diagnostic.Source, Math.Max(1, diagnostic.Line));
                }
            }
            EditorGUILayout.EndScrollView();
        }

        private static void DrawEffect(StatusEffectDefinition effect)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(effect.Id.Value, effect.Lifetime + " / " + effect.Stacking);
                EditorGUILayout.LabelField("Duration", effect.DurationTicks.ToString() + " ticks");
                EditorGUILayout.LabelField("Interval", effect.IntervalTicks == 0 ? "none" : effect.IntervalTicks + " ticks");
                EditorGUILayout.LabelField("Maximum stacks", effect.MaximumStacks.ToString());
                EditorGUILayout.LabelField("Modifiers", effect.Modifiers.Count.ToString());
                EditorGUILayout.LabelField("Triggers", effect.Triggers.Count.ToString());
                EditorGUILayout.LabelField("Execution", "Transactional; actions commit only when the chain succeeds");
                foreach (var trigger in effect.Triggers.OrderBy(item => item.Priority).ThenBy(item => string.Join("|", item.Actions.Select(action => action.StableKey).OrderBy(key => key, StringComparer.Ordinal)), StringComparer.Ordinal))
                {
                    EditorGUILayout.LabelField("  " + trigger.Signal + " @ " + trigger.Priority, trigger.Actions.Count + " actions");
                    foreach (var action in trigger.Actions.OrderBy(item => item.StableKey, StringComparer.Ordinal)) EditorGUILayout.LabelField("    " + action.StableKey, action.Kind + (action.TargetId.HasValue ? " -> " + action.TargetId.Value.Value : string.Empty));
                }
            }
        }

    }
}
