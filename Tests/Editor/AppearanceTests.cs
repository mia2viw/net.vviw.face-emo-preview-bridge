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
