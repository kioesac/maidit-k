// SPDX-License-Identifier: GPL-3.0-or-later
// Slides that start, bend or end on a touch area. Majdata only has ready-made arrows between buttons, so each part
// is built as one of its straight slides, which then gets its arrows moved to the right places.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

public static class ViewerTouchSlide
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    // A straight slide between buttons: its arrows, and the result text at its end as the last child.
    private const string Straight = "1-5";
    // The result text stands this far before the end, as on Majdata's straight slides.
    private const float ResultBack = 2.27f;

    private sealed class First { public Vector3 Position; }
    private static readonly ConditionalWeakTable<SlideDrop, First> Firsts = new ConditionalWeakTable<SlideDrop, First>();

    private static T Get<T>(object target, string name) { return (T)target.GetType().GetField(name, Any).GetValue(target); }

    private static void Set(object target, string name, object value) { target.GetType().GetField(name, Any).SetValue(target, value); }

    private static bool OnTouch(object note)
    {
        return Convert.ToInt32(Get<object>(note, "noteType")) == 1 && Get<char>(note, "touchArea") != ' ';
    }

    // Majdata counts the start of every slide as a tap. Returns how many of them are touches.
    private static int Starts(object notes)
    {
        return ((IEnumerable)notes).Cast<object>().Count(note => OnTouch(note) && !Get<bool>(note, "isSlideNoHead") && !Get<bool>(note, "isBreak"));
    }

    public static void FixSum(JsonDataLoader loader, object chart)
    {
        ObjectCounter counter = Get<ObjectCounter>(loader, "ObjectCounter");
        int starts = Get<IEnumerable>(chart, "timingList").Cast<object>().Sum(timing => Starts(Get<object>(timing, "noteList")));
        counter.tapSum -= starts;
        counter.touchSum += starts;
    }

    public static void FixCount(JsonDataLoader loader, object notes)
    {
        ObjectCounter counter = Get<ObjectCounter>(loader, "ObjectCounter");
        int starts = Starts(notes);
        counter.tapCount -= starts;
        counter.touchCount += starts;
    }

    // Called for every slide. True means that it is done.
    public static bool Build(JsonDataLoader loader, object timing, object note)
    {
        // Majdata draws a double star when slides start on the same number, but B1 is not button 1.
        foreach (object other in Get<IEnumerable>(timing, "noteList"))
            if (OnTouch(other) && Get<int>(other, "startPosition") <= 8)
                Set(other, "startPosition", Get<int>(other, "startPosition") + 8 * (1 + "ABCDE".IndexOf(Get<char>(other, "touchArea"))));
        string content = Get<string>(note, "noteContent");
        if (content.IndexOfAny("ABCDE".ToCharArray()) < 0) return false;
        List<MajdataSlidePath.Segment> segments = MajdataSlidePath.GetSegments(content, Get<double>(note, "slideStartTime"), Get<double>(note, "slideTime"), Get<float>(timing, "currentBpm"));
        if (segments.Count == 0) throw new Exception("触摸区星星有错误\nタッチスライドエラー\nTouch slide error: " + content);
        bool each = false;
        for (int i = segments.Count - 1; i >= 0; i--) each = BuildPart(loader, timing, note, segments[i], i, i == segments.Count - 1);
        if (MajdataSlidePath.IsArea(segments[0].From) && !Get<bool>(note, "isSlideNoHead")) BuildStart(loader, timing, note, segments[0].From, each);
        return true;
    }

    // Returns whether its star is an each star.
    private static bool BuildPart(JsonDataLoader loader, object timing, object note, MajdataSlidePath.Segment segment, int index, bool last)
    {
        object part = Activator.CreateInstance(note.GetType());
        foreach (string name in new[] { "noteType", "isBreak", "isEx", "isSlideBreak", "isMine", "isSlideMine" }) Set(part, name, Get<object>(note, name));
        bool area = MajdataSlidePath.IsArea(segment.From);
        // The star of the first part still switches its arrows on when the start is a touch, but stays hidden.
        Set(part, "isSlideNoHead", index > 0 || area || Get<bool>(note, "isSlideNoHead"));
        Set(part, "startPosition", index > 0 ? segment.Position : Get<int>(note, "startPosition"));
        Set(part, "slideStartTime", segment.Time);
        Set(part, "slideTime", segment.Duration);
        Set(part, "noteContent", segment.Touches ? Straight : segment.From + segment.Shape + segment.Via + segment.To);
        Transform notes = loader.notes.transform;
        int first = notes.childCount;
        try { loader.GetType().GetMethod("InstantiateStar", Any).Invoke(loader, new[] { timing, part, index > 0, last }); }
        catch (TargetInvocationException e) { throw e.InnerException; }
        if (segment.Touches) MoveArrows(notes.GetChild(first + 1).GetComponent<SlideDrop>(), segment);
        return notes.GetChild(first).GetComponent<StarDrop>().isEach;
    }

    private static void MoveArrows(SlideDrop slide, MajdataSlidePath.Segment segment)
    {
        List<MajdataSlidePath.Arrow> arrows = MajdataSlidePath.Arrows(segment.From, segment.Shape, segment.Via, segment.To);
        Transform path = slide.transform, result = path.GetChild(path.childCount - 1);
        while (path.childCount - 1 > arrows.Count) UnityEngine.Object.DestroyImmediate(path.GetChild(0).gameObject);
        while (path.childCount - 1 < arrows.Count) UnityEngine.Object.Instantiate(path.GetChild(0).gameObject, path);
        result.SetAsLastSibling();
        for (int i = 0; i < arrows.Count; i++)
        {
            Transform arrow = path.GetChild(i);
            arrow.localPosition = new Vector3(arrows[i].X, arrows[i].Y);
            arrow.localRotation = Quaternion.Euler(0, 0, arrows[i].Angle + 180);
        }
        Quaternion end = Quaternion.Euler(0, 0, arrows[arrows.Count - 1].Angle);
        result.localPosition = Point(segment.To) - end * Vector3.right * ResultBack;
        result.localRotation = end;
        // Straight is on button 1, which leaves the arrows where they are.
        slide.startPosition = 1;
        slide.isJustR = (end * Vector3.right).x >= 0;
        slide.areaStep = MajdataSlidePath.Steps(arrows);
        Firsts.Add(slide, new First { Position = Point(segment.From) });
    }

    private static Vector3 Point(string place)
    {
        float[] at = MajdataSlidePath.Position(place);
        return new Vector3(at[0], at[1]);
    }

    // SlideDrop always begins at a button.
    public static void AfterStart(SlideDrop slide)
    {
        First first;
        if (Firsts.TryGetValue(slide, out first)) Get<List<Vector3>>(slide, "slidePositions")[0] = first.Position;
    }

    // The start note: a touch with a fifth part, so it looks like a star.
    private static void BuildStart(JsonDataLoader loader, object timing, object note, string place, bool each)
    {
        CustomSkin skin = Get<CustomSkin>(loader, "customSkin");
        TouchDrop touch = UnityEngine.Object.Instantiate(loader.touchPrefab, loader.notes.transform).GetComponent<TouchDrop>();
        int order = Get<int>(loader, "noteSortOrder");
        touch.noteSortOrder = order;
        // The same room as a normal touch.
        Set(loader, "noteSortOrder", order - 7);
        touch.time = (float)Get<double>(timing, "time");
        touch.areaPosition = place[0];
        touch.startPosition = place == "C" ? 8 : place[1] - '0';
        touch.speed = loader.touchSpeed * Get<float>(timing, "HSpeed");
        touch.isEach = each;
        touch.fanNormalSprite = skin.Touch;
        touch.fanEachSprite = skin.Touch_Each;
        touch.pointNormalSprite = skin.TouchPoint;
        touch.pointEachSprite = skin.TouchPoint_Each;
        touch.justSprite = skin.TouchJust;
        touch.multTouchNormalSprite = skin.TouchBorder.ToArray();
        touch.multTouchEachSprite = skin.TouchBorder_Each.ToArray();
        GameObject fifth = UnityEngine.Object.Instantiate(touch.fans[0], touch.transform);
        fifth.GetComponent<SpriteRenderer>().sortingOrder = order;
        // The first part is the upper one.
        Quaternion up = touch.fans[0].transform.localRotation;
        touch.fans = touch.fans.Concat(new[] { fifth }).ToArray();
        for (int i = 0; i < 5; i++) Fan(touch, i).transform.localRotation = Quaternion.Euler(0, 0, -72 * i) * up;
        MajdataMineRuntime.Configure(touch, note);
    }

    private static GameObject Fan(TouchDrop touch, int index) { return touch.fans[index < 4 ? index : 7]; }

    public static void AfterUpdate(TouchDrop touch)
    {
        if (touch.fans.Length < 8) return;
        SpriteRenderer first = touch.fans[0].GetComponent<SpriteRenderer>(), fifth = touch.fans[7].GetComponent<SpriteRenderer>();
        // Five parts need a bit more room than four.
        float distance = touch.fans[0].transform.localPosition.magnitude + 0.114f;
        fifth.sprite = first.sprite;
        fifth.color = first.color;
        for (int i = 0; i < 5; i++) Fan(touch, i).transform.localPosition = Quaternion.Euler(0, 0, -72 * i) * Vector3.up * distance;
    }
}
