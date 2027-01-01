// SPDX-License-Identifier: GPL-3.0-or-later
// Mine note and break touch support for the supplied MajdataView build.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

public static class MajdataMineRuntime
{
    private sealed class MineState
    {
        public bool IsBreak;
        // Null for a break touch.
        public MajdataAutoplay.Mine Mine;
        public bool Completed;
    }

    private static readonly ConditionalWeakTable<NoteDrop, MineState> States =
        new ConditionalWeakTable<NoteDrop, MineState>();
    private static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>();
    private static AudioTimeProvider Clock;

    private static bool Flag(object note, string name)
    {
        FieldInfo field = note.GetType().GetField(name);
        return field != null && (bool)field.GetValue(note);
    }

    private static Sprite Skin(string name, bool hold = false)
    {
        Sprite sprite;
        if (Sprites.TryGetValue(name, out sprite)) return sprite;
        string path = Path.Combine(new DirectoryInfo(Application.dataPath).Parent.FullName, "Skin", name + ".png");
        sprite = hold
            ? SpriteLoader.LoadSpriteFromFile(path, new Vector4(0, 58, 0, 58))
            : SpriteLoader.LoadSpriteFromFile(path);
        sprite.name = name;
        Sprites[name] = sprite;
        return sprite;
    }

    private static void Register(NoteDrop drop, bool isBreak, MajdataAutoplay.Mine mine = null)
    {
        MineState state = new MineState { IsBreak = isBreak, Mine = mine };
        States.Remove(drop);
        States.Add(drop, state);
    }

    // The slide whose parts are built next.
    private static MajdataAutoplay.Mine Building;

    public static void StartPath(double start, string note) { Building = ViewerAutoplay.Plan == null ? null : ViewerAutoplay.Plan.FindPath(start, note); }

    private static MajdataAutoplay.Mine Find(NoteDrop drop)
    {
        TapDrop tap = drop as TapDrop;
        StarDrop star = drop as StarDrop;
        HoldDrop hold = drop as HoldDrop;
        TouchDrop touch = drop as TouchDrop;
        TouchHoldDrop touchHold = drop as TouchHoldDrop;
        string place = touch != null ? MajdataSlidePath.PlaceText(touch.areaPosition, touch.startPosition)
            : touchHold != null ? MajdataSlidePath.PlaceText(touchHold.areaPosition, touchHold.startPosition)
            : (tap != null ? tap.startPosition : star != null ? star.startPosition : hold.startPosition).ToString();
        return ViewerAutoplay.Plan == null ? null : ViewerAutoplay.Plan.Find(drop.time, MajdataSlidePath.SensorOf(place), hold != null ? hold.LastFor : touchHold != null ? touchHold.LastFor : 0);
    }

    // What the red text says about a note that cannot be shown. The original texts are Chinese and Japanese.
    public static string Problem(Exception error)
    {
        if (error.GetType() != typeof(Exception)) return "this note cannot be read";
        string first = error.Message.Split('\n')[0];
        switch (first)
        {
            case "-星星至少隔开一键": return "\"-\" needs at least one button between its start and its end";
            case "^星星不合法": return "\"^\" cannot end on its start button or opposite it";
            case "v星星不合法": return "\"v\" cannot end opposite its start";
            case "s星星尾部错误": case "z星星尾部错误": case "w星星尾部错误": return "\"" + first[0] + "\" must end opposite its start";
            case "V星星终点不合法": return "\"V\" cannot end on this button after this turn";
            case "V星星拐点只能隔开一键": return "\"V\" must turn two buttons away from its start";
            case "组合星星有错误":
                return error.Message.Contains("wSLIDE") ? "a slide chain is missing its length or a shape" : "a slide chain needs one length at its end, or one for each part";
        }
        return first;
    }

    // ViewerFirework shows the firework of a touch, so the note itself no longer has one.
    private static void TakeFirework(NoteDrop drop)
    {
        TouchDrop touch = drop as TouchDrop;
        TouchHoldDrop touchHold = drop as TouchHoldDrop;
        if (touch == null ? touchHold == null || !touchHold.isFirework : !touch.isFirework) return;
        MineState state;
        // Nothing happens to a mine that the player avoids.
        if (!States.TryGetValue(drop, out state) || state.IsBreak || !IsAvoided(state))
            ViewerFirework.Add(drop.time + (touch != null ? 0.05f : touchHold.LastFor), MajdataSlidePath.Position(
                touch != null ? MajdataSlidePath.PlaceText(touch.areaPosition, touch.startPosition) : MajdataSlidePath.PlaceText(touchHold.areaPosition, touchHold.startPosition)));
        if (touch != null) touch.isFirework = false;
        else touchHold.isFirework = false;
    }

    public static void Configure(NoteDrop drop, object note)
    {
        Dress(drop, note);
        TakeFirework(drop);
    }

    private static void Dress(NoteDrop drop, object note)
    {
        if (!Flag(note, "isMine"))
        {
            if (Flag(note, "isBreak")) ConfigureBreakTouch(drop);
            return;
        }
        Register(drop, false, Find(drop));
        TapDrop tap = drop as TapDrop;
        if (tap != null)
        {
            tap.normalSpr = tap.eachSpr = tap.breakSpr = Skin(Flag(note, "isForceStar") ? "star_mine" : "tap_mine");
            tap.eachLine = tap.breakLine = Skin("Mine");
            tap.isBreak = tap.isEX = tap.isEach = false;
            return;
        }
        HoldDrop hold = drop as HoldDrop;
        if (hold != null)
        {
            hold.tapSpr = hold.eachSpr = hold.breakSpr = Skin("hold_mine", true);
            hold.eachLine = hold.breakLine = Skin("Mine");
            hold.holdEachEnd = hold.holdBreakEnd = Skin("Hold_Mine_End");
            hold.isBreak = hold.isEX = false;
            // Select the guide/end sprites without the normal each-note appearance.
            hold.isEach = true;
            // A mine only lights up while it is touched, which AfterUpdate does.
            if (ViewerAutoplay.Avoids) hold.HoldShine = null;
            return;
        }
        TouchDrop touch = drop as TouchDrop;
        if (touch != null)
        {
            touch.fanNormalSprite = touch.fanEachSprite = Skin("touch_mine");
            touch.pointNormalSprite = touch.pointEachSprite = Skin("touch_point_mine");
            touch.multTouchNormalSprite = touch.multTouchEachSprite = new[] { Skin("touch_mine_border_2"), Skin("touch_mine_border_3") };
            return;
        }
        TouchHoldDrop touchHold = drop as TouchHoldDrop;
        if (touchHold != null)
        {
            for (int i = 0; i < 4; i++) touchHold.TouchHoldSprite[i] = Skin("touchhold_mine_" + i);
            touchHold.TouchHoldSprite[4] = Skin("touchhold_mine_border");
            touchHold.TouchPointSprite = touchHold.TouchPointEachSprite = Skin("touch_point_mine");
        }
    }

    // Majdata draws and plays break touches like ordinary ones, but has them as breaks in the total.
    private static void ConfigureBreakTouch(NoteDrop drop)
    {
        TouchDrop touch = drop as TouchDrop;
        if (touch != null)
        {
            Register(drop, true);
            touch.fanNormalSprite = touch.fanEachSprite = Skin("touch_break");
            touch.pointNormalSprite = touch.pointEachSprite = Skin("touch_break_point");
            touch.multTouchNormalSprite = touch.multTouchEachSprite = new[] { Skin("touch_break_border_2"), Skin("touch_break_border_3") };
        }
        TouchHoldDrop touchHold = drop as TouchHoldDrop;
        if (touchHold != null)
        {
            Register(drop, true);
            for (int i = 0; i < 4; i++) touchHold.TouchHoldSprite[i] = Skin("touchhold_break");
            touchHold.TouchHoldSprite[4] = Skin("touchhold_break_border");
            touchHold.TouchPointSprite = touchHold.TouchPointEachSprite = Skin("touch_break_point");
        }
    }

    public static void ConfigureSlide(StarDrop head, NoteDrop path, object note)
    {
        if (Flag(note, "isMine"))
        {
            Register(head, false, head.isNoHead ? null : Find(head));
            head.tapSpr = head.eachSpr = head.breakSpr = Skin("star_mine");
            head.tapSpr_Double = head.eachSpr_Double = head.breakSpr_Double = Skin("star_mine_double");
            head.eachLine = head.breakLine = Skin("Mine");
            head.isBreak = head.isEX = head.isEach = false;
        }
        if (!Flag(note, "isSlideMine")) return;
        Register(path, false, Building);
        SlideDrop slide = path as SlideDrop;
        if (slide != null)
        {
            slide.spriteNormal = slide.spriteEach = slide.spriteBreak = Skin("slide_mine");
            slide.star_slide.GetComponent<SpriteRenderer>().sprite = Skin("star_mine");
            slide.isBreak = slide.isEach = false;
            return;
        }
        WifiDrop wifi = path as WifiDrop;
        if (wifi != null)
        {
            wifi.normalStar = wifi.eachStar = wifi.breakStar = Skin("star_mine");
            for (int i = 0; i < 11; i++) wifi.normalSlide[i] = wifi.eachSlide[i] = wifi.breakSlide[i] = Skin("wifi_mine_" + i);
            wifi.isBreak = wifi.isEach = false;
        }
    }

    private static T Private<T>(object target, string name)
    {
        return (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
    }

    private static void PlayTouchEffect(NoteDrop drop, GameObject tapEffect)
    {
        UnityEngine.Object.Instantiate(tapEffect, drop.transform.position, drop.transform.rotation);
    }

    // Majdata has no hit effect for slides, only a result text. A mine goes off like a touch.
    private static void PlaySlideEffect(GameObject star)
    {
        if (!ViewerAutoplay.Avoids) return;
        GameObject effect = GameObject.Find("DataLoader").GetComponent<JsonDataLoader>().touchPrefab.GetComponent<TouchDrop>().tapEffect;
        UnityEngine.Object.Instantiate(effect, star.transform.position, Quaternion.identity);
    }

    // All moving stars share one layer, so overlapping ones cover each other at random; follow the order of
    // their slides instead. Slides count up from -10000, and the other notes use layers up to 2.
    private static void LayerStar(GameObject star, int slideLayer)
    {
        star.GetComponent<SpriteRenderer>().sortingOrder = Mathf.Min(slideLayer + 10003, short.MaxValue);
    }

    public static void AfterStart(NoteDrop drop)
    {
        // Every touch hold has a mask for its timer ring, which would also hide the rings next to it.
        TouchHoldDrop touchHold = drop as TouchHoldDrop;
        if (touchHold != null) ViewerBackground.Limit(touchHold.mask, touchHold.fans[5].GetComponent<SpriteRenderer>());
        SlideDrop slide = drop as SlideDrop;
        if (slide != null)
        {
            LayerStar(slide.star_slide, slide.sortIndex);
            ViewerTouchSlide.AfterStart(slide);
        }
        WifiDrop wifi = drop as WifiDrop;
        // The next slide is 5 layers up, which leaves room to keep the three stars apart.
        if (wifi != null) for (int i = 0; i < 3; i++) LayerStar(Private<GameObject[]>(wifi, "star_slide")[i], wifi.sortIndex + i);
        MineState state;
        if (!States.TryGetValue(drop, out state)) return;
        TapDrop tap = drop as TapDrop;
        StarDrop star = drop as StarDrop;
        HoldDrop hold = drop as HoldDrop;
        GameObject line = tap != null ? tap.tapLine : star != null ? star.tapLine : hold != null ? hold.tapLine : null;
        if (line != null) line.GetComponent<SpriteRenderer>().sprite = Skin("Mine");
        if (hold != null) Private<SpriteRenderer>(hold, "holdEndRender").sprite = Skin("Hold_Mine_End");
    }

    private static void Count(MineState state, int kind)
    {
        if (state.Completed) return;
        state.Completed = true;
        ObjectCounter counter = GameObject.Find("ObjectCounter").GetComponent<ObjectCounter>();
        if (state.IsBreak) counter.breakCount++;
        else
        {
            if (kind == ViewerAutoplay.Hold) counter.holdCount++;
            else if (kind == ViewerAutoplay.Slide) counter.slideCount++;
            else if (kind == ViewerAutoplay.Touch) counter.touchCount++;
            else counter.tapCount++;
            ViewerAutoplay.Passed(kind);
        }
    }

    // The end of a mine or a break touch at a place in the picture. Nothing happens to a mine that the player avoids.
    private static void End(MineState state, int kind, float time, Vector3 place, GameObject picture, Action hit)
    {
        bool isMine = !state.IsBreak && ViewerAutoplay.Avoids, missed = ViewerAutoplay.IsHit(state.Mine);
        if (!isMine || missed) hit();
        if (missed)
        {
            ViewerAutoplay.Missed(time);
            GameObject text = new GameObject("Miss");
            text.transform.SetParent(GameObject.Find("Notes").transform);
            // Next to a button, where Majdata has its own result texts.
            text.transform.position = Vector3.ClampMagnitude(place, 3.92f);
            SpriteRenderer sprite = text.AddComponent<SpriteRenderer>();
            sprite.sprite = Skin("mine_miss");
            sprite.sortingLayerName = "Effect";
            sprite.sortingOrder = 34;
            ViewerFade.Add(text, 0.45f);
        }
        else Count(state, kind);
        if (isMine && !missed) ViewerFade.Add(picture);
        else UnityEngine.Object.Destroy(picture);
    }

    // The hit effect of a mine tap or hold. PlayEffect would add the text for a perfect hit.
    private static void PlayHit(MineState state, int position)
    {
        NoteEffectManager effects = GameObject.Find("NoteEffects").GetComponent<NoteEffectManager>();
        if (!ViewerAutoplay.Avoids) { effects.PlayEffect(position, false); return; }
        Private<GameObject[]>(effects, "tapEffects")[position - 1].SetActive(true);
        Private<Animator[]>(effects, "tapAnimators")[position - 1].SetTrigger("tap");
    }

    // Nobody follows a mine slide that the player avoids, so its arrows stay.
    private static bool IsAvoided(MineState state) { return ViewerAutoplay.Avoids && !ViewerAutoplay.IsHit(state.Mine); }

    private static void ShowArrows(NoteDrop path) { foreach (Transform arrow in path.transform) arrow.gameObject.SetActive(true); }

    // The first parts of a chain wait for its last one.
    public static bool Stays(NoteDrop drop, float time)
    {
        MineState state;
        SlideDrop slide = drop as SlideDrop;
        return slide != null && !slide.isGroupPartEnd && States.TryGetValue(drop, out state) && IsAvoided(state) && state.Mine != null && time <= (float)state.Mine.End;
    }

    // A mine hold is only lit while the player touches it.
    public static void AfterUpdate(NoteDrop drop)
    {
        MineState state;
        if (!ViewerAutoplay.Avoids || !States.TryGetValue(drop, out state) || state.IsBreak) return;
        if (drop is SlideDrop || drop is WifiDrop)
        {
            if (IsAvoided(state)) ShowArrows(drop);
            return;
        }
        bool touched = state.Mine != null && Clock.AudioTime >= drop.time && ViewerAutoplay.Plan.Held(Clock.AudioTime, true)[state.Mine.Places[0].Sensor];
        HoldDrop hold = drop as HoldDrop;
        TouchHoldDrop touchHold = drop as TouchHoldDrop;
        if (hold != null) Private<SpriteRenderer>(hold, "spriteRenderer").sprite = Skin(touched ? "hold_mine_on" : "hold_mine", true);
        if (!touched) (hold != null ? hold.holdEffect : touchHold.holdEffect).SetActive(false);
    }

    // Notes switch their guide on while they are still small in the middle. After a start or a scroll into
    // the middle of a chart, notes that are already further out would never get theirs.
    private static bool MissedGuide(float time, float speed)
    {
        if (Clock == null) Clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        return speed > 0 && (Clock.AudioTime - time) * speed + 4.8f >= 1.225f;
    }

    private static void ShowGuide(NoteDrop drop)
    {
        TapDrop tap = drop as TapDrop;
        StarDrop star = drop as StarDrop;
        HoldDrop hold = drop as HoldDrop;
        GameObject line = tap != null ? tap.tapLine : star != null && !star.isNoHead ? star.tapLine : hold != null ? hold.tapLine : null;
        if (line == null || line.activeSelf) return;
        if (MissedGuide(drop.time, tap != null ? tap.speed : star != null ? star.speed : hold.speed)) line.SetActive(true);
    }

    public static void ShowEachLine(EachLineDrop line)
    {
        if (MissedGuide(line.time, line.speed)) line.GetComponent<SpriteRenderer>().forceRenderingOff = false;
    }

    public static bool BeforeUpdate(NoteDrop drop)
    {
        ShowGuide(drop);
        MineState state;
        if (!States.TryGetValue(drop, out state)) return false;
        if (Clock == null) Clock = GameObject.Find("AudioTimeProvider").GetComponent<AudioTimeProvider>();
        float elapsed = Clock.AudioTime - drop.time;
        TapDrop tap = drop as TapDrop;
        StarDrop star = drop as StarDrop;
        HoldDrop hold = drop as HoldDrop;
        if (tap != null || star != null)
        {
            if (elapsed <= 0) return false;
            if (star != null && !star.slide.activeSelf) star.slide.SetActive(true);
            UnityEngine.Object.Destroy(tap != null ? tap.tapLine : star.tapLine);
            UnityEngine.Object.Destroy(drop);
            if (star != null && star.isNoHead) UnityEngine.Object.Destroy(drop.gameObject);
            else End(state, ViewerAutoplay.Tap, drop.time, drop.transform.position, drop.gameObject, () => PlayHit(state, star == null ? tap.startPosition : star.startPosition));
            return true;
        }
        if (hold != null)
        {
            if (elapsed <= hold.LastFor) return false;
            UnityEngine.Object.Destroy(hold.tapLine);
            UnityEngine.Object.Destroy(hold.holdEffect);
            UnityEngine.Object.Destroy(hold);
            End(state, ViewerAutoplay.Hold, hold.time + hold.LastFor, hold.transform.position, hold.gameObject, () => PlayHit(state, hold.startPosition));
            return true;
        }
        TouchDrop touch = drop as TouchDrop;
        if (touch != null)
        {
            if (elapsed <= 0.05f) return false;
            // A seek can skip the brief registration window entirely.
            if (Private<bool>(touch, "isStarted"))
                Private<MultTouchHandler>(touch, "multTouchHandler").cancelTouch(touch);
            UnityEngine.Object.Destroy(touch);
            End(state, ViewerAutoplay.Touch, touch.time + 0.05f, touch.transform.position, touch.gameObject, () => PlayTouchEffect(touch, touch.tapEffect));
            return true;
        }
        TouchHoldDrop touchHold = drop as TouchHoldDrop;
        if (touchHold != null)
        {
            if (elapsed <= touchHold.LastFor) return false;
            UnityEngine.Object.Destroy(touchHold.holdEffect);
            UnityEngine.Object.Destroy(touchHold);
            End(state, ViewerAutoplay.Hold, touchHold.time + touchHold.LastFor, touchHold.transform.position, touchHold.gameObject, () => PlayTouchEffect(touchHold, touchHold.tapEffect));
            return true;
        }
        SlideDrop slide = drop as SlideDrop;
        WifiDrop wifi = drop as WifiDrop;
        NoteLongDrop longNote = drop as NoteLongDrop;
        if (longNote != null && (slide != null || wifi != null))
        {
            float finish = drop.time + longNote.LastFor;
            if (Clock.AudioTime <= finish) return false;
            bool last = slide != null ? slide.isGroupPartEnd : wifi.isGroupPartEnd;
            GameObject slideOk = Private<GameObject>(drop, "slideOK");
            if (last && !ViewerAutoplay.Avoids) slideOk.SetActive(true);
            else UnityEngine.Object.Destroy(slideOk);
            // The star in the middle of a wifi is the second one.
            GameObject[] stars = slide != null ? new[] { slide.star_slide } : Private<GameObject[]>(wifi, "star_slide");
            GameObject middle = stars[stars.Length / 2];
            if (Stays(drop, Clock.AudioTime))
            {
                UnityEngine.Object.Destroy(middle);
                return true;
            }
            if (last) End(state, ViewerAutoplay.Slide, finish, middle.transform.position, middle, () => PlaySlideEffect(middle));
            else UnityEngine.Object.Destroy(middle);
            foreach (GameObject other in stars) if (other != middle) UnityEngine.Object.Destroy(other);
            if (IsAvoided(state))
            {
                UnityEngine.Object.Destroy(drop);
                ViewerFade.Add(drop.gameObject);
            }
            else UnityEngine.Object.Destroy(drop.gameObject);
            return true;
        }
        return false;
    }

    public static bool IsMine(NoteDrop drop) { return States.TryGetValue(drop, out _); }

}
