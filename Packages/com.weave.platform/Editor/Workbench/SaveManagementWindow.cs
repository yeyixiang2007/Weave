#nullable enable

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Weave.Platform.Persistence;

namespace Weave.Editor.Workbench
{
    public static class SaveManagementStores
    {
        private static readonly Dictionary<string, IManagedSaveStore> Stores = new Dictionary<string, IManagedSaveStore>(StringComparer.Ordinal);
        public static void Register(string id, IManagedSaveStore store)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A managed save store identifier is required.", nameof(id));
            if (store == null) throw new ArgumentNullException(nameof(store));
            if (!Stores.TryAdd(id, store)) throw new InvalidOperationException("Managed save store identifiers must be unique.");
        }
        internal static IReadOnlyDictionary<string, IManagedSaveStore> Registered => Stores;
    }

    public sealed class SaveManagementWindow : EditorWindow
    {
        private Vector2 _scroll;

        [MenuItem("Tools/Weave/Save Management")]
        public static void Open()
        {
            var window = GetWindow<SaveManagementWindow>();
            window.titleContent = new GUIContent("Save Management");
            window.minSize = new Vector2(760f, 420f);
            window.Show();
        }

        private void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("Managed Save Stores", EditorStyles.toolbarButton);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Refresh", EditorStyles.toolbarButton)) Repaint();
            }
            if (SaveManagementStores.Registered.Count == 0)
            {
                EditorGUILayout.HelpBox("No IManagedSaveStore is registered. Register local, cloud-cache, or test stores from product composition.", MessageType.Info);
                return;
            }
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var pair in SaveManagementStores.Registered)
            {
                EditorGUILayout.LabelField(pair.Key, EditorStyles.boldLabel);
                foreach (var slot in pair.Value.ListSlots()) DrawSlot(pair.Key, pair.Value, slot);
            }
            EditorGUILayout.EndScrollView();
        }

        private static void DrawSlot(string storeId, IManagedSaveStore store, SaveSlotDescriptor slot)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(slot.SlotId, slot.Category + "  " + slot.Schema);
                EditorGUILayout.LabelField("Updated", slot.UpdatedUtc.ToLocalTime().ToString("u"));
                EditorGUILayout.LabelField("Size", slot.ByteLength.ToString(System.Globalization.CultureInfo.InvariantCulture) + " bytes");
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Backup")) Run(() => store.BackupAsync(slot.SlotId));
                    if (GUILayout.Button("Delete"))
                    {
                        if (EditorUtility.DisplayDialog("Delete Save", "Delete '" + slot.SlotId + "' from " + storeId + "?", "Delete", "Cancel")) Run(() => store.DeleteAsync(slot.SlotId));
                    }
                }
            }
        }

        private static void Run(Func<System.Threading.Tasks.Task> operation)
        {
            try { operation().GetAwaiter().GetResult(); }
            catch (Exception exception) { Debug.LogException(exception); }
        }
    }
}
