using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The depot: run a bus company.
///   FLEET     every bus you own (condition, kilometres, where it is now); buy more buses of any type
///   STAFF     your drivers and conductors (skill stars, wage per trip, trips done); today's job seekers to hire;
///             choose a conductor to ride with you on your own trips
///   SCHEDULE  plan trips for your crews: route, bus, driver, conductor, departure hour, daily or once; see them run
///   REPORTS   the report book: passengers, fares, diesel, tolls, wages and the profit of every crew trip
/// </summary>
public class DepotUI : MonoBehaviour
{
    public Action onClose;
    RectTransform content;
    Text header;
    int tab;
    UiKit.Btn[] tabs;
    float refresh;

    // the new-trip form
    string formRoute, formBus, formDriver, formConductor;
    int formHour = 8;
    bool formDaily = true;
    string formMessage = "";

    public static DepotUI Open(Transform canvas) => Open(canvas, 0);

    /// <summary>The depot opened on a tab: 0 fleet, 1 staff (hire drivers and conductors), 2 schedule, 3 reports.</summary>
    public static DepotUI Open(Transform canvas, int startTab)
    {
        var root = UiKit.Fill(canvas, new Color(0.03f, 0.04f, 0.06f, 0.98f), "Depot");
        var ui = root.gameObject.AddComponent<DepotUI>();
        ui.tab = Mathf.Clamp(startTab, 0, 3);
        ui.Build((RectTransform)root.transform);
        return ui;
    }

    void Build(RectTransform root)
    {
        var title = UiKit.Label(root, "DEPOT", 52, TextAnchor.MiddleLeft, UiKit.Selected, -1f, true);
        UiKit.Place(title.rectTransform, 0.03f, 0.9f, 0.2f, 0.985f);
        header = UiKit.Label(root, "", 28, TextAnchor.MiddleLeft, UiKit.Muted);
        UiKit.Place(header.rectTransform, 0.62f, 0.9f, 0.93f, 0.985f);
        var row = UiKit.HBox(root, "Tabs", 12f);
        UiKit.Place(row, 0.17f, 0.905f, 0.62f, 0.98f);
        string[] names = { "FLEET", "STAFF", "SCHEDULE", "REPORTS" };
        string[] icons = { Ic.Bus, Ic.Groups, Ic.Clock, Ic.Info };
        tabs = new UiKit.Btn[4];
        for (int i = 0; i < 4; i++) { int k = i; tabs[i] = UiKit.MakeButton(row, names[i], 28, UiKit.Button, () => { tab = k; Show(); }, -1f, -1f, icons[i]); }
        UiKit.RoundIcon(root, "Close", Ic.Close, new Vector2(1f, 1f), new Vector2(-70f, -60f), 84f, Close, UiKit.Panel).image.rectTransform.pivot = new Vector2(0.5f, 0.5f);

        var area = UiKit.Area(root, "Body", 0.03f, 0.03f, 0.97f, 0.89f);
        var bg = area.gameObject.AddComponent<Image>(); bg.sprite = UiKit.Rounded; bg.type = Image.Type.Sliced; bg.color = UiKit.Panel;
        var view = UiKit.Area(area, "View", 0f, 0f, 1f, 1f, 18f);
        view.gameObject.AddComponent<RectMask2D>();
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        content = UiKit.VBox(view, "Content", 10f, 6f, TextAnchor.UpperCenter);
        content.anchorMin = new Vector2(0f, 1f); content.anchorMax = new Vector2(1f, 1f); content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = content.offsetMax = Vector2.zero;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = content; scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 40f;

        var owned = FleetSystem.OwnedBuses();
        formBus = owned.Count > 0 ? owned[0] : null;
        formRoute = SessionConfig.RouteId;
        FleetSystem.Notice += OnNotice;
        Show();
    }

    void OnDestroy() { FleetSystem.Notice -= OnNotice; }
    void OnNotice(string msg) { formMessage = msg; refresh = 0f; }

    void Update()
    {
        refresh -= Time.unscaledDeltaTime;
        if (refresh > 0f) return;
        refresh = 3f;
        FleetSystem.Tick();
        Show();
    }

    void Close() { onClose?.Invoke(); Destroy(gameObject); }

    // ------------------------------------------------------------------ layout helpers

    void Clear() { foreach (Transform c in content) Destroy(c.gameObject); }

    Text Heading(string text) => UiKit.Label(content, text, 30, TextAnchor.MiddleLeft, UiKit.Selected, 48f, true);
    Text Note(string text, Color? c = null) => UiKit.Label(content, text, 24, TextAnchor.MiddleLeft, c ?? UiKit.Muted, 36f);

    /// <summary>A row: main text, small text under it, and buttons on the right.</summary>
    RectTransform Row(string main, string sub, params (string label, Color bg, Action act)[] buttons)
    {
        var r = UiKit.Area(content, "Row", 0, 0, 1, 1);
        UiKit.Size(r, -1f, 92f);
        var img = r.gameObject.AddComponent<Image>(); img.sprite = UiKit.Rounded; img.type = Image.Type.Sliced; img.color = new Color(1f, 1f, 1f, 0.05f);
        float right = 1f - 0.17f * buttons.Length;
        var a = UiKit.Label(r, main, 28, TextAnchor.MiddleLeft, Color.white, -1f, true); UiKit.Place(a.rectTransform, 0.02f, 0.48f, right, 0.98f);
        var b = UiKit.Label(r, sub, 21, TextAnchor.MiddleLeft, UiKit.Muted); UiKit.Place(b.rectTransform, 0.02f, 0.04f, right, 0.52f);
        b.resizeTextForBestFit = true; b.resizeTextMinSize = 14; b.resizeTextMaxSize = 21;
        for (int i = 0; i < buttons.Length; i++)
        {
            var (label, bg, act) = buttons[i];
            var btn = UiKit.MakeButton(r, label, 22, bg, () => { act(); Show(); }, -1f, -1f);
            UiKit.Place((RectTransform)btn.button.transform, right + 0.17f * i + 0.005f, 0.12f, right + 0.17f * (i + 1) - 0.005f, 0.88f);
        }
        return r;
    }

    static string Stars(int n) => $"(skill {n}/5)";

    void Show()
    {
        if (content == null) return;
        for (int i = 0; i < tabs.Length; i++) tabs[i].Paint(i == tab ? UiKit.Selected : UiKit.Button);
        var d = SaveSystem.Data;
        header.text = $"Wallet ₹{d.money:N0}   ·   depot profit ₹{d.depotEarned:N0}   ·   {d.staff.Count} staff";
        Clear();
        if (!string.IsNullOrEmpty(formMessage)) Note(formMessage, UiKit.Selected);
        switch (tab)
        {
            case 0: Fleet(); break;
            case 1: Staff(); break;
            case 2: Schedule(); break;
            default: Reports(); break;
        }
    }

    // ------------------------------------------------------------------ tabs

    void Fleet()
    {
        Heading("YOUR BUSES");
        foreach (var id in FleetSystem.OwnedBuses())
        {
            var st = SaveSystem.StateOf(id);
            var trip = FleetSystem.TripOfBus(id);
            string where = trip != null ? $"on the road: {BusCatalog.GetRoute(trip.routeId)?.name} ({FleetSystem.Status(trip)})" : "at the depot";
            Row(FleetSystem.BusLabel(id), $"{BusCatalog.Get(id).style} · condition {st.condition:0}% · {st.km:N0} km · {where}");
        }
        Heading("BUY ANOTHER BUS");
        Note("Extra buses carry the same upgrades as their type in the garage workshop only when you buy them there; repairs are per bus.");
        foreach (var o in BusCatalog.Buses)
        {
            var opt = o;
            int price = FleetSystem.ExtraBusPrice(o);
            Row(o.name, $"{o.style} · {o.seats} seats · ₹{price:N0}",
                ("BUY", UiKit.Selected, () => formMessage = FleetSystem.BuyBus(opt) ? $"Bought a {opt.name}." : $"You need ₹{price:N0}."));
        }
    }

    void Staff()
    {
        Heading("YOUR CREW");
        if (FleetSystem.Staff.Count == 0) Note("No one yet: hire drivers and conductors below.");
        foreach (var s in FleetSystem.Staff.ToArray())
        {
            var p = s;
            var trip = FleetSystem.TripOfPerson(s.id);
            string sub = $"{(s.RoleDriver ? "Driver" : "Conductor")} {Stars(s.skill)} · ₹{s.wage}/trip · {s.trips} trips · {s.km:N0} km" + (trip != null ? " · on the road" : "");
            if (s.RoleDriver) Row(s.name, sub, ("FIRE", UiKit.Red, () => formMessage = FleetSystem.Fire(p) ? $"{p.name} left the depot." : $"{p.name} is on the road."));
            else
            {
                bool riding = SessionConfig.ConductorId == s.id;
                Row(s.name, sub + (riding ? " · rides with you" : ""),
                    (riding ? "ALONE" : "WITH ME", riding ? UiKit.Selected : UiKit.Button, () => SessionConfig.ConductorId = riding ? null : p.id),
                    ("FIRE", UiKit.Red, () => formMessage = FleetSystem.Fire(p) ? $"{p.name} left the depot." : $"{p.name} is on the road."));
            }
        }
        Heading("LOOKING FOR WORK TODAY");
        Note("Drivers with more stars have fewer accidents and get skilled with every 15 trips; conductors sell more tickets.");
        foreach (var c in FleetSystem.Candidates().ToArray())
        {
            var p = c;
            int fee = FleetSystem.HireFee(c);
            Row(c.name, $"{(c.RoleDriver ? "Driver" : "Conductor")} {Stars(c.skill)} · ₹{c.wage}/trip · joining fee ₹{fee:N0}",
                ("HIRE", UiKit.Go, () => formMessage = FleetSystem.Hire(p) ? $"{p.name} joined your depot." : SaveSystem.Data.staff.Count >= FleetSystem.MaxStaff ? "The depot is full." : $"You need ₹{fee:N0}."));
        }
    }

    void Schedule()
    {
        Heading("TIMETABLE");
        if (FleetSystem.Schedule.Count == 0) Note("No trips planned yet: add one below.");
        foreach (var t in FleetSystem.Schedule.ToArray())
        {
            var tt = t;
            var driver = FleetSystem.Person(t.driverId); var cond = FleetSystem.Person(t.conductorId);
            Row($"{t.departHour:00}:00  {BusCatalog.GetRoute(t.routeId)?.name}" + (t.daily ? "  · daily" : ""),
                $"{FleetSystem.BusLabel(t.busId)} · {driver?.name ?? "no driver"}{(cond != null ? " + " + cond.name : "")} · {FleetSystem.Status(t)}",
                ("REMOVE", UiKit.Red, () => FleetSystem.Cancel(tt)));
        }

        Heading("NEW TRIP");
        var routes = new List<RouteInfo>(); foreach (var r in BusCatalog.Routes) if (r.Unlocked) routes.Add(r);
        var buses = FleetSystem.OwnedBuses();
        var drivers = FleetSystem.Staff.FindAll(s => s.RoleDriver);
        var conductors = FleetSystem.Staff.FindAll(s => !s.RoleDriver);
        Picker("Route", routes.ConvertAll(r => r.name), routes.FindIndex(r => r.id == formRoute), i => formRoute = routes[i].id);
        Picker("Bus", buses.ConvertAll(FleetSystem.BusLabel), buses.IndexOf(formBus), i => formBus = buses[i]);
        Picker("Driver", drivers.ConvertAll(s => $"{s.name} {Stars(s.skill)}"), drivers.FindIndex(s => s.id == formDriver), i => formDriver = drivers[i].id);
        var condNames = new List<string> { "no conductor" }; condNames.AddRange(conductors.ConvertAll(s => $"{s.name} {Stars(s.skill)}"));
        Picker("Conductor", condNames, string.IsNullOrEmpty(formConductor) ? 0 : conductors.FindIndex(s => s.id == formConductor) + 1, i => formConductor = i == 0 ? null : conductors[i - 1].id);
        var hours = new List<string>(); for (int h = 4; h <= 23; h++) hours.Add($"{h:00}:00");
        Picker("Leaves at", hours, formHour - 4, i => formHour = i + 4);
        Picker("Repeat", new List<string> { "Once", "Every day" }, formDaily ? 1 : 0, i => formDaily = i == 1);
        var route = BusCatalog.GetRoute(formRoute);
        if (route != null) Note($"{route.km:0} km · a crew takes about {Mathf.Max(3f, route.busMinutes / FleetSystem.TimeScale):0} minutes (real time) · diesel about ₹{route.km * FleetSystem.DieselPerKm:N0}");
        var buttons = UiKit.HBox(content, "Add", 16f, 86f);
        UiKit.MakeButton(buttons, "ADD TO TIMETABLE", 30, UiKit.Selected, () => { formMessage = FleetSystem.Add(formRoute, formBus, formDriver, formConductor, formHour, formDaily, false) ?? "Added to the timetable."; Show(); }, -1f, -1f, Ic.Clock);
        UiKit.MakeButton(buttons, "SEND NOW", 30, UiKit.Go, () => { formMessage = FleetSystem.Add(formRoute, formBus, formDriver, formConductor, formHour, false, true) ?? "The bus is leaving now."; Show(); }, -1f, -1f, Ic.Play);
    }

    /// <summary>A labelled row of options, the chosen one highlighted (scrolls sideways when there are many).</summary>
    void Picker(string label, List<string> options, int selected, Action<int> pick)
    {
        var r = UiKit.Area(content, "Picker", 0, 0, 1, 1);
        UiKit.Size(r, -1f, 74f);
        var l = UiKit.Label(r, label.ToUpperInvariant(), 24, TextAnchor.MiddleLeft, UiKit.Muted, -1f, true);
        UiKit.Place(l.rectTransform, 0f, 0f, 0.13f, 1f);
        var view = UiKit.Area(r, "View", 0.13f, 0f, 1f, 1f);
        view.gameObject.AddComponent<RectMask2D>();
        var sc = view.gameObject.AddComponent<ScrollRect>();
        var row = UiKit.HBox(view, "Options", 8f, 66f, TextAnchor.MiddleLeft);
        row.anchorMin = new Vector2(0f, 0f); row.anchorMax = new Vector2(0f, 1f); row.pivot = new Vector2(0f, 0.5f);
        row.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        sc.content = row; sc.vertical = false; sc.movementType = ScrollRect.MovementType.Clamped;
        if (options.Count == 0) { UiKit.Label(row, "none yet", 22, TextAnchor.MiddleLeft, UiKit.Muted); return; }
        for (int i = 0; i < options.Count; i++)
        {
            int k = i;
            var b = UiKit.MakeButton(row, options[i], 22, i == selected ? UiKit.Selected : UiKit.Button, () => { pick(k); Show(); }, Mathf.Clamp(options[i].Length * 13f + 40f, 120f, 430f), 62f);
            if (i == selected) b.text.color = UiKit.Dark;
        }
    }

    void Reports()
    {
        Heading("REPORT BOOK");
        if (FleetSystem.Reports.Count == 0) Note("Your trips and your crews' trips will be written here.");
        foreach (var r in FleetSystem.Reports)
        {
            var when = new DateTime(r.whenUtc, DateTimeKind.Utc).ToLocalTime();
            Row($"{when:dd MMM HH:mm}   {(r.profit >= 0 ? "+" : "−")}₹{Math.Abs(r.profit):N0}", $"{r.text} · fares ₹{r.revenue:N0}, costs ₹{r.costs:N0}");
        }
    }
}
