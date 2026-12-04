using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Sokol.Effekseer;

namespace Sokol.Effects
{
    /// <summary>A sound an effect plays (plan M12), handed to <see cref="EffekseerSystem.SoundPlayer"/>.</summary>
    public struct EffekseerSoundPlay
    {
        /// <summary>The sound file: the effect's folder and the path the effect names (as the effect's other files).</summary>
        public string Key;
        /// <summary>0..1.</summary>
        public float Volume;
        /// <summary>-1 left .. 1 right.</summary>
        public float Pan;
        /// <summary>The speed it plays at: 1 as recorded, 2 an octave higher.</summary>
        public float Pitch;
        /// <summary>A sound in space: at <see cref="Position"/>, heard out to <see cref="Distance"/>.</summary>
        public bool Is3D;
        public Vector3 Position;
        public float Distance;
    }

    public static unsafe partial class EffekseerSystem
    {
        /// <summary>
        /// Plays the sounds effects make (plan M12): called after <see cref="Update"/> with each one started that frame. Null: effects
        /// are silent. The sound's file is the host's to load (Framework games: their audio, by its key under Assets).
        /// </summary>
        public static Action<EffekseerSoundPlay>? SoundPlayer;
        /// <summary>How many sounds effects have played (handed to <see cref="SoundPlayer"/> or not).</summary>
        public static int SoundsPlayed { get; private set; }

        /// <summary>A sound's place in an effect (as the effect names it) to its key: filled as effects are read.</summary>
        internal static readonly Dictionary<string, string> SoundKeys = new(StringComparer.OrdinalIgnoreCase);
        static readonly List<string> s_sounds = new();
        static readonly EffekseerSoundPlay[] s_played = new EffekseerSoundPlay[32];
        static int s_playedCount;

        static void RegisterSound()
        {
            EffekseerSetSoundLoaderEvent((IntPtr)(delegate* unmanaged[Cdecl]<char*, nuint>)&LoadSound,
                                         (IntPtr)(delegate* unmanaged[Cdecl]<nuint, void>)&UnloadSound,
                                         (IntPtr)(delegate* unmanaged[Cdecl]<char*, int>)&IdFromPath);
            EffekseerSetSoundPlayerEvent((IntPtr)(delegate* unmanaged[Cdecl]<void*, nuint, float, float, float, byte, float, float, float, float, void>)&PlaySound,
                                         (IntPtr)(delegate* unmanaged[Cdecl]<void*, void>)&StopSoundTag,
                                         (IntPtr)(delegate* unmanaged[Cdecl]<void*, byte, void>)&PauseSoundTag,
                                         (IntPtr)(delegate* unmanaged[Cdecl]<void*, byte>)&CheckSoundTag,
                                         (IntPtr)(delegate* unmanaged[Cdecl]<void>)&StopAllSounds);
        }

        /// <summary>The sounds played since the last call, to <see cref="SoundPlayer"/> (outside Effekseer's callbacks).</summary>
        static void FlushSounds()
        {
            int n = s_playedCount;
            s_playedCount = 0;
            SoundsPlayed += n;
            var player = SoundPlayer;
            if (player == null) return;
            for (int i = 0; i < n; i++) player(s_played[i]);
        }

        // handle = index + 1 into s_sounds (the keys); 0: none
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static nuint LoadSound(char* path)
        {
            string p = Normalize(new string(path));
            if (Discovering != null) { Discovering.Add((p, EffekseerResourceKind.Sound)); return 0; }
            string key = SoundKeys.TryGetValue(p, out var k) ? k : p;
            int i = s_sounds.IndexOf(key);
            if (i < 0) { s_sounds.Add(key); i = s_sounds.Count - 1; }
            return (nuint)(i + 1);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void UnloadSound(nuint handle) { }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void PlaySound(void* tag, nuint data, float volume, float pan, float pitch, byte mode3D, float x, float y, float z, float distance)
        {
            int i = (int)data - 1;
            if (i < 0 || i >= s_sounds.Count || s_playedCount == s_played.Length) return;
            // Effekseer's pitch is in octaves
            s_played[s_playedCount++] = new EffekseerSoundPlay
            {
                Key = s_sounds[i], Volume = volume, Pan = pan, Pitch = MathF.Pow(2f, pitch),
                Is3D = mode3D != 0, Position = new Vector3(x, y, z), Distance = distance,
            };
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void StopSoundTag(void* tag) { }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void PauseSoundTag(void* tag, byte pause) { }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static byte CheckSoundTag(void* tag) => 0;

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void StopAllSounds() { }
    }
}
