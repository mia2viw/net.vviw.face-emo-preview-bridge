using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Vviw.FaceEmoPreviewBridge
{
    // No runtime component or build plugin: only temporary Editor preview copies are written.
    [InitializeOnLoad]
    internal static class PreviewBridge
    {
        private const string Id = "net.vviw.face-emo-preview-bridge";
        private const string MenuRoot = "Tools/FaceEmo Preview Bridge/";
        private const string EnabledMenu = MenuRoot + "有効";
        private static readonly List<WeakReference> Drawers = new List<WeakReference>();
        private static readonly List<WeakReference> Samplers = new List<WeakReference>();
        private static readonly Harmony Patcher = new Harmony(Id);
        private static PropertyInfo currentSession;
        private static PropertyInfo rendererMap;
        private static object previousMap;
        private static int previousAppearance;
        private static double nextPoll;
        private static bool warned;
        private static bool installed;
        private static bool refreshRequested;
        private static GameObject previousReference;
        internal static bool Enabled => EditorPrefs.GetBool(Id + ".enabled", true);

        static PreviewBridge()
        {
            Install();
            AssemblyReloadEvents.beforeAssemblyReload += () => Patcher.UnpatchAll(Id);
        }

        private static void Install()
        {
            try
            {
                var drawer = AccessTools.TypeByName("Suzuryg.FaceEmo.Detail.Drawing.ThumbnailDrawerBase");
                var sampler = AccessTools.TypeByName("Suzuryg.FaceEmo.Detail.ExpressionEditor.Models.PreviewClipSampler");
                var session = AccessTools.TypeByName("nadena.dev.ndmf.preview.PreviewSession");
                if (drawer == null || sampler == null || session == null)
                    throw new NotSupportedException("FaceEmo 1.7.0 と NDMF 1.10 以降が必要です。");
                currentSession = AccessTools.Property(session, "Current");
                rendererMap = AccessTools.Property(session, "OriginalToProxyRenderer");
                var render = AccessTools.Method(drawer, "RenderAnimatedAvatar");
                var fetch = AccessTools.Method(sampler, "FetchPreviewAvatar");
                var sample = AccessTools.Method(sampler, "StartSampling");
                if (currentSession == null || rendererMap == null || render == null || fetch == null || sample == null
                    || AccessTools.Field(drawer, "_aV3Setting") == null
                    || AccessTools.Field(sampler, "_av3Setting") == null
                    || AccessTools.Field(sampler, "_previewAvatar") == null)
                    throw new NotSupportedException("対応するプレビューAPIを確認できませんでした。");

                Patcher.Patch(render, prefix: Hook(nameof(BeforeThumbnail)));
                Patcher.Patch(render, postfix: Hook(nameof(AfterThumbnail)));
                Patcher.Patch(fetch, postfix: Hook(nameof(AfterFetch)));
                Patcher.Patch(sample, prefix: Hook(nameof(BeforeSample)));
                foreach (var constructor in AccessTools.GetDeclaredConstructors(drawer))
                    if (!constructor.IsStatic) Patcher.Patch(constructor, postfix: Hook(nameof(AfterDrawerCreated)));
                installed = true;
                LocalReferencePreview.Install(Patcher);
                Menu.SetChecked(EnabledMenu, Enabled);
                EditorApplication.update += Poll;
                EditorApplication.projectChanged += RequestRealtimeRefresh;
                Undo.undoRedoPerformed += RequestRealtimeRefresh;
            }
            catch (Exception ex)
            {
                Patcher.UnpatchAll(Id);
                Warn(ex);
            }
        }

        private static HarmonyMethod Hook(string method) => new HarmonyMethod(typeof(PreviewBridge), method);

        private static void AfterDrawerCreated(object __instance)
        {
            Track(Drawers, __instance);
            RequestRealtimeRefresh();
        }

        private static void BeforeThumbnail(object __instance, string clipGUID, GameObject animatorRoot, out Texture2D __state)
        {
            var cache = AccessTools.Field(__instance.GetType(), "_cache")?.GetValue(__instance) as Dictionary<string, Texture2D>;
            __state = cache != null && !string.IsNullOrEmpty(clipGUID) && cache.TryGetValue(clipGUID, out var previous) ? previous : null;
            ApplySafely(__instance, "_aV3Setting", animatorRoot);
        }

        private static void AfterThumbnail(object __instance, Texture2D __result, Texture2D __state)
        {
            // Live refresh replaces temporary textures repeatedly. Embedded menu icons
            // and imported assets remain owned by Unity's AssetDatabase.
            if (__state == null || __state == __result || EditorUtility.IsPersistent(__state)) return;
            var type = __instance.GetType();
            if (__state == AccessTools.Field(type, "_hourglassIcon")?.GetValue(__instance) as Texture2D
                || __state == AccessTools.Field(type, "_errorIcon")?.GetValue(__instance) as Texture2D) return;
            UnityEngine.Object.DestroyImmediate(__state);
        }

        private static void AfterFetch(object __instance)
        {
            Track(Samplers, __instance);
            BeforeSample(__instance);
            RequestRealtimeRefresh();
        }

        private static void BeforeSample(object __instance)
        {
            try
            {
                var clone = AccessTools.Field(__instance.GetType(), "_previewAvatar")?.GetValue(__instance) as GameObject;
                ApplySafely(__instance, "_av3Setting", clone);
            }
            catch (Exception ex) { Warn(ex); }
        }

        private static GameObject GetSource(object owner, string fieldName)
        {
            var setting = AccessTools.Field(owner.GetType(), fieldName)?.GetValue(owner);
            var avatar = setting == null ? null : AccessTools.Field(setting.GetType(), "TargetAvatar")?.GetValue(setting) as Component;
            return avatar == null ? null : avatar.gameObject;
        }

        private static IReadOnlyDictionary<Renderer, Renderer> GetMap()
        {
            if (!Enabled || EditorApplication.isPlayingOrWillChangePlaymode) return null;
            var session = currentSession?.GetValue(null);
            return session == null ? null : rendererMap.GetValue(session) as IReadOnlyDictionary<Renderer, Renderer>;
        }

        private static void ApplySafely(object owner, string fieldName, GameObject clone)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || clone == null) return;
            try
            {
                var source = GetSource(owner, fieldName);
                if (source == null || source == clone || EditorUtility.IsPersistent(clone)) return;
                // Fail closed if FaceEmo changes how it manages its temporary avatar.
                if (!EditorSceneManager.IsPreviewScene(clone.scene)
                    && (clone.hideFlags & HideFlags.HideAndDontSave) != HideFlags.HideAndDontSave) return;
                CopyAppearance(source.transform, clone.transform, GetMap());
            }
            catch (Exception ex) { Warn(ex); }
        }

        internal static void CopyAppearance(Transform source, Transform clone,
            IReadOnlyDictionary<Renderer, Renderer> map)
        {
            if (source == null || clone == null || source == clone) return;
            var originals = source.GetComponents<Renderer>();
            var copies = clone.GetComponents<Renderer>();
            if (originals.Length == copies.Length)
            {
                for (int i = 0; i < originals.Length; i++)
                {
                    if (originals[i].GetType() != copies[i].GetType()) continue;
                    Renderer appearance = originals[i];
                    if (map != null && map.TryGetValue(originals[i], out var proxy) && proxy != null)
                        appearance = proxy;
                    // Geometry-changing previews are outside the scope of this bridge.
                    // Incompatible slot layouts must not be assigned to the original mesh.
                    var materials = appearance.sharedMaterials;
                    if (materials.Length != originals[i].sharedMaterials.Length) continue;
                    copies[i].sharedMaterials = materials;
                    var block = new MaterialPropertyBlock();
                    appearance.GetPropertyBlock(block);
                    copies[i].SetPropertyBlock(block.isEmpty ? null : block);
                    for (int slot = 0; slot < materials.Length; slot++)
                    {
                        block.Clear();
                        appearance.GetPropertyBlock(block, slot);
                        copies[i].SetPropertyBlock(block.isEmpty ? null : block, slot);
                    }
                }
            }
            // Sibling indices, rather than paths, also support duplicate sibling names.
            if (source.childCount != clone.childCount) return;
            for (int i = 0; i < source.childCount; i++)
            {
                var originalChild = source.GetChild(i);
                var copyChild = clone.GetChild(i);
                if (originalChild.name == copyChild.name) CopyAppearance(originalChild, copyChild, map);
            }
        }

        private static void Track(List<WeakReference> list, object instance)
        {
            foreach (var item in list) if (ReferenceEquals(item.Target, instance)) return;
            list.Add(new WeakReference(instance));
        }

        private static void Poll()
        {
            if (!installed || EditorApplication.timeSinceStartup < nextPoll
                || EditorApplication.isPlayingOrWillChangePlaymode) return;
            nextPoll = EditorApplication.timeSinceStartup + 0.25;
            try
            {
                var map = GetMap();
                if (Drawers.Count == 0 && Samplers.Count == 0) return;
                var appearance = AppearanceHash(map);
                var reference = LocalReferencePreview.Reference;
                if (!refreshRequested && previousReference == reference && ReferenceEquals(previousMap, map) && previousAppearance == appearance) return;
                refreshRequested = false;
                previousReference = reference;
                previousMap = map;
                previousAppearance = appearance;
                Refresh();
            }
            catch (Exception ex) { Warn(ex); }
        }

        private static int AppearanceHash(IReadOnlyDictionary<Renderer, Renderer> map)
        {
            if (map == null) return 0;
            unchecked
            {
                int hash = 17;
                var seen = new HashSet<Material>();
                foreach (var pair in map)
                {
                    if (pair.Value == null) continue;
                    var reference = LocalReferencePreview.Reference;
                    if (reference != null && (pair.Key == null || !pair.Key.transform.IsChildOf(reference.transform))) continue;
                    hash = hash * 31 + pair.Value.GetInstanceID();
                    foreach (var material in pair.Value.sharedMaterials)
                    {
                        if (material == null || !seen.Add(material)) continue;
                        hash = hash * 31 + material.GetInstanceID();
                        hash = hash * 31 + (int)material.ComputeCRC();
                        foreach (var property in material.GetTexturePropertyNameIDs())
                        {
                            var texture = material.GetTexture(property);
                            if (texture == null) continue;
                            hash = hash * 31 + texture.GetInstanceID();
                            hash = hash * 31 + (int)texture.updateCount;
                        }
                    }
                }
                return hash;
            }
        }

        internal static void RequestRealtimeRefresh() => refreshRequested = true;

        [MenuItem(EnabledMenu)]
        private static void Toggle()
        {
            EditorPrefs.SetBool(Id + ".enabled", !Enabled);
            Menu.SetChecked(EnabledMenu, Enabled);
            Refresh();
        }

        [MenuItem(MenuRoot + "プレビューを再生成")]
        internal static void Refresh()
        {
            if (!installed || EditorApplication.isPlayingOrWillChangePlaymode) return;
            try
            {
                Visit(Drawers, owner => AccessTools.Method(owner.GetType(), "RequestUpdateAll")?.Invoke(owner, null));
                Visit(Samplers, BeforeSample);
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            }
            catch (Exception ex) { Warn(ex); }
        }

        private static void Visit(List<WeakReference> list, Action<object> action)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var owner = list[i].Target;
                if (owner == null) list.RemoveAt(i);
                else action(owner);
            }
        }

        private static void Warn(Exception ex)
        {
            if (warned) return;
            warned = true;
            Debug.LogWarning("[FaceEmo Preview Bridge] プレビュー連携を適用できませんでした。 " + ex.Message);
        }
    }
}
