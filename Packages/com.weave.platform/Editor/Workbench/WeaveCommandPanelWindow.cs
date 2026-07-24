#nullable enable

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Weave.Editor.Workbench
{
    public interface ICommandPanelTab
    {
        string Id { get; }
        string DisplayName { get; }
        void Draw(CommandPanelContext context);
    }

    public readonly struct CommandPanelContext
    {
        private readonly EditorWindow _window;
        public CommandPanelContext(EditorWindow window) { _window = window; }
        public float Width => _window.position.width;
        public void Notify(string message) => _window.ShowNotification(new GUIContent(message));
        public void Repaint() => _window.Repaint();
    }

    public sealed class WeaveCommandPanelWindow : EditorWindow
    {
        private static readonly IReadOnlyList<ICommandPanelTab> Tabs = new ICommandPanelTab[]
        {
            new ProjectCommandPanelTab(),
            new ContentCommandPanelTab(),
            new StatusEffectsCommandPanelTab(),
            new UIRouterCommandPanelTab(),
            new SaveManagementCommandPanelTab()
        };

        private int _selectedTab;

        [MenuItem("Tools/Weave/Command Panel", false, 10)]
        public static void OpenFromMenu() => Open();

        public static void Open(string? tabId = null)
        {
            var window = GetWindow<WeaveCommandPanelWindow>();
            window.titleContent = new GUIContent("Weave Command Panel");
            window.minSize = new Vector2(880f, 520f);
            if (!string.IsNullOrWhiteSpace(tabId))
            {
                for (var index = 0; index < Tabs.Count; index++)
                    if (string.Equals(Tabs[index].Id, tabId, StringComparison.Ordinal)) { window._selectedTab = index; break; }
            }
            window.Show();
        }

        private void OnGUI()
        {
            var labels = new string[Tabs.Count];
            for (var index = 0; index < Tabs.Count; index++) labels[index] = Tabs[index].DisplayName;
            _selectedTab = GUILayout.Toolbar(Mathf.Clamp(_selectedTab, 0, Tabs.Count - 1), labels, EditorStyles.toolbarButton, GUILayout.Height(28f));
            EditorGUILayout.Space(6f);
            Tabs[_selectedTab].Draw(new CommandPanelContext(this));
        }
    }
}
