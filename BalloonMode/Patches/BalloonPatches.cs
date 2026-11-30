using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Networking;

namespace BalloonMode
{
    // Same partial class as BalloonMode.cs; only game hooks live here.
    public partial class BalloonMode
    {
        [HarmonyPatch(typeof(AudioTimeSyncController), "StartSong")]
        private static class PreloadSoundsPatch
        {
            private static void Postfix(AudioTimeSyncController __instance)
            {
                if (!IsEnabled) return;
                try { EnsureInstance(__instance.gameObject.scene, __instance); }
                catch (Exception ex) { Plugin.Log.Warn($"[BalloonMode] Sound preload failed: {ex}"); }
            }
        }

        private static void ScaleNormalHitAudio(AudioSource source, NoteController note)
        {
            if (IsEnabled && source != null && note != null && note.noteData.colorType != ColorType.None)
                source.volume *= Mathf.Clamp01(NormalHitSoundVolume);
        }

        [HarmonyPatch(typeof(NoteCutSoundEffect), "Init")]
        private static class NormalHitInitVolumePatch
        {
            private static void Postfix(AudioSource ____audioSource, NoteController noteController) =>
                ScaleNormalHitAudio(____audioSource, noteController);
        }

        [HarmonyPatch(typeof(NoteCutSoundEffect), "NoteWasCut")]
        private static class NormalHitCutVolumePatch
        {
            private static void Postfix(AudioSource ____audioSource, NoteController ____noteController, NoteController noteController)
            {
                // The original early-returns when called for another pooled note.
                if (____noteController == noteController) ScaleNormalHitAudio(____audioSource, noteController);
            }
        }

        [HarmonyPatch(typeof(NoteCutSoundEffect), "OnLateUpdate")]
        private static class NormalHitUpdateVolumePatch
        {
            private static void Postfix(NoteCutSoundEffect __instance, AudioSource ____audioSource,
                NoteController ____noteController, bool ____noteWasCut, bool ____goodCut, bool ____noteStartedDissolving)
            {
                // Scale only when the original writes a fresh volume. The dissolve
                // path fades its existing volume; bad cuts retain their cut-time
                // volume. Multiplying those every frame would compound the gain.
                if (__instance.enabled && ((!____noteWasCut && !____noteStartedDissolving) || (____noteWasCut && ____goodCut)))
                    ScaleNormalHitAudio(____audioSource, ____noteController);
            }
        }

        [HarmonyPatch]
        private static class ContactPatch
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(GameNoteController), "HandleCut");
                yield return AccessTools.Method(typeof(BurstSliderGameNoteController), "HandleCut");
            }

            private struct ContactState
            {
                internal NoteController Note;
                internal Vector3 Point;
            }

            private static void Prefix(NoteController __instance, Vector3 cutPoint, out ContactState __state)
            {
                __state = new ContactState { Note = _contactNote, Point = _contactPoint };
                _contactNote = __instance;
                _contactPoint = cutPoint;
            }

            private static Exception Finalizer(Exception __exception, ContactState __state)
            {
                _contactNote = __state.Note;
                _contactPoint = __state.Point;
                return __exception;
            }
        }

        // Capture BEFORE dispatch: subscribers can hide/despawn the pooled note.
        // This also runs independently of the game's optional cut-effects spawner.
        [HarmonyPatch(typeof(NoteController), "SendNoteWasCutEvent")]
        private static class CutEffectPatch
        {
            private static void Prefix(NoteController __instance, in NoteCutInfo __0, out bool __state)
            {
                __state = _suppressDebris;
                _suppressDebris = false;
                try
                {
                    if (_cutLogCount++ < 3)
                        Plugin.Log.Info($"[BalloonMode] Accepted cut: type={__instance.GetType().Name}, EnablePlugin={Config.Instance?.EnablePlugin}, active={__instance.gameObject.activeInHierarchy}");
                    _suppressDebris = TrySpawn(__instance, __0);
                }
                catch (Exception ex)
                {
                    // Cosmetic failures must never prevent scoring or pool cleanup.
                    if (!_loggedHookFailure)
                    {
                        Plugin.Log.Warn($"[BalloonMode] Hit hook failed; keeping normal cut behavior. {ex}");
                        _loggedHookFailure = true;
                    }
                }
            }

            private static Exception Finalizer(Exception __exception, bool __state)
            {
                _suppressDebris = __state;
                return __exception;
            }
        }

        [HarmonyPatch(typeof(NoteDebrisSpawner), "SpawnDebris")]
        private static class DebrisPatch
        {
            private static bool Prefix()
            {
                if (IsEnabled && _debrisLogCount++ < 3)
                    Plugin.Log.Info($"[BalloonMode] Debris request: suppressed={_suppressDebris}");
                return !_suppressDebris;
            }
        }

        // Replace the entire visual cut effect by note identity. This is independent
        // of callback timing/thread-local state and only skips visuals when a copy
        // was actually created. HandleNoteWasCut still plays its haptics afterward.
        [HarmonyPatch(typeof(NoteCutCoreEffectsSpawner), "SpawnNoteCutEffect")]
        private static class NormalCutEffectsPatch
        {
            private static bool Prefix(NoteController noteController, NoteCutParticlesEffect ____noteCutParticlesEffect,
                ColorManager ____colorManager)
            {
                if (!IsEnabled || _instance == null || !_instance._replacedNotes.Remove(noteController.noteData))
                    return true;
                // Keep scene-owned services, never the pooled note itself. The same
                // particles can later be emitted at a balloon's floor contact.
                _instance._floorBurstParticles = ____noteCutParticlesEffect;
                _instance._colorManager = ____colorManager;
                if (++_instance._replacementCount <= 3)
                    Plugin.Log.Info("[BalloonMode] Replaced normal cut visuals (split debris and burst particles) with balloon.");
                return false;
            }
        }
    }
}