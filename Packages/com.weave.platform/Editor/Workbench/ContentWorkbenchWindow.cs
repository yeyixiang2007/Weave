#nullable enable

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Weave.Editor.Core;
using Weave.Editor.Build;

namespace Weave.Editor.Workbench
{
    public static class ContentWorkbenchProjects
    {
        private static readonly WorkbenchProjectRegistry Registry = new WorkbenchProjectRegistry();

        public static void Register(IWorkbenchProject project) => Registry.Register(project);

        internal static IReadOnlyList<IWorkbenchProject> Projects => Registry.Projects;
    }

    public sealed class ContentWorkbenchWindow : EditorWindow
    {
        private int _projectIndex;
        private int _profileIndex;
        private Vector2 _sourcesScroll;
        private Vector2 _diagnosticsScroll;
        private Vector2 _detailsScroll;
        private WorkbenchReport? _report;
        private string? _selectedSource;

        [MenuItem("Tools/Weave/New Content Project")]
        public static void CreateContentProject()
        {
            var root = EditorUtility.OpenFolderPanel("Create Content Project", Application.dataPath, string.Empty);
            if (string.IsNullOrWhiteSpace(root)) return;
            var id = System.IO.Path.GetFileName(root).Trim().ToLowerInvariant().Replace(' ', '-');
            try
            {
                var project = new ContentProjectScaffolder().Create(root, id, id + ".data.1", id + ".schema.1");
                EditorUtility.RevealInFinder(project);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Create Content Project", exception.Message, "OK");
            }
        }

        [MenuItem("Tools/Weave/Content Workbench")]
        public static void Open()
        {
            var window = GetWindow<ContentWorkbenchWindow>();
            window.titleContent = new GUIContent("Content Workbench");
            window.minSize = new Vector2(920f, 560f);
            window.Show();
        }

        [MenuItem("Tools/Weave/Open Content Project")]
        public static void OpenContentProject()
        {
            var path = EditorUtility.OpenFilePanel("Open Content Project", Application.dataPath, "json");
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                var project = new ContentProjectLoader().Load(path);
                var output = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path)!, "Build");
                ContentWorkbenchProjects.Register(new ContentProjectWorkbench(project, output));
                Open();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Open Content Project", exception.Message, "OK");
            }
        }

        private void OnGUI()
        {
            var projects = ContentWorkbenchProjects.Projects;
            if (projects.Count == 0)
            {
                EditorGUILayout.HelpBox("No content workbench project is registered. Register an IWorkbenchProject from product editor composition.", MessageType.Info);
                return;
            }

            _projectIndex = Mathf.Clamp(_projectIndex, 0, projects.Count - 1);
            var project = projects[_projectIndex];
            _profileIndex = Mathf.Clamp(_profileIndex, 0, project.ProfileIds.Count - 1);
            DrawToolbar(project, projects);
            if (_report == null)
            {
                EditorGUILayout.HelpBox("Validate the selected project to produce a content report.", MessageType.None);
                return;
            }

            DrawBody(_report);
            DrawStatus(_report);
        }

        private void DrawToolbar(IWorkbenchProject project, IReadOnlyList<IWorkbenchProject> projects)
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var names = new string[projects.Count];
                for (var index = 0; index < projects.Count; index++) names[index] = projects[index].ProjectId;
                var nextProject = EditorGUILayout.Popup(_projectIndex, names, EditorStyles.toolbarPopup, GUILayout.Width(180f));
                if (nextProject != _projectIndex) { _projectIndex = nextProject; _profileIndex = 0; _report = null; }
                var profiles = new string[project.ProfileIds.Count];
                for (var index = 0; index < profiles.Length; index++) profiles[index] = project.ProfileIds[index];
                _profileIndex = EditorGUILayout.Popup(_profileIndex, profiles, EditorStyles.toolbarPopup, GUILayout.Width(130f));
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Validate", EditorStyles.toolbarButton)) Run(project, WorkbenchCommandKind.Validate);
                using (new EditorGUI.DisabledScope(_report != null && !_report.CanPreview))
                    if (GUILayout.Button("Build Preview", EditorStyles.toolbarButton)) Run(project, WorkbenchCommandKind.PreviewBuild);
                using (new EditorGUI.DisabledScope(_report == null || !_report.CanPublish))
                    if (GUILayout.Button("Publish", EditorStyles.toolbarButton)) Run(project, WorkbenchCommandKind.Publish);
            }
        }

        private void DrawBody(WorkbenchReport report)
        {
            var width = position.width;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(width * .27f))) DrawSources(report);
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(width * .41f))) DrawDiagnostics(report);
                using (new EditorGUILayout.VerticalScope()) DrawDetails(report);
            }
        }

        private void DrawSources(WorkbenchReport report)
        {
            EditorGUILayout.LabelField("Sources", EditorStyles.boldLabel);
            _sourcesScroll = EditorGUILayout.BeginScrollView(_sourcesScroll);
            foreach (var source in report.Sources)
            {
                var label = source.Source + "  " + source.ItemCount + (source.Changed ? "  changed" : string.Empty);
                if (GUILayout.Toggle(string.Equals(_selectedSource, source.Source, StringComparison.Ordinal), label, "Button")) _selectedSource = source.Source;
            }
            EditorGUILayout.EndScrollView();
        }

        private void DrawDiagnostics(WorkbenchReport report)
        {
            EditorGUILayout.LabelField("Diagnostics", EditorStyles.boldLabel);
            _diagnosticsScroll = EditorGUILayout.BeginScrollView(_diagnosticsScroll);
            foreach (var diagnostic in report.Diagnostics)
            {
                var prefix = diagnostic.Severity == ContentDiagnosticSeverity.Error ? "Error" : "Warning";
                EditorGUILayout.LabelField(prefix + " " + diagnostic.Code, EditorStyles.miniBoldLabel);
                var location = diagnostic.Source + (diagnostic.Line == 0 ? string.Empty : ":" + diagnostic.Line);
                EditorGUILayout.LabelField(location + "  " + diagnostic.ContentId + " / " + diagnostic.FieldPath + (diagnostic.GraphNodeId == null ? string.Empty : " / node " + diagnostic.GraphNodeId), EditorStyles.miniLabel);
                EditorGUILayout.HelpBox(diagnostic.Message + "\n" + diagnostic.Recommendation, diagnostic.Severity == ContentDiagnosticSeverity.Error ? MessageType.Error : MessageType.Warning);
                if (GUILayout.Button("Open Source", EditorStyles.miniButton)) UnityEditorInternal.InternalEditorUtility.OpenFileAtLineExternal(diagnostic.Source, Math.Max(1, diagnostic.Line));
            }
            EditorGUILayout.EndScrollView();
        }

        private void DrawDetails(WorkbenchReport report)
        {
            EditorGUILayout.LabelField("Evidence", EditorStyles.boldLabel);
            _detailsScroll = EditorGUILayout.BeginScrollView(_detailsScroll);
            EditorGUILayout.LabelField("Project", report.Context.ProjectId);
            EditorGUILayout.LabelField("Profile", report.Context.ProfileId);
            EditorGUILayout.LabelField("Input fingerprint", report.Context.InputFingerprint);
            EditorGUILayout.LabelField("Toolchain", report.Context.ToolchainVersion);
            EditorGUILayout.LabelField("Artifact state", report.ArtifactState.ToString());
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Artifacts", EditorStyles.boldLabel);
            foreach (var artifact in report.Artifacts) EditorGUILayout.LabelField(artifact.Location, artifact.Hash + "  " + artifact.ByteLength);
            EditorGUILayout.EndScrollView();
        }

        private void DrawStatus(WorkbenchReport report)
        {
            var errors = 0;
            var warnings = 0;
            foreach (var diagnostic in report.Diagnostics) if (diagnostic.Severity == ContentDiagnosticSeverity.Error) errors++; else warnings++;
            EditorGUILayout.HelpBox("Errors: " + errors + "   Warnings: " + warnings + "   Artifacts: " + report.ArtifactState, errors == 0 ? MessageType.Info : MessageType.Error);
        }

        private void Run(IWorkbenchProject project, WorkbenchCommandKind command)
        {
            try { _report = project.Run(project.CreateContext(project.ProfileIds[_profileIndex]), command); }
            catch (Exception exception) { Debug.LogException(exception); ShowNotification(new GUIContent("Content command failed")); }
        }
    }
}
