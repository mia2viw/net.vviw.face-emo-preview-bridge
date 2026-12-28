using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Vviw.FaceEmoPreviewBridge.Tests
{
    public class AppearanceTests
    {
        private readonly List<Object> owned = new List<Object>();

        private T Own<T>(T value) where T : Object { owned.Add(value); return value; }

        private Material Material(Color color)
        {
            var material = Own(new Material(Shader.Find("Unlit/Color")));
            material.color = color;
            return material;
        }

        private MeshRenderer Renderer(GameObject root, string name, Material material)
        {
            var child = new GameObject(name);
            child.transform.SetParent(root.transform, false);
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        [TearDown]
        public void Cleanup()
        {
            for (int i = owned.Count - 1; i >= 0; i--) if (owned[i] != null) Object.DestroyImmediate(owned[i]);
            owned.Clear();
        }

        [Test]
        public void BridgeInstalledForProjectVersions()
        {
            var installed = typeof(PreviewBridge).GetField("installed", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(installed, Is.Not.Null);
            Assert.That(installed.GetValue(null), Is.True,
                "FaceEmo/NDMFの対象メソッドを検出しHarmonyパッチを登録できること。");
        }

        [Test]
        public void InactiveReferencePreservesDisabledChildrenAndSceneFlags()
        {
            var root = Own(new GameObject("Reference"));
            var enabledChild = new GameObject("Enabled");
            enabledChild.transform.SetParent(root.transform);
            var disabledChild = new GameObject("Disabled");
            disabledChild.transform.SetParent(root.transform);
            disabledChild.SetActive(false);
            root.SetActive(false);
            Assert.That(LocalReferencePreview.IsActiveBelowReference(enabledChild.transform, root.transform), Is.True);
            Assert.That(LocalReferencePreview.IsActiveBelowReference(disabledChild.transform, root.transform), Is.False);
            Assert.That(root.activeSelf, Is.False);
            Assert.That(disabledChild.activeSelf, Is.False);
        }

        [Test]
        public void ReferenceMatchingRequiresSameMeshAndPreservesDuplicateNames()
        {
            var source = Own(new GameObject("Reference"));
            var target = Own(new GameObject("Variant"));
            var material = Material(Color.blue);
            var mesh = Own(new Mesh());
            var first = Renderer(source, "Body", material);
            var second = Renderer(source, "Body", material);
            var targetFirst = Renderer(target, "Body", material);
            foreach (var r in new[] { first, second, targetFirst }) r.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            Assert.That(LocalReferencePreview.RendererKey(first, source.transform),
                Is.EqualTo(LocalReferencePreview.RendererKey(targetFirst, target.transform)));
            Assert.That(LocalReferencePreview.RendererKey(first, source.transform),
                Is.Not.EqualTo(LocalReferencePreview.RendererKey(second, source.transform)));
            Assert.That(LocalReferencePreview.Compatible(first, targetFirst), Is.True);
            targetFirst.GetComponent<MeshFilter>().sharedMesh = Own(new Mesh());
            Assert.That(LocalReferencePreview.Compatible(first, targetFirst), Is.False);
        }

        [Test]
        public void ReferenceColorsChangeOnlyProxiesAndDisposeOnlyOwnedMaterials()
        {
            var root = Own(new GameObject("Fixture"));
            var blue = Material(Color.blue);
            var red = Material(Color.red);
            var source = Renderer(root, "Source", blue);
            var target = Renderer(root, "Target", blue);
            var sourceProxy = Renderer(root, "SourceProxy", red);
            var targetProxy = Renderer(root, "TargetProxy", blue);
            var pairs = new[] { (source as UnityEngine.Renderer, sourceProxy as UnityEngine.Renderer),
                (target as UnityEngine.Renderer, targetProxy as UnityEngine.Renderer) };
            var node = new LocalReferencePreview.ReferenceColorsNode(source, pairs);
            var ownedMaterial = targetProxy.sharedMaterial;
            try
            {
                Assert.That(ownedMaterial.color, Is.EqualTo(Color.red));
                Assert.That(ownedMaterial, Is.Not.SameAs(red));
                // Texture preview nodes can restore their own arrays before our OnFrame.
                targetProxy.sharedMaterial = blue;
                node.OnFrame(target, targetProxy);
                Assert.That(targetProxy.sharedMaterial, Is.SameAs(ownedMaterial));
                Assert.That(source.sharedMaterial, Is.SameAs(blue));
                Assert.That(target.sharedMaterial, Is.SameAs(blue));
                Assert.That(sourceProxy.sharedMaterial, Is.SameAs(red));
            }
            finally { node.Dispose(); }
            Assert.That(ownedMaterial == null, Is.True);
            Assert.That(red != null, Is.True);
            Assert.That(blue != null, Is.True);
        }

        [Test]
        public void CopiesPreviewAppearanceWithoutChangingOriginalOrMesh()
        {
            var source = Own(new GameObject("Source"));
            var proxyRoot = Own(new GameObject("Proxy"));
            var originalMaterial = Material(Color.blue);
            var previewMaterial = Material(Color.red);
            var original = Renderer(source, "Face", originalMaterial);
            var mesh = Own(new Mesh());
            original.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var proxy = Renderer(proxyRoot, "Face", previewMaterial);
            var block = new MaterialPropertyBlock();
            block.SetColor("_Color", Color.green);
            proxy.SetPropertyBlock(block, 0);
            var clone = Own(Object.Instantiate(source));
            var copy = clone.GetComponentInChildren<MeshRenderer>();

            PreviewBridge.CopyAppearance(source.transform, clone.transform,
                new Dictionary<UnityEngine.Renderer, UnityEngine.Renderer> { { original, proxy } });

            Assert.That(copy.sharedMaterial, Is.SameAs(previewMaterial));
            Assert.That(original.sharedMaterial, Is.SameAs(originalMaterial));
            Assert.That(proxy.sharedMaterial, Is.SameAs(previewMaterial));
            Assert.That(copy.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(mesh));
            Assert.That(originalMaterial.color, Is.EqualTo(Color.blue));
            copy.GetPropertyBlock(block, 0);
            Assert.That(block.GetColor("_Color"), Is.EqualTo(Color.green));
            original.GetPropertyBlock(block, 0);
            Assert.That(block.isEmpty, Is.True);

            // Disabling NDMF or the bridge restores the source appearance on the copy.
            PreviewBridge.CopyAppearance(source.transform, clone.transform, null);
            Assert.That(copy.sharedMaterial, Is.SameAs(originalMaterial));
            copy.GetPropertyBlock(block, 0);
            Assert.That(block.isEmpty, Is.True);
        }

        [Test]
        public void DuplicateSiblingNamesMapToTheirOwnRenderer()
        {
            var source = Own(new GameObject("Source"));
            var proxyRoot = Own(new GameObject("Proxy"));
            var blue = Material(Color.blue);
            var red = Material(Color.red);
            var first = Renderer(source, "Face", blue);
            Renderer(source, "Face", blue);
            var proxy = Renderer(proxyRoot, "Preview", red);
            var clone = Own(Object.Instantiate(source));

            PreviewBridge.CopyAppearance(source.transform, clone.transform,
                new Dictionary<UnityEngine.Renderer, UnityEngine.Renderer> { { first, proxy } });

            Assert.That(clone.transform.GetChild(0).GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(red));
            Assert.That(clone.transform.GetChild(1).GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(blue));
        }

        [Test]
        public void IncompatibleMaterialSlotsAreSkipped()
        {
            var source = Own(new GameObject("Source"));
            var proxyRoot = Own(new GameObject("Proxy"));
            var blue = Material(Color.blue);
            var red = Material(Color.red);
            var original = Renderer(source, "Face", blue);
            var proxy = Renderer(proxyRoot, "Preview", red);
            proxy.sharedMaterials = new[] { red, red };
            var clone = Own(Object.Instantiate(source));

            PreviewBridge.CopyAppearance(source.transform, clone.transform,
                new Dictionary<UnityEngine.Renderer, UnityEngine.Renderer> { { original, proxy } });

            Assert.That(clone.GetComponentInChildren<MeshRenderer>().sharedMaterial, Is.SameAs(blue));
            Assert.That(original.sharedMaterials.Length, Is.EqualTo(1));
        }
    }
}
