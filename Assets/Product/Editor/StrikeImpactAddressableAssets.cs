#nullable enable

using System;
using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build.DataBuilders;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace Weave.Product.Editor
{
    public static class StrikeImpactAddressableAssets
    {
        public static void CreateAssets()
        {
            const string root = "Assets/Product/Presentation";
            const string audioPath = root + "/strike-impact.wav";
            const string prefabPath = root + "/StrikeImpact.prefab";
            const string uiRoot = "Assets/Product/UI";
            const string detailsPath = uiRoot + "/ReferenceCombatDetails.prefab";
            const string confirmationPath = uiRoot + "/ReferenceCombatStrikeConfirmation.prefab";
            Directory.CreateDirectory(root);
            if (!File.Exists(audioPath)) File.WriteAllBytes(audioPath, CreateImpactWave());
            AssetDatabase.ImportAsset(audioPath, ImportAssetOptions.ForceSynchronousImport);

            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
            {
                var source = new GameObject("Strike Impact");
                var particleSystem = source.AddComponent<ParticleSystem>();
                var main = particleSystem.main;
                main.duration = 0.25f;
                main.startLifetime = 0.2f;
                main.startSpeed = 1.5f;
                main.startSize = 0.2f;
                main.loop = false;
                var emission = particleSystem.emission;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 12) });
                PrefabUtility.SaveAsPrefabAsset(source, prefabPath);
                UnityEngine.Object.DestroyImmediate(source);
            }

            CreateUIViewPrefab(detailsPath, "Reference Combat Details View");
            CreateUIViewPrefab(confirmationPath, "Reference Combat Strike Confirmation View");

            var settings = GetOrCreateSettings();
            SetAddress(settings, audioPath, "presentation/strike-impact/audio");
            SetAddress(settings, prefabPath, "presentation/strike-impact/vfx");
            SetAddress(settings, detailsPath, "ui/reference-combat/details");
            SetAddress(settings, confirmationPath, "ui/reference-combat/strike-confirmation");
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        public static void BuildContent()
        {
            CreateAssets();
            var settings = GetOrCreateSettings();
            var previousBuilder = settings.ActivePlayerDataBuilderIndex;
            var packedBuilder = FindPackedBuilder(settings);
            try
            {
                settings.ActivePlayerDataBuilderIndex = packedBuilder;
                AddressableAssetSettings.BuildPlayerContent(out var result);
                if (!string.IsNullOrWhiteSpace(result.Error))
                {
                    throw new InvalidOperationException(result.Error);
                }
            }
            finally
            {
                settings.ActivePlayerDataBuilderIndex = previousBuilder;
                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssets();
            }
        }

        private static int FindPackedBuilder(AddressableAssetSettings settings)
        {
            for (var index = 0; index < settings.DataBuilders.Count; index++)
            {
                if (settings.DataBuilders[index] is BuildScriptPackedMode)
                {
                    return index;
                }
            }

            throw new InvalidOperationException("The packed Addressables builder is unavailable.");
        }

        private static AddressableAssetSettings GetOrCreateSettings()
        {
            var settings = AddressableAssetSettingsDefaultObject.Settings
                ?? AssetDatabase.LoadAssetAtPath<AddressableAssetSettings>(
                    "Assets/AddressableAssetsData/AddressableAssetSettings.asset")
                ?? AddressableAssetSettings.Create(
                    "Assets/AddressableAssetsData",
                    "AddressableAssetSettings",
                    true,
                    true);
            if (AddressableAssetSettingsDefaultObject.Settings != settings)
            {
                AddressableAssetSettingsDefaultObject.Settings = settings;
            }

            return settings;
        }

        private static void SetAddress(AddressableAssetSettings settings, string path, string address)
        {
            var guid = AssetDatabase.AssetPathToGUID(path);
            var entry = settings.CreateOrMoveEntry(guid, settings.DefaultGroup);
            entry.address = address;
        }

        private static void CreateUIViewPrefab(string path, string name)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null)
            {
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? throw new InvalidOperationException("A prefab directory is required."));
            var root = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup));
            PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
        }

        private static byte[] CreateImpactWave()
        {
            const int sampleRate = 22050;
            const int samples = 3308;
            var bytes = new byte[44 + samples * 2];
            WriteAscii(bytes, 0, "RIFF");
            WriteInt(bytes, 4, bytes.Length - 8);
            WriteAscii(bytes, 8, "WAVEfmt ");
            WriteInt(bytes, 16, 16);
            WriteShort(bytes, 20, 1);
            WriteShort(bytes, 22, 1);
            WriteInt(bytes, 24, sampleRate);
            WriteInt(bytes, 28, sampleRate * 2);
            WriteShort(bytes, 32, 2);
            WriteShort(bytes, 34, 16);
            WriteAscii(bytes, 36, "data");
            WriteInt(bytes, 40, samples * 2);
            for (var index = 0; index < samples; index++)
            {
                var time = index / (float)sampleRate;
                var amplitude = Mathf.Exp(-time * 24f) * Mathf.Sin(time * 1300f * Mathf.PI * 2f);
                WriteShort(bytes, 44 + index * 2, (short)(amplitude * short.MaxValue * 0.45f));
            }

            return bytes;
        }

        private static void WriteAscii(byte[] bytes, int offset, string text)
        {
            for (var index = 0; index < text.Length; index++) bytes[offset + index] = (byte)text[index];
        }

        private static void WriteInt(byte[] bytes, int offset, int value)
        {
            bytes[offset] = (byte)value;
            bytes[offset + 1] = (byte)(value >> 8);
            bytes[offset + 2] = (byte)(value >> 16);
            bytes[offset + 3] = (byte)(value >> 24);
        }

        private static void WriteShort(byte[] bytes, int offset, short value)
        {
            bytes[offset] = (byte)value;
            bytes[offset + 1] = (byte)(value >> 8);
        }
    }
}
