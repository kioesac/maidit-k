// SPDX-License-Identifier: GPL-3.0-or-later
// Saves work in the viewer: notes that are not due yet sleep, and the picture rests while nothing moves.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

public static class ViewerIdle
{
    private const int Start = 0, OpStart = 2, Record = 5, Scrub = 6;
    // Seconds until the picture rests, long enough for hit effects and for a video to find its place.
    private const float RestAfter = 1;
    // Notes wake up this much before they show.
    private const float Early = 0.2f;

    private static readonly int Sync = QualitySettings.vSyncCount;
    private static readonly Queue<KeyValuePair<float, GameObject>> Sleeping = new Queue<KeyValuePair<float, GameObject>>();
    private static AudioTimeProvider Clock;
    private static bool Loaded, Resting;
    private static float Moved;

    // Called for every request, before the viewer acts on it.
    public static void Requested(int control)
    {
        if (control == Scrub && Clock != null && Clock.isStart && Clock.isRecord) return;
        Wake();
        Pace(Sync, 120, 1);
        if (control != Start && control != OpStart && control != Record) return;
        Sleeping.Clear();
        Loaded = true;
    }

    // Called in every frame without a request.
    public static void Update(bool moving)
    {
        if (Clock == null)
        {
            GameObject clock = GameObject.Find("AudioTimeProvider");
            if (clock == null) return;
            Clock = clock.GetComponent<AudioTimeProvider>();
        }
        if (Loaded) Sleep();
        while (Sleeping.Count > 0 && Sleeping.Peek().Key <= Clock.AudioTime)
        {
            GameObject note = Sleeping.Dequeue().Value;
            // Unity null: scrolling removes the notes of a paused play.
            if (note != null) note.SetActive(true);
        }
        if (Clock.isStart || moving) Wake();
        else if (!Resting && Time.realtimeSinceStartup - Moved > RestAfter)
        {
            if (Glows()) { Moved = Time.realtimeSinceStartup; return; }
            Resting = true;
            // Six pictures a second, but 60 looks for a new request. Waiting for the screen would keep the processor busy.
            Pace(0, 60, 10);
        }
    }

    // Held notes and breaks go on glowing in a paused play.
    private static bool Glows()
    {
        GameObject notes = GameObject.Find("Notes");
        return notes.GetComponentInChildren<ParticleSystem>() != null || notes.GetComponentsInChildren<Animator>().Any(shine => shine.enabled);
    }

    private static void Wake()
    {
        Moved = Time.realtimeSinceStartup;
        if (!Resting) return;
        Resting = false;
        Pace(Sync, 120, 1);
    }

    private static void Pace(int sync, int rate, int interval)
    {
        QualitySettings.vSyncCount = sync;
        Application.targetFrameRate = rate;
        OnDemandRendering.renderFrameInterval = interval;
    }

    private static void Sleep()
    {
        Loaded = false;
        // An export does not have to wait for the screen.
        if (Clock.isRecord) Pace(0, -1, 1);
        List<KeyValuePair<float, GameObject>> late = new List<KeyValuePair<float, GameObject>>();
        foreach (Transform note in GameObject.Find("Notes").transform)
        {
            float shows = Shows(note) - Early;
            // Slides wait switched off for their star.
            if (note.gameObject.activeSelf && shows > Clock.AudioTime) late.Add(new KeyValuePair<float, GameObject>(shows, note.gameObject));
        }
        foreach (KeyValuePair<float, GameObject> note in late.OrderBy(n => n.Key))
        {
            note.Value.SetActive(false);
            Sleeping.Enqueue(note);
        }
    }

    // When a note shows up. Everything without a clear moment, such as a backward note, counts as visible all the time.
    private static float Shows(Transform note)
    {
        EachLineDrop line = note.GetComponent<EachLineDrop>();
        if (line != null) return ViewerScrub.TapAppears(line.time, line.speed);
        NoteDrop drop = note.GetComponent<NoteDrop>();
        TapDrop tap = drop as TapDrop;
        StarDrop star = drop as StarDrop;
        HoldDrop hold = drop as HoldDrop;
        TouchDrop touch = drop as TouchDrop;
        TouchHoldDrop touchHold = drop as TouchHoldDrop;
        if (tap != null) return ViewerScrub.TapAppears(tap.time, tap.speed);
        if (star != null) return ViewerScrub.TapAppears(star.time, star.speed);
        if (hold != null) return ViewerScrub.TapAppears(hold.time, hold.speed);
        float speed = touch != null ? touch.speed : touchHold != null ? touchHold.speed : 0;
        return speed > 0 ? drop.time - ViewerScrub.TouchDuration(speed) : float.MinValue;
    }
}
