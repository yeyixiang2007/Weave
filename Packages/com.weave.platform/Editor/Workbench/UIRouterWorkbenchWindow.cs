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

    public sealed class UIRouterWorkbenchWindow : EditorWindow
    {
        private Vector2 _scroll;
        [MenuItem("Tools/Weave/UI Router")]
        public static void Open()
        {
            var window = GetWindow<UIRouterWorkbenchWindow>();
            window.titleContent = new GUIContent("UI Router");
            window.minSize = new Vector2(620f, 360f);
            window.Show();
        }
        private void OnGUI()
        {
            if (UIRouterWorkbenchRegistry.Registered.Count == 0) { EditorGUILayout.HelpBox("No UIRouter is registered by the active composition.", MessageType.Info); return; }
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
