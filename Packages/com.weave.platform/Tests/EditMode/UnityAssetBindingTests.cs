#nullable enable

using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Weave.Contracts;
using Weave.Editor.UnityContent;

namespace Weave.Tests
{
    public sealed class UnityAssetBindingTests
    {
        private const string FixtureFolder = "Assets/UnityAssetBindingFixtures";

        [SetUp]
        public void SetUp()
        {
            AssetDatabase.DeleteAsset(FixtureFolder);
            AssetDatabase.CreateFolder("Assets", "UnityAssetBindingFixtures");
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(FixtureFolder);
            AssetDatabase.Refresh();
        }

        [Test]
        public void MovingAssetPreservesContentIdentifierAndGuid()
        {
            var originalPath = $"{FixtureFolder}/Original.asset";
            var movedPath = $"{FixtureFolder}/Moved.asset";
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<BindingFixtureAsset>(), originalPath);
            var guid = AssetDatabase.AssetPathToGUID(originalPath);
            var catalog = CreateCatalog(new UnityAssetBinding("visual.hero", guid, "visual.hero"));

            Assert.That(UnityAssetBindingCatalogValidator.TryResolve(
                catalog, new ContentId("visual.hero"), out var beforeMove), Is.True);
            var beforeExport = UnityAssetBindingExporter.Export(catalog);
            Assert.That(AssetDatabase.MoveAsset(originalPath, movedPath), Is.Empty);
            Assert.That(UnityAssetBindingCatalogValidator.TryResolve(
                catalog, new ContentId("visual.hero"), out var afterMove), Is.True);
            var afterExport = UnityAssetBindingExporter.Export(catalog);

            Assert.That(beforeMove.ContentId, Is.EqualTo(new ContentId("visual.hero")));
            Assert.That(afterMove.ContentId, Is.EqualTo(beforeMove.ContentId));
            Assert.That(beforeMove.AssetGuid, Is.EqualTo(guid));
            Assert.That(afterMove.AssetGuid, Is.EqualTo(guid));
            Assert.That(beforeMove.CurrentAssetPath, Is.EqualTo(originalPath));
            Assert.That(afterMove.CurrentAssetPath, Is.EqualTo(movedPath));
            Assert.That(afterExport.Single().ContentId, Is.EqualTo(beforeExport.Single().ContentId));
            Assert.That(afterExport.Single().AssetGuid, Is.EqualTo(beforeExport.Single().AssetGuid));
        }

        [Test]
        public void DuplicateContentBindingIsRejectedAfterNormalization()
        {
            var assetPath = $"{FixtureFolder}/Duplicate.asset";
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<BindingFixtureAsset>(), assetPath);
            var guid = AssetDatabase.AssetPathToGUID(assetPath);
            var catalog = CreateCatalog(
                new UnityAssetBinding("visual.hero", guid, "visual.hero"),
                new UnityAssetBinding("VISUAL.HERO", guid, "visual.hero.copy"));

            var result = UnityAssetBindingCatalogValidator.Validate(catalog);
            var codes = result.Diagnostics.Select(item => item.Code).ToArray();

            Assert.That(result.IsValid, Is.False);
            Assert.That(codes, Does.Contain("content.binding.content_id_duplicate"));
            Assert.That(codes, Does.Contain("content.binding.asset_guid_duplicate"));
        }

        [Test]
        public void MissingAssetGuidProducesStableDiagnostic()
        {
            var catalog = CreateCatalog(new UnityAssetBinding(
                "visual.missing",
                string.Empty,
                "visual.missing"));

            var result = UnityAssetBindingCatalogValidator.Validate(catalog);

            Assert.That(result.IsValid, Is.False);
            Assert.That(result.Diagnostics.Select(item => item.Code),
                Does.Contain("content.binding.asset_guid_missing"));
            Assert.Throws<InvalidOperationException>(() => UnityAssetBindingExporter.Export(catalog));
        }

        [Test]
        public void DeletedAssetProducesUnresolvedGuidDiagnostic()
        {
            var assetPath = $"{FixtureFolder}/Deleted.asset";
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<BindingFixtureAsset>(), assetPath);
            var guid = AssetDatabase.AssetPathToGUID(assetPath);
            Assert.That(AssetDatabase.DeleteAsset(assetPath), Is.True);
            var catalog = CreateCatalog(new UnityAssetBinding(
                "visual.deleted",
                guid,
                "visual.deleted"));

            var result = UnityAssetBindingCatalogValidator.Validate(catalog);

            Assert.That(result.IsValid, Is.False);
            Assert.That(result.Diagnostics.Select(item => item.Code),
                Does.Contain("content.binding.asset_guid_unresolved"));
            Assert.Throws<InvalidOperationException>(() => UnityAssetBindingExporter.Export(catalog));
        }

        private static UnityAssetBindingCatalog CreateCatalog(params UnityAssetBinding[] bindings)
        {
            var catalog = ScriptableObject.CreateInstance<UnityAssetBindingCatalog>();
            catalog.ReplaceBindings(bindings);
            return catalog;
        }

    }
}
