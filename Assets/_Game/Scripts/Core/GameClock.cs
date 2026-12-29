using System;
using UnityEngine;

/// <summary>Game time. 1 real second = 1 game minute by default. Fires events each game minute and hour. Can pause.</summary>
public class GameClock : MonoBehaviour
{
    public static GameClock Instance { get; private set; }

    public float startHour = 7.5f;
    public float gameMinutesPerRealSecond = 1f;
    public bool paused;
    [Tooltip("Follow the phone's real clock (day and night match the real world)")]
    public bool realTime;

    public float MinutesOfDay { get; private set; }
    public int Day { get; private set; }
    public float Hour => MinutesOfDay / 60f;
    public float TotalMinutes => Day * 1440f + MinutesOfDay;   // keeps counting past midnight

    public event Action<int> MinuteTick;   // minute of day, 0..1439
    public event Action<int> HourTick;     // hour of day, 0..23

    public static float CurrentHour => Instance != null ? Instance.Hour : 8f;

    public string TimeString
    {
        get
        {
            int m = Mathf.FloorToInt(MinutesOfDay);
            return $"{m / 60:00}:{m % 60:00}";
        }
    }

    /// <summary>"9:45 PM" style, for the HUD.</summary>
    public string TimeString12
    {
        get
        {
            int m = Mathf.FloorToInt(MinutesOfDay), h = m / 60, h12 = h % 12 == 0 ? 12 : h % 12;
            return $"{h12}:{m % 60:00} {(h < 12 ? "AM" : "PM")}";
        }
    }

    /// <summary>Jump forward (developer control for testing night driving). Not in live mode.</summary>
    public void Skip(float minutes)
    {
        if (realTime) return;
        MinutesOfDay += minutes;
        while (MinutesOfDay >= 1440f) { MinutesOfDay -= 1440f; Day++; }
    }

    void Awake()
    {
        Instance = this;
        MinutesOfDay = startHour * 60f;
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    void Update()
    {
        if (paused) return;
        int prev = Mathf.FloorToInt(MinutesOfDay);
        if (realTime)
        {
            var n = System.DateTime.Now;
            float live = n.Hour * 60f + n.Minute + n.Second / 60f;
            if (live < MinutesOfDay - 720f) Day++;
            MinutesOfDay = live;
        }
        else MinutesOfDay += gameMinutesPerRealSecond * Time.deltaTime;
        if (MinutesOfDay >= 1440f) { MinutesOfDay -= 1440f; Day++; prev = -1; }
        int now = Mathf.FloorToInt(MinutesOfDay);
        if (now != prev)
        {
            MinuteTick?.Invoke(now);
            if (now % 60 == 0) HourTick?.Invoke(now / 60);
        }
    }
}
