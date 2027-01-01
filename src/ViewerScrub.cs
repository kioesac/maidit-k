// SPDX-License-Identifier: GPL-3.0-or-later
// Draws the chart at any time without playing it, for scrolling in the editor (request control 6).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

public static class ViewerScrub
{
    private const int Control = 6, Progress = 7, Pause = 3, Start = 0, OpStart = 2, Record = 5;
    // Seconds in which the picture glides to a new position, and the longest way it glides.
    private const float GlideTime = 0.1f, GlideWay = 3;

    // The fields of an editor request that matter here, with the names the editor sends.
    public sealed class Request
    {
        public int control = -1;
        public string jsonPath;
        public float startTime;
        public float noteSpeed;
        public float touchSpeed;
        public bool smoothSlideAnime;
        public EditorComboIndicator comboStatusType;
        public float backgroundCover;
        public float backgroundCoverOutside;
        public bool videoFillsWindow;
        public bool greenOutside;
        public bool videoOnlyWhenRecording;
        public bool showSensors;
        public bool lightSensors = true;
        public bool avoidMines;
        public bool smallFirework;
        public float exportEnd;
        public int exportHeight;
        public int exportRate = 60;
    }

    private sealed class Point
    {
        public string Json;
        public float Time;
        public float HSpeed;
        public float End;
        public bool HasTap;
        public bool HasLong;
        public bool HasTouch;
    }

    private static string Handled;
    private static Request Wanted;
    private static bool Active;
    private static float Shown;
    private static float Left;
    private static string Loaded;
    private static string Header;
    private static readonly List<Point> Points = new List<Point>();

    // The thread that receives requests waited for the next picture in an empty loop, which kept one processor core busy.
    public static void Wait() { System.Threading.Thread.Sleep(1); }

    // Called every frame. True means that nothing is left to do for the app's own handler.
    public static bool Handle(ref string waiting)
    {
        // Another thread fills this at any moment and answers as soon as it is empty again. Look once, and only empty what was used.
        string request = System.Threading.Volatile.Read(ref waiting);
        if (request == "")
        {
            bool glides = Active && Left > 0;
            ViewerIdle.Update(glides);
            if (glides) Draw();
            return true;
        }
        Handled = request;
        Request wanted = JsonConvert.DeserializeObject<Request>(request);
        if (wanted.control == Progress)
        {
            // The answer to every request says how far an export is.
            waiting = "";
            return true;
        }
        ViewerIdle.Requested(wanted.control);
        ViewerBackground.SkipVideo(wanted.videoOnlyWhenRecording && (wanted.control == Start || wanted.control == Control));
        if (wanted.control == Control)
        {
            // The scene is not there yet while the viewer starts, so let the request wait.
            if (GameObject.Find("AudioTimeProvider") == null) return true;
            bool near = Active && wanted.jsonPath == Wanted.jsonPath && wanted.startTime != Shown && Mathf.Abs(wanted.startTime - Shown) <= GlideWay;
            Left = near ? GlideTime : 0;
            Wanted = wanted;
            // Answer first, then draw.
            waiting = "";
            Draw();
            return true;
        }
        if (Active && wanted.control != Pause)
        {
            // Stop reloads the scene anyway; a play without it must not find the scrubbed notes.
            Active = false;
            Clear(Find<JsonDataLoader>("DataLoader"));
            ViewerBackground.EndScrub();
        }
        if (wanted.control == Record) ViewerExport.Set(wanted.startTime, wanted.exportEnd, wanted.exportHeight, wanted.exportRate);
        if (wanted.control == Start || wanted.control == OpStart || wanted.control == Record) Prepare(wanted);
        return false;
    }

    // The app's handler answers a play before it loads the notes. A stop that arrives meanwhile has to stay.
    public static void Answer(ref string waiting) { System.Threading.Interlocked.CompareExchange(ref waiting, "", Handled); }

    private static void Draw()
    {
        AudioTimeProvider clock = Find<AudioTimeProvider>("AudioTimeProvider");
        // Never spoil a video export.
        if (clock.isStart && clock.isRecord) return;
        // Every frame goes its share of the way that is left, so the last one is exactly at the wanted position.
        Shown = Left > Time.unscaledDeltaTime ? Mathf.Lerp(Shown, Wanted.startTime, Time.unscaledDeltaTime / Left) : Wanted.startTime;
        Left -= Time.unscaledDeltaTime;
        Prepare(Wanted);
        if (!Active) EndPlay();
        JsonDataLoader loader = Find<JsonDataLoader>("DataLoader");
        ObjectCounter counter = Find<ObjectCounter>("ObjectCounter");
        loader.noteSpeed = (float)(107.25 / (71.4184491 * Mathf.Pow(Wanted.noteSpeed + 0.9975f, -0.985558604f)));
        loader.touchSpeed = Wanted.touchSpeed;
        loader.smoothSlideAnime = Wanted.smoothSlideAnime;
        counter.ComboSetActive(Wanted.comboStatusType);
        clock.isStart = false;
        clock.AudioTime = Shown;
        Clear(loader);
        string[] visible = Points.Where(p => clock.AudioTime <= p.End && clock.AudioTime >= Appears(p, loader)).Select(p => p.Json).ToArray();
        if (visible.Length > 0) loader.LoadJson(Header + string.Join(",", visible) + "]}", float.MinValue);
        Settle(loader.notes.transform, clock);
        ViewerAutoplay.CountAt(counter, clock.AudioTime);
        ViewerBackground.Scrub(Path.GetDirectoryName(Wanted.jsonPath), Wanted.startTime, Wanted.backgroundCover, Wanted.backgroundCoverOutside, Wanted.videoFillsWindow, !Active);
        Active = true;
    }

    private static T Find<T>(string name)
    {
        return GameObject.Find(name).GetComponent<T>();
    }

    private static void Prepare(Request request)
    {
        Load(request.jsonPath);
        ViewerAutoplay.Avoids = request.avoidMines;
        ViewerSensors.Show(request.showSensors, request.lightSensors);
        ViewerBackground.SetGreen(request.greenOutside);
        ViewerFirework.Prepare(request.smallFirework);
    }

    // The editor only rewrites the file when the chart changed.
    public static void Load(string path)
    {
        FileInfo file = new FileInfo(path);
        string version = path + "|" + file.LastWriteTimeUtc.Ticks + "|" + file.Length;
        if (Loaded == version) return;
        JObject chart = JObject.Parse(File.ReadAllText(path));
        Loaded = null;
        Points.Clear();
        ViewerFirework.Clear();
        ViewerAutoplay.Read(chart);
        foreach (JToken timing in chart["timingList"])
        {
            if (!timing["noteList"].HasValues) continue;
            Point point = new Point { Json = timing.ToString(Formatting.None), Time = (float)timing["time"], HSpeed = (float)timing["HSpeed"] };
            foreach (JToken note in timing["noteList"])
            {
                int type = (int)note["noteType"];
                bool onTouch = (string)note["touchArea"] != " ";
                float length = type == 2 || type == 4 ? (float)note["holdTime"] : 0;
                // The same order as SimaiNoteType: tap, slide, hold, touch, touch hold.
                point.HasTap |= type == 0;
                point.HasLong |= type == 1 || type == 2;
                point.HasTouch |= type > 2;
                if (type != 1 || !(bool)note["isSlideNoHead"])
                {
                    string place = MajdataSlidePath.PlaceText((char)note["touchArea"], (int)note["startPosition"]);
                    MajdataAutoplay.Mine mine = !(bool)note["isMine"] ? null : ViewerAutoplay.Plan.Find(point.Time, MajdataSlidePath.SensorOf(place), length);
                    bool touch = type == 3 || type == 1 && onTouch;
                    point.HasTouch |= touch;
                    AddHit(point, timing, point.Time + length + (touch ? 0.05f : 0), mine == null && (bool)note["isBreak"] ? ViewerAutoplay.Break
                        : touch ? ViewerAutoplay.Touch : type == 2 || type == 4 ? ViewerAutoplay.Hold : ViewerAutoplay.Tap, mine);
                    if (type > 2 && (bool)note["isHanabi"])
                        ViewerFirework.Add(point.Time + length + (touch ? 0.05f : 0), MajdataSlidePath.Position(place), (bool)note["isMine"] && (mine == null || !mine.GoesOff));
                }
                if (type != 1) continue;
                MajdataAutoplay.Mine slide = !(bool)note["isSlideMine"] ? null : ViewerAutoplay.Plan.FindPath((double)note["slideStartTime"], (string)note["noteContent"]);
                AddHit(point, timing, (float)note["slideStartTime"] + (float)note["slideTime"], slide == null && (bool)note["isSlideBreak"] ? ViewerAutoplay.Break : ViewerAutoplay.Slide, slide);
            }
            // Room for rounding; Settle drops what has ended.
            point.End += 0.01f;
            Points.Add(point);
        }
        chart.Remove("timingList");
        chart["timingList"] = new JArray();
        Header = chart.ToString(Formatting.None);
        Header = Header.Substring(0, Header.Length - 2);
        Loaded = version;
    }

    // The start of the first notes that are not over at this time, a little early because the viewer compares it with exact times.
    public static float FirstRunning(float time)
    {
        return Points.Where(p => p.End >= time).Select(p => p.Time).Concat(new[] { time }).Min() - 0.001f;
    }

    private static void AddHit(Point point, JToken timing, float time, int kind, MajdataAutoplay.Mine mine)
    {
        ViewerAutoplay.Add((double)timing["time"], time, kind, mine);
        point.End = Mathf.Max(point.End, time);
    }

    // When the first note of this point shows up, from the formulas in the notes' own Update.
    private static float Appears(Point point, JsonDataLoader loader)
    {
        float speed = loader.noteSpeed * point.HSpeed, touchSpeed = loader.touchSpeed * point.HSpeed, first = float.MaxValue;
        if (point.HasTap || point.HasLong)
            // Backward taps come from outside the circle.
            first = speed < 0 && !point.HasLong ? point.Time + 8 / speed : TapAppears(point.Time, speed);
        // Backward touches never show.
        if (point.HasTouch && touchSpeed >= 0) first = Mathf.Min(first, point.Time - TouchDuration(touchSpeed));
        return first;
    }

    // Backward slides and the glow of backward holds are visible all the time, as are notes that stand still.
    public static float TapAppears(float time, float speed) { return speed > 0 ? time - 6.1f / speed : float.MinValue; }

    public static float TouchDuration(float speed)
    {
        return 3.209385682f * Mathf.Pow(speed, -0.9549621752f);
    }

    // Removes what a play left on the screen, apart from its notes.
    private static void EndPlay()
    {
        foreach (string name in new[] { "CanvasSongDetail", "CanvasAllPerfect" })
        {
            GameObject canvas = GameObject.Find(name);
            if (canvas != null) canvas.SetActive(false);
        }
        foreach (Animator animator in GameObject.Find("NoteEffects").GetComponentsInChildren<Animator>()) animator.Rebind();
    }

    private static void Clear(JsonDataLoader loader)
    {
        Transform notes = loader.notes.transform;
        for (int i = notes.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(notes.GetChild(i).gameObject);
        Find<MultTouchHandler>("MultTouchHandler").clearSlots();
        // Every picture starts with the same layers, so they never run out.
        SetPrivate(loader, "noteSortOrder", 0);
        SetPrivate(loader, "slideLayer", -10000);
        Find<Text>("ErrText").text = "";
        ObjectCounter counter = Find<ObjectCounter>("ObjectCounter");
        counter.tapSum = counter.holdSum = counter.slideSum = counter.touchSum = counter.breakSum = 0;
        counter.tapCount = counter.holdCount = counter.slideCount = counter.touchCount = counter.breakCount = 0;
    }

    private static void SetPrivate(object target, string name, object value)
    {
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
    }

    private static void Run(MonoBehaviour target, string name)
    {
        target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
    }

    // For what a note keeps from an earlier frame.
    private static void UpdateAt(float time, NoteDrop note, AudioTimeProvider clock)
    {
        float now = clock.AudioTime;
        clock.AudioTime = time;
        Run(note, "Update");
        clock.AudioTime = now;
    }

    private static void Remove(MonoBehaviour note)
    {
        UnityEngine.Object.DestroyImmediate(note.gameObject);
    }

    // Runs each note's own Start and Update once, right now. Unity would first run them in the next frame, which
    // leaves one empty frame, and every frame after that. So the notes are disabled and Unity never runs them.
    private static void Settle(Transform notes, AudioTimeProvider clock)
    {
        float time = clock.AudioTime;
        NoteDrop[] drops = notes.GetComponentsInChildren<NoteDrop>(true);
        NoteDrop[] paths = drops.Where(d => d is SlideDrop || d is WifiDrop).ToArray();
        // Ended notes would play their hit effect.
        foreach (NoteDrop path in paths)
        {
            if (time - path.time <= ((NoteLongDrop)path).LastFor || MajdataMineRuntime.Stays(path, time)) continue;
            SlideDrop slide = path as SlideDrop;
            if (slide != null) UnityEngine.Object.DestroyImmediate(slide.star_slide);
            Remove(path);
        }
        List<NoteDrop> others = new List<NoteDrop>();
        foreach (NoteDrop drop in drops.Except(paths))
        {
            drop.enabled = false;
            StarDrop star = drop as StarDrop;
            NoteLongDrop hold = drop as NoteLongDrop;
            if (time - drop.time <= (hold != null ? hold.LastFor : drop is TouchDrop ? 0.05f : 0)) others.Add(drop);
            else
            {
                // The star has started its slide by now. Unity null: the path may have ended above.
                if (star != null && star.slide != null) star.slide.SetActive(true);
                Remove(drop);
            }
        }
        // Touches in one place get their borders in the order in which they appeared.
        foreach (NoteDrop drop in others.OrderBy(d => d is TouchDrop ? d.time - TouchDuration(((TouchDrop)d).speed) : 0))
        {
            Run(drop, "Start");
            HoldDrop hold = drop as HoldDrop;
            // A backward hold shrinks into the middle and keeps its end and guide from the way there.
            if (hold != null && hold.speed < 0)
                foreach (float distance in new[] { 4.8f, 1, -1.27f })
                    if (time > hold.time + (distance - 4.8f) / hold.speed) UpdateAt(hold.time + (distance - 4.8f) / hold.speed, hold, clock);
            Run(drop, "Update");
            StarDrop star = drop as StarDrop;
            TapDrop tap = drop as TapDrop;
            if (star != null && star.rotateSpeed > 0) Spin(star, star.speed, time, -180f / star.rotateSpeed);
            if (tap != null && tap.isFakeStarRotate) Spin(tap, tap.speed, time, 400);
        }
        foreach (NoteDrop path in paths)
        {
            // Unity null: some were removed above.
            if (path == null || !path.gameObject.activeSelf) continue;
            path.enabled = false;
            Run(path, "Start");
            SlideDrop slide = path as SlideDrop;
            float now = time;
            if (slide != null)
            {
                // On its last arrow a slide keeps what the frame before has drawn, so draw that first. At its very
                // end even the star stays behind, so stop just before.
                float arrow = slide.LastFor / slide.transform.childCount, end = slide.time + slide.LastFor;
                if (time > end - 1.001f * arrow) UpdateAt(end - 1.001f * arrow, slide, clock);
                now = Mathf.Min(time, end - 0.01f * arrow);
            }
            UpdateAt(now, path, clock);
            if (slide != null && time > slide.time + slide.LastFor) UnityEngine.Object.DestroyImmediate(slide.star_slide);
        }
        foreach (EachLineDrop line in notes.GetComponentsInChildren<EachLineDrop>())
        {
            line.enabled = false;
            if (time > line.time)
            {
                Remove(line);
                continue;
            }
            Run(line, "Start");
            Run(line, "Update");
        }
    }

    // Stars turn from the moment they appear.
    private static void Spin(NoteDrop star, float speed, float time, float degrees)
    {
        float since = speed > 0 ? time - star.time + 6.075f / speed : Mathf.Max(time, 0);
        star.transform.rotation = Quaternion.Euler(0, 0, degrees * since % 360);
    }
}
