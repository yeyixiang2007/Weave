#nullable enable

using System.IO;
using UnityEngine;

namespace Weave.Product.Tests
{
    internal static class ReferenceCombatPlayModeSaveIsolation
    {
        public static void Clear()
        {
            var directory = Path.Combine(Application.persistentDataPath, "Weave", "ReferenceCombat");
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }
}
