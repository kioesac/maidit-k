// SPDX-License-Identifier: GPL-3.0-or-later
// Mixes the music and the hit sounds of an exported video. Majdata added every sample of 16 tracks to a list, byte by byte.
using System;
using System.Collections;
using System.IO;
using System.Runtime.InteropServices;

public static class MajdataExportSound
{
    // One hit sound in its track. It replaces what is left of the sound before it.
    public static void Place(short[] track, int at, short[] sound)
    {
        if (at < track.Length) Array.Copy(sound, 0, track, at, Math.Min(sound.Length, track.Length - at));
    }

    // The tracks have Majdata's sound types as keys. The sums have to stay in this order to give the same file.
    public static void Write(byte[] header, short[] lead, short[] start, short[] music, long count, IDictionary tracks,
        float musicVolume, float answer, float judge, float judgeEx, float hanabi, float touch, float slide, float breaks, float breakSlide, string folder)
    {
        Array.Copy(start, lead, Math.Min(start.Length, lead.Length));
        float[] mix = new float[count];
        for (int i = 0; i < mix.Length; i++) mix[i] = music[i] * musicVolume;
        foreach (DictionaryEntry track in tracks)
        {
            float volume, part = 1;
            switch (track.Key.ToString())
            {
                case "Answer": volume = answer; break;
                case "Judge": volume = judge; break;
                case "JudgeBreak": volume = breaks; break;
                case "JudgeEX": volume = judgeEx; break;
                case "Break": volume = breaks; part = 0.75f; break;
                case "BreakSlide": case "JudgeBreakSlide": volume = breakSlide; break;
                case "Hanabi": case "TouchHold": volume = hanabi; break;
                case "Slide": case "BreakSlideStart": volume = slide; break;
                case "Touch": volume = touch; break;
                case "AllPerfect": case "FullComboFanfare": case "Clock": volume = musicVolume; break;
                default: throw new InvalidOperationException("Unknown sound: " + track.Key);
            }
            short[] sound = (short[])track.Value;
            for (int i = 0; i < mix.Length; i++) if (sound[i] != 0) mix[i] += sound[i] * volume * part;
        }
        short[] samples = new short[mix.Length];
        for (int i = 0; i < mix.Length; i++) samples[i] = (short)Math.Clamp((int)mix[i], short.MinValue, short.MaxValue);
        using (FileStream file = File.Create(folder + "/out.wav"))
        {
            file.Write(header);
            file.Write(MemoryMarshal.AsBytes<short>(lead));
            file.Write(MemoryMarshal.AsBytes<short>(samples));
        }
    }
}
