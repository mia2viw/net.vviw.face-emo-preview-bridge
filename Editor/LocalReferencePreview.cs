using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using nadena.dev.ndmf.preview;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Vviw.FaceEmoPreviewBridge
{
    // Preview-only reference colors. The most recently opened/focused FaceEmo
    // supplies the reference; avatar settings and scene activation are untouched.
    internal static class LocalReferencePreview
    {
        private static GameObject reference;
        private static PreviewSession session;
        private static IDisposable registration;
        private static double nextCheck;
        private static Component openedLauncher;
        private static EditorWindow observedWindow;
        private static string observedPath;
        private static readonly SequencePoint Point = new SequencePoint { DebugString = "FaceEmo reference colors" };

        internal static GameObject Reference => reference;
        private static bool IsEnabled => PreviewBridge.Enabled && !EditorApplication.isPlayingOrWillChangePlaymode;

        internal static void Install(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(ComputeContextQueries), nameof(ComputeContextQueries.GetAvatarRoots)),
                postfix: new HarmonyMethod(typeof(LocalReferencePreview), nameof(IncludeReference)));
            harmony.Patch(AccessTools.Method(typeof(ComputeContextQueries), nameof(ComputeContextQueries.ActiveInHierarchy)),
                postfix: new HarmonyMethod(typeof(LocalReferencePreview), nameof(ReferenceActivity)));
            var windowType = AccessTools.TypeByName("Suzuryg.FaceEmo.AppMain.MainWindow");
            if (windowType != null)
            {
                harmony.Patch(AccessTools.Method(windowType, "Build"),
                    postfix: new HarmonyMethod(typeof(LocalReferencePreview), nameof(AfterWindowBuilt)));
                harmony.Patch(AccessTools.Method(windowType, "OnGUI"),
                    postfix: new HarmonyMethod(typeof(LocalReferencePreview), nameof(AfterWindowGUI)));
            }
            EditorApplication.update += Update;
            AssemblyReloadEvents.beforeAssemblyReload += Cleanup;
            EditorApplication.delayCall += Update;
        }

        private static void AfterWindowBuilt(object __instance)
        {
            SelectWindow(__instance);
            PreviewBridge.RequestRealtimeRefresh();
        }

        private static void AfterWindowGUI(object __instance)
        {
            if (EditorWindow.focusedWindow == __instance as EditorWindow) SelectWindow(__instance);
        }

        private static string HierarchyPath(Transform item)
        {
            var names = new Stack<string>();
            for (var t = item; t != null; t = t.parent) names.Push(t.name);
            return "/" + string.Join("/", names);
        }

        private static void SelectWindow(object window)
        {
            var path = AccessTools.Field(window.GetType(), "_launcherObjectPath")?.GetValue(window) as string;
            if (observedWindow == window as EditorWindow && observedPath == path && openedLauncher != null) return;
            var launcherType = AccessTools.TypeByName("Suzuryg.FaceEmo.Components.FaceEmoLauncherComponent");
            if (string.IsNullOrEmpty(path) || launcherType == null) return;
            var matches = Resources.FindObjectsOfTypeAll(launcherType).OfType<Component>()
                .Where(c => c != null && c.gameObject.scene.IsValid() && !EditorSceneManager.IsPreviewScene(c.gameObject.scene)
                    && HierarchyPath(c.transform) == path).ToArray();
            var activeSceneMatches = matches.Where(c => c.gameObject.scene == SceneManager.GetActiveScene()).ToArray();
            var launcher = activeSceneMatches.Length == 1 ? activeSceneMatches[0] : matches.Length == 1 ? matches[0] : null;
            if (launcher == null) return;
            observedWindow = window as EditorWindow;
            observedPath = path;
            if (launcher == openedLauncher) return;
            openedLauncher = launcher;
            nextCheck = 0;
            PreviewBridge.RequestRealtimeRefresh();
        }

        private static GameObject LauncherTarget(Component launcher)
        {
            if (launcher == null || !launcher.gameObject.scene.IsValid() || EditorSceneManager.IsPreviewScene(launcher.gameObject.scene)) return null;
            var setting = AccessTools.Field(launcher.GetType(), "AV3Setting")?.GetValue(launcher);
            var avatar = setting == null ? null : AccessTools.Field(setting.GetType(), "TargetAvatar")?.GetValue(setting) as Component;
            return avatar != null && avatar.gameObject.scene == launcher.gameObject.scene ? avatar.gameObject : null;
        }

        private static GameObject ResolveReference()
        {
            if (!IsEnabled) return null;
            var openedTarget = LauncherTarget(openedLauncher);
            if (openedTarget != null) return openedTarget;
            var launcherType = AccessTools.TypeByName("Suzuryg.FaceEmo.Components.FaceEmoLauncherComponent");
            if (launcherType == null) return null;
            foreach (var item in Resources.FindObjectsOfTypeAll(launcherType))
            {
                var launcher = item as Component;
                if (launcher == null || launcher.gameObject.scene != SceneManager.GetActiveScene()) continue;
                var target = LauncherTarget(launcher);
                if (target != null) return target;
            }
            return null;
        }

        private static void Update()
        {
            if (EditorApplication.timeSinceStartup < nextCheck) return;
            nextCheck = EditorApplication.timeSinceStartup + 0.25;
            var nextReference = ResolveReference();
            var nextSession = IsEnabled && nextReference != null ? PreviewSession.Current : null;
            if (reference == nextReference && ReferenceEquals(session, nextSession)) return;
            DisposeRegistration();
            registration = null;
            reference = nextReference;
            session = nextSession;
            if (session != null)
            {
                registration = session.AddMutator(Point, new ReferenceColorsFilter());
                // Re-evaluate groups that were built before the inactive source was included.
                session.ForceRebuild();
            }
            PreviewBridge.Refresh();
            SceneView.RepaintAll();
        }

        private static void IncludeReference(ref ImmutableList<GameObject> __result)
        {
            if (IsEnabled && reference != null && !__result.Contains(reference)) __result = __result.Add(reference);
        }

        private static void ReferenceActivity(GameObject obj, ref bool __result)
        {
            if (__result || !IsEnabled || reference == null || obj == null) return;
            if (obj.transform == reference.transform || obj.transform.IsChildOf(reference.transform))
                __result = IsActiveBelowReference(obj.transform, reference.transform);
        }

        internal static bool IsActiveBelowReference(Transform item, Transform root)
        {
            for (var current = item; current != null; current = current.parent)
            {
                if (current == root) return true;
                if (!current.gameObject.activeSelf) return false;
            }
            return false;
        }

        internal static string RendererKey(Renderer renderer, Transform root)
        {
            var parts = new Stack<string>();
            for (var t = renderer.transform; t != root; t = t.parent)
            {
                if (t == null) return null;
                int duplicateIndex = 0;
                for (int i = 0; i < t.GetSiblingIndex(); i++)
                    if (t.parent.GetChild(i).name == t.name) duplicateIndex++;
                parts.Push(t.name.Length + ":" + t.name + ":" + duplicateIndex);
            }
            var peers = renderer.GetComponents<Renderer>();
            return string.Join("/", parts) + "#" + renderer.GetType().FullName + ":" + Array.IndexOf(peers, renderer);
        }

        internal static bool Compatible(Renderer source, Renderer target)
        {
            if (source == null || target == null || source.GetType() != target.GetType()) return false;
            if (source.sharedMaterials.Length != target.sharedMaterials.Length) return false;
            if (source is SkinnedMeshRenderer a && target is SkinnedMeshRenderer b)
                return a.sharedMesh != null && a.sharedMesh == b.sharedMesh;
            if (source is MeshRenderer && target is MeshRenderer)
            {
                var aMesh = source.GetComponent<MeshFilter>();
                var bMesh = target.GetComponent<MeshFilter>();
                return aMesh != null && bMesh != null && aMesh.sharedMesh != null && aMesh.sharedMesh == bMesh.sharedMesh;
            }
            return false;
        }

        private static void Cleanup()
        {
            EditorApplication.update -= Update;
            DisposeRegistration();
            registration = null;
            reference = null;
            session = null;
            openedLauncher = null;
            observedWindow = null;
            observedPath = null;
        }

        private static void DisposeRegistration()
        {
            try { registration?.Dispose(); }
            catch (ObjectDisposedException) { /* NDMF may replace a session before the next editor tick. */ }
        }

        private sealed class ReferenceColorsFilter : IRenderFilter
        {
            public bool StrictRenderGroup => true;

            public ImmutableList<RenderGroup> GetTargetGroups(ComputeContext context)
            {
                var root = reference;
                if (!IsEnabled || root == null) return ImmutableList<RenderGroup>.Empty;
                var roots = context.GetAvatarRoots().Where(r => r != null && r.scene == root.scene && r != root).ToArray();
                var targetMaps = roots.Select(r => context.GetComponentsInChildren<Renderer>(r, true)
                    .ToDictionary(renderer => RendererKey(renderer, r.transform), renderer => renderer)).ToArray();
                var result = ImmutableList.CreateBuilder<RenderGroup>();
                foreach (var source in context.GetComponentsInChildren<Renderer>(root, true))
                {
                    if (!(source is SkinnedMeshRenderer) && !(source is MeshRenderer)) continue;
                    var key = RendererKey(source, root.transform);
                    var group = new List<Renderer> { source };
                    foreach (var targets in targetMaps)
                        if (targets.TryGetValue(key, out var target) && Compatible(source, target)) group.Add(target);
                    result.Add(RenderGroup.For(group).WithData(source, (a, b) => a == b));
                }
                return result.ToImmutable();
            }

            public Task<IRenderFilterNode> Instantiate(RenderGroup group,
                IEnumerable<(Renderer, Renderer)> proxyPairs, ComputeContext context)
            {
                return Task.FromResult<IRenderFilterNode>(new ReferenceColorsNode(group.GetData<Renderer>(), proxyPairs));
            }
        }

        internal sealed class ReferenceColorsNode : IRenderFilterNode
        {
            private readonly Renderer originalSource;
            private readonly Renderer sourceProxy;
            private readonly Material[] materials;
            public RenderAspects WhatChanged => RenderAspects.Material | RenderAspects.Texture;

            internal ReferenceColorsNode(Renderer source, IEnumerable<(Renderer, Renderer)> pairs)
            {
                originalSource = source;
                var renderers = pairs.ToArray();
                sourceProxy = renderers.First(p => p.Item1 == source).Item2;
                var targets = renderers.Where(p => p.Item1 != source).ToArray();
                if (targets.Length == 0) return;
                try
                {
                    materials = sourceProxy.sharedMaterials.Select(m => m == null ? null : Object.Instantiate(m)).ToArray();
                    foreach (var pair in targets)
                        if (pair.Item2.sharedMaterials.Length == materials.Length) pair.Item2.sharedMaterials = materials;
                }
                catch { Dispose(); throw; }
            }

            public void OnFrame(Renderer original, Renderer proxy)
            {
                if (original == originalSource || sourceProxy == null) return;
                // Upstream filters (including texture previews) restore their own material
                // arrays every frame. Reapply our owned result at this final stage.
                if (materials != null && proxy.sharedMaterials.Length == materials.Length)
                    proxy.sharedMaterials = materials;
                var block = new MaterialPropertyBlock();
                sourceProxy.GetPropertyBlock(block);
                proxy.SetPropertyBlock(block.isEmpty ? null : block);
                for (int i = 0; i < Math.Min(proxy.sharedMaterials.Length, sourceProxy.sharedMaterials.Length); i++)
                {
                    block.Clear();
                    sourceProxy.GetPropertyBlock(block, i);
                    proxy.SetPropertyBlock(block.isEmpty ? null : block, i);
                }
            }

            public void Dispose()
            {
                if (materials == null) return;
                foreach (var material in materials) if (material != null) Object.DestroyImmediate(material);
            }
        }
    }
}
