using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DarkTonic.MasterAudio;
using UnityEngine;
using UnityEngine.Networking;

namespace CoreLibrary
{
    /// <summary>
    /// Replaces AudioClip references inside MasterAudio Sound Group Variations after
    /// MasterAudio has finished its own Awake. Register replacements before that
    /// (e.g. in your own Plugin.Awake); they are all applied in one pass.
    ///
    /// Usage:
    ///   // Supply an AudioClip directly:
    ///   AudioSwapper.Replace("herb_pickup", myAudioClip);
    ///
    ///   // Load a .ogg or .wav from disk (async; supply your Plugin as coroutine host):
    ///   AudioSwapper.ReplaceFromFile(this, "herb_pickup", Path.Combine(dir, "myhit.ogg"));
    /// </summary>
    public static class AudioSwapper
    {
        // Key = MasterAudio Sound Group name (case-insensitive). Value = clip factory.
        private static readonly Dictionary<string, Func<AudioClip>> _pending =
            new Dictionary<string, Func<AudioClip>>(StringComparer.OrdinalIgnoreCase);

        // Cached reflection field for SoundGroupVariation.audioClip (may be private)
        private static FieldInfo _audioClipField;

        // ── Public API ──────────────────────────────────────────────────────

        /// <summary>
        /// Replace all variations in Sound Group <paramref name="groupName"/>
        /// with <paramref name="clip"/> after MasterAudio initialises.
        /// </summary>
        public static void Replace(string groupName, AudioClip clip)
        {
            if (string.IsNullOrEmpty(groupName)) throw new ArgumentNullException(nameof(groupName));
            if (clip == null)                    throw new ArgumentNullException(nameof(clip));

            _pending[groupName] = () => clip;
            Plugin.Logger.LogInfo($"[AudioSwapper] Registered replacement for sound group '{groupName}'.");
        }

        /// <summary>
        /// Load an audio file from an absolute path and replace all variations in
        /// Sound Group <paramref name="groupName"/>. Supported formats: .ogg, .wav.
        ///
        /// Loading is asynchronous via UnityWebRequest. If MasterAudio is already
        /// initialised when the load finishes, the swap is applied immediately;
        /// otherwise it is queued for the next MasterAudio.Awake postfix.
        /// </summary>
        /// <param name="host">
        /// A MonoBehaviour to host the coroutine. Use your Plugin instance — it is
        /// DontDestroyOnLoad and always alive.
        /// </param>
        public static void ReplaceFromFile(MonoBehaviour host, string groupName, string filePath)
        {
            if (host == null)                    throw new ArgumentNullException(nameof(host));
            if (string.IsNullOrEmpty(groupName)) throw new ArgumentNullException(nameof(groupName));
            if (string.IsNullOrEmpty(filePath))  throw new ArgumentNullException(nameof(filePath));

            host.StartCoroutine(LoadAndReplace(groupName, filePath));
        }

        // ── Called by GamePatches.MasterAudioAwakePatch ─────────────────────

        internal static void ApplyAll()
        {
            if (_pending.Count == 0) return;

            int applied = 0;
            foreach (var kvp in _pending)
            {
                try
                {
                    var clip = kvp.Value();
                    if (clip == null)
                    {
                        Plugin.Logger.LogWarning($"[AudioSwapper] Clip factory returned null for '{kvp.Key}' — skipping.");
                        continue;
                    }

                    if (ApplyToGroup(kvp.Key, clip))
                        applied++;
                }
                catch (Exception ex)
                {
                    Plugin.Logger.LogError($"[AudioSwapper] Error applying '{kvp.Key}': {ex.Message}");
                }
            }

            Plugin.Logger.LogInfo($"[AudioSwapper] Applied {applied}/{_pending.Count} audio replacement(s).");
        }

        // ── Helpers ─────────────────────────────────────────────────────────

        /// <summary>
        /// Applies a clip to every SoundGroupVariation in the named Sound Group.
        ///
        /// Access chain:
        ///   MasterAudio.FindGroupTransform(name) → Transform (Sound Group GO)
        ///   → GetComponent&lt;MasterAudioGroup&gt;()
        ///   → .groupVariations (List&lt;SoundGroupVariation&gt;)
        ///   → each variation: .VarAudio.clip (live AudioSource) +
        ///                     .audioClip backing field (via reflection)
        /// </summary>
        internal static bool ApplyToGroup(string groupName, AudioClip clip)
        {
            var groupTransform = MasterAudio.FindGroupTransform(groupName);
            if (groupTransform == null)
            {
                Plugin.Logger.LogWarning($"[AudioSwapper] Sound Group '{groupName}' not found.");
                return false;
            }

            var group = groupTransform.GetComponent<MasterAudioGroup>();
            if (group == null)
            {
                Plugin.Logger.LogWarning($"[AudioSwapper] MasterAudioGroup component missing on '{groupName}'.");
                return false;
            }

            int count = 0;
            foreach (var variation in group.groupVariations)
            {
                if (variation == null) continue;

                // Primary path: live AudioSource used by MasterAudio at play time.
                if (variation.VarAudio != null)
                    variation.VarAudio.clip = clip;

                // Secondary path: backing field read during variation initialisation
                // and by some MasterAudio internal paths before VarAudio is set up.
                SetAudioClipField(variation, clip);

                count++;
            }

            Plugin.Logger.LogInfo($"[AudioSwapper] Replaced {count} variation(s) in '{groupName}'.");
            return count > 0;
        }

        private static void SetAudioClipField(SoundGroupVariation variation, AudioClip clip)
        {
            try
            {
                if (_audioClipField == null)
                {
                    _audioClipField = FindField(typeof(SoundGroupVariation), "audioClip");
                    if (_audioClipField == null)
                    {
                        // Field not found (MasterAudio version difference) — VarAudio.clip is enough.
                        return;
                    }
                }

                _audioClipField.SetValue(variation, clip);
            }
            catch { /* non-fatal */ }
        }

        private static IEnumerator LoadAndReplace(string groupName, string filePath)
        {
            var audioType = filePath.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase)
                ? AudioType.OGGVORBIS
                : AudioType.WAV;

            var uri = "file:///" + filePath.Replace('\\', '/');

            using var req = UnityWebRequestMultimedia.GetAudioClip(uri, audioType);
            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                Plugin.Logger.LogError($"[AudioSwapper] Failed to load '{filePath}': {req.error}");
                yield break;
            }

            var clip = DownloadHandlerAudioClip.GetContent(req);
            clip.name = Path.GetFileNameWithoutExtension(filePath);

            // If MasterAudio is already running, apply immediately.
            // Otherwise queue for the next MasterAudio.Awake postfix.
            if (MasterAudio.SafeInstance != null)
            {
                ApplyToGroup(groupName, clip);
            }
            else
            {
                _pending[groupName] = () => clip;
                Plugin.Logger.LogInfo($"[AudioSwapper] Clip loaded for '{groupName}'; queued for MasterAudio.Awake.");
            }
        }

        private static FieldInfo FindField(Type type, string name)
        {
            const BindingFlags flags =
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            while (type != null && type != typeof(object))
            {
                var fi = type.GetField(name, flags);
                if (fi != null) return fi;
                type = type.BaseType;
            }
            return null;
        }
    }
}
