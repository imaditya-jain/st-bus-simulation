using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Plays a story chapter on the road (Story): the people of the story talk through a dialogue card in the radio slot (top
/// left, under the trip card - never over the road): the conductor beside you, the depot's control room, your mother on the
/// phone, the inspector in the front seat. Lines come at their share of the way, and when a story mission is done or
/// failed. At the end GameSession asks Judge() whether the chapter is won (its goals: on time, no crash, no fine, every
/// story mission done); a won chapter opens the next one and pays its reward.
/// </summary>
public class StoryDirector : MonoBehaviour
{
    public StoryChapter Chapter { get; private set; }

    readonly Queue<(string who, string text)> queue = new Queue<(string, string)>();
    RoadPath road; BusController bus; TripMissions missions;
    RectTransform card; Text whoText, lineText;
    float showFor, routeEnd;
    int nextBeat, seenResults;

    void Start()
    {
        Chapter = Story.Get(SessionConfig.Chapter);
        road = FindAnyObjectByType<RoadPath>();
        bus = FindAnyObjectByType<BusController>();
        missions = FindAnyObjectByType<TripMissions>();
        if (Chapter == null || road == null || bus == null) { enabled = false; return; }
        routeEnd = road.Length;
        float last = 0f;
        foreach (var z in FindObjectsByType<BusStop>()) { road.Project(z.transform.position, out float zs, out _); last = Mathf.Max(last, zs); }
        if (last > 100f) routeEnd = last;
        BuildCard();
    }

    void BuildCard()
    {
        var canvas = UiKit.NewCanvas("StoryCanvas", 16, transform);
        card = UiKit.Img(canvas, "StoryLine", UiKit.Rounded, new Color(0.03f, 0.04f, 0.06f, 0.78f), new Vector2(0f, 1f), new Vector2(140f, -210f), new Vector2(540f, 170f)).rectTransform;
        card.pivot = new Vector2(0f, 1f);
        var bar = UiKit.Img(card, "Accent", UiKit.Rounded, UiKit.Selected, new Vector2(0f, 0.5f), new Vector2(4f, 0f), new Vector2(8f, 150f));
        bar.raycastTarget = false;
        whoText = UiKit.Label(card, "", 22, TextAnchor.UpperLeft, UiKit.Selected, -1f, true);
        UiKit.Place(whoText.rectTransform, 0.05f, 0.72f, 0.97f, 0.95f);
        lineText = UiKit.Label(card, "", 26, TextAnchor.UpperLeft, Color.white);
        lineText.resizeTextForBestFit = true; lineText.resizeTextMaxSize = 26; lineText.resizeTextMinSize = 16;
        UiKit.Place(lineText.rectTransform, 0.05f, 0.06f, 0.97f, 0.72f);
        foreach (var g in card.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;     // never in the way of a touch
        card.gameObject.SetActive(false);
    }

    void Update()
    {
        // the beats at their share of the way
        road.Project(bus.transform.position, out float s, out _);
        float share = Mathf.Clamp01(s / Mathf.Max(1f, routeEnd));
        while (nextBeat < Chapter.beats.Length && (share >= Chapter.beats[nextBeat].at || (Chapter.beats[nextBeat].at <= 0.015f && Time.timeSinceLevelLoad > 6f)))
        {
            var b = Chapter.beats[nextBeat++];
            queue.Enqueue((b.who, b.text));
        }
        // the story missions as they end
        while (seenResults < TripMissions.Results.Count)
        {
            var r = TripMissions.Results[seenResults++];
            if (!IsStoryMission(r.title)) continue;
            queue.Enqueue(r.ok ? ("SAKHARAM BHAU (CONDUCTOR)", $"Shabaash, beta! {Pretty(r.title)} - done.")
                               : ("GANESHPETH CONTROL", $"{Pretty(r.title)} has gone wrong, 5150. The depot will hear of this."));
        }
        // one line at a time, long enough to read
        if (showFor > 0f) showFor -= Time.unscaledDeltaTime;
        if (showFor <= 0f)
        {
            if (queue.Count > 0)
            {
                var (who, text) = queue.Dequeue();
                whoText.text = who; lineText.text = text;
                card.gameObject.SetActive(true);
                if (missions != null) missions.ShowActiveList(false);
                showFor = Mathf.Clamp(2.5f + text.Length * 0.055f, 4f, 9f);
            }
            else if (card.gameObject.activeSelf)
            {
                card.gameObject.SetActive(false);
                if (missions != null) missions.ShowActiveList(true);
            }
        }
    }

    bool IsStoryMission(string title)
    {
        foreach (var p in Chapter.missions) if (title.StartsWith(p)) return true;
        return false;
    }

    static string Pretty(string t) => t.Length > 0 ? t.Substring(0, 1) + t.Substring(1).ToLowerInvariant() : t;

    /// <summary>
    /// Whether the chapter is won (its goals), and its closing lines. A first win of the newest open chapter opens the next one
    /// and pays the chapter's reward into the wallet.
    /// </summary>
    public (bool won, StoryChapter.Line[] lines, int reward) Judge(bool onTime, int crashes, int fines)
    {
        bool missionsOk = true;
        foreach (var r in TripMissions.Results) if (IsStoryMission(r.title) && !r.ok) missionsOk = false;
        bool won = (!Chapter.needOnTime || onTime) && (!Chapter.needNoCrash || crashes == 0) && (!Chapter.needNoFine || fines == 0) && missionsOk;
        int reward = 0;
        if (won && SessionConfig.Chapter == SaveSystem.Data.storyDone)
        {
            SaveSystem.Data.storyDone++;
            SaveSystem.Data.money += Chapter.reward;
            reward = Chapter.reward;
            SaveSystem.Save();
        }
        return (won, won ? Chapter.win : Chapter.lose, reward);
    }
}
