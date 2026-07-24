#nullable enable

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Weave.UI;

namespace Weave.Editor.Workbench
{
    public static class UIRouterWorkbenchRegistry
    {
        private static readonly Dictionary<string, UIRouter> Routers = new Dictionary<string, UIRouter>(StringComparer.Ordinal);
        public static void Register(string id, UIRouter router)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A UI router identifier is required.", nameof(id));
            if (router == null) throw new ArgumentNullException(nameof(router));
            if (!Routers.TryAdd(id, router)) throw new InvalidOperationException("UI router identifiers must be unique.");
        }
        internal static IReadOnlyDictionary<string, UIRouter> Registered => Routers;
    }

    public sealed class UIRouterCommandPanelTab : ICommandPanelTab
    {
        private Vector2 _scroll;
        public string Id => "ui-router";
        public string DisplayName => "UI Router";

        public void Draw(CommandPanelContext context)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Active Router Diagnostics", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Refresh")) context.Repaint();
            }
            if (UIRouterWorkbenchRegistry.Registered.Count == 0) { EditorGUILayout.HelpBox("No UIRouter is registered by the active composition. Register a router from product composition to inspect its page and modal stacks here.", MessageType.Info); return; }
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var pair in UIRouterWorkbenchRegistry.Registered)
            {
                var diagnostics = pair.Value.Diagnostics;
                EditorGUILayout.LabelField(pair.Key + "  " + pair.Value.Backend.Name, EditorStyles.boldLabel);
                Draw("Pages", diagnostics.Pages);
                Draw("Modals", diagnostics.Modals);
                var views = pair.Value.ViewDiagnostics;
                EditorGUILayout.LabelField("Views", views.Views.Count + " views, " + views.ActiveScopes + " scopes, " + views.ActiveBindings + " bindings, " + views.ActiveHandles + " handles");
                EditorGUILayout.Space();
            }
            EditorGUILayout.EndScrollView();
        }
        private static void Draw(string label, IReadOnlyList<UIScreenDiagnostic> entries)
        {
            EditorGUILayout.LabelField(label, EditorStyles.miniBoldLabel);
            foreach (var entry in entries) EditorGUILayout.LabelField(entry.Screen.Value, entry.Presentation + " / " + entry.Lifecycle);
        }
    }
}
