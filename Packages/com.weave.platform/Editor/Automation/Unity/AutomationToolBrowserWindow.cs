#nullable enable

using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Weave.Editor.Automation.Contracts;

namespace Weave.Unity.Editor.Automation
{
    public sealed class AutomationToolBrowserWindow : EditorWindow
    {
        private Vector2 _scroll;
        private EditorToolDescriptor? _selected;

        [MenuItem("Tools/Weave/Automation Tool Browser", false, 30)]
        public static void Open()
        {
            var window = GetWindow<AutomationToolBrowserWindow>();
            window.titleContent = new GUIContent("Weave Automation");
            window.minSize = new Vector2(680f, 420f);
            window.Show();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("Profile: local development session", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Refresh", EditorStyles.toolbarButton)) Repaint();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(position.width * .46f))) DrawTools();
                using (new EditorGUILayout.VerticalScope()) DrawDetails();
            }
        }

        private void DrawTools()
        {
            EditorGUILayout.LabelField("Registered Tools", EditorStyles.boldLabel);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var descriptor in UnityEditorAutomationGateway.Current.ListTools())
            {
                if (GUILayout.Toggle(ReferenceEquals(_selected, descriptor), descriptor.ToolId + "  " + descriptor.Access, "Button")) _selected = descriptor;
            }
            EditorGUILayout.EndScrollView();
        }

        private void DrawDetails()
        {
            EditorGUILayout.LabelField("Descriptor", EditorStyles.boldLabel);
            if (_selected == null) { EditorGUILayout.HelpBox("Select a Tool to inspect its contract.", MessageType.Info); }
            else
            {
                EditorGUILayout.LabelField("Id", _selected.ToolId);
                EditorGUILayout.LabelField("Version", _selected.ToolVersion);
                EditorGUILayout.LabelField("Access", _selected.Access.ToString());
                EditorGUILayout.LabelField("Risk", _selected.Risk.ToString());
                EditorGUILayout.LabelField("State", _selected.RequiredEditorState);
                EditorGUILayout.TextArea(_selected.InputSchema, GUILayout.MinHeight(100f));
            }
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("MCP Sessions", EditorStyles.boldLabel);
            foreach (var manifest in Directory.Exists(SessionDirectory) ? Directory.GetFiles(SessionDirectory, "*.json") : Array.Empty<string>())
            {
                try
                {
                    var session = JObject.Parse(File.ReadAllText(manifest));
                    EditorGUILayout.LabelField(session.Value<string>("projectId") ?? "unknown", "Process " + session.Value<int?>("processId") + "  Session " + ShortId(session.Value<string>("sessionId")));
                }
                catch (Exception) { EditorGUILayout.LabelField("Unreadable session manifest", Path.GetFileName(manifest)); }
            }
        }

        private static string SessionDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Weave", "EditorAutomation", "Sessions");
        private static string ShortId(string? value) => string.IsNullOrEmpty(value) ? "unknown" : value!.Substring(0, Math.Min(8, value.Length));
    }

    public sealed class McpSessionMonitorWindow : EditorWindow
    {
        private Vector2 _scroll;

        [MenuItem("Tools/Weave/MCP Session Monitor", false, 31)]
        public static void Open()
        {
            var window = GetWindow<McpSessionMonitorWindow>();
            window.titleContent = new GUIContent("MCP Sessions");
            window.minSize = new Vector2(520f, 240f);
            window.Show();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("Authenticated Editor sessions", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Refresh", EditorStyles.toolbarButton)) Repaint();
            }
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Weave", "EditorAutomation", "Sessions");
            foreach (var manifest in Directory.Exists(directory) ? Directory.GetFiles(directory, "*.json") : Array.Empty<string>())
            {
                try
                {
                    var session = JObject.Parse(File.ReadAllText(manifest));
                    EditorGUILayout.LabelField("Project", session.Value<string>("projectId") ?? "unknown");
                    EditorGUILayout.LabelField("Process", (session.Value<int?>("processId") ?? 0).ToString());
                    EditorGUILayout.LabelField("Session", session.Value<string>("sessionId") ?? "unknown");
                    EditorGUILayout.Space();
                }
                catch (Exception) { EditorGUILayout.HelpBox("Unreadable session manifest: " + Path.GetFileName(manifest), MessageType.Warning); }
            }
            EditorGUILayout.EndScrollView();
        }
    }
}
