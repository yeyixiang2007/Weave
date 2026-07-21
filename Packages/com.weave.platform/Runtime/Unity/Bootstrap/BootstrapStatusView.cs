#nullable enable

using UnityEngine;

namespace Weave.Unity.Bootstrap
{
    public sealed class BootstrapStatusView : MonoBehaviour
    {
        [SerializeField] private RootLifetimeScope? rootLifetimeScope;

        private void OnGUI()
        {
            var state = rootLifetimeScope != null ? rootLifetimeScope.StartupState : null;
            if (state == null || state.Status != BootstrapStartupStatus.Rejected)
            {
                return;
            }

            var content = "Runtime unavailable";
            foreach (var diagnostic in state.Diagnostics)
            {
                content += "\n\n" + diagnostic.Code + "\n" + diagnostic.Message;
            }

            var logs = rootLifetimeScope.BootstrapLogs;
            if (logs != null)
            {
                foreach (var entry in logs.Snapshot())
                {
                    content += "\n\n[" + entry.Level + "] " + entry.EventId + "\n" + entry.MessageTemplate;
                    foreach (var property in entry.Properties)
                    {
                        content += " " + property.Name + "=" + property.Value;
                    }
                }
            }

            var margin = 24f;
            var area = new Rect(margin, margin, Screen.width - (margin * 2f), Screen.height - (margin * 2f));
            GUI.Box(area, GUIContent.none);
            GUI.Label(new Rect(area.x + margin, area.y + margin, area.width - (margin * 2f), area.height - (margin * 2f)), content);
        }
    }
}
