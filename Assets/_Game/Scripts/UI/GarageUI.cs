using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Garage: every bus as a card with its picture (left), the bus itself in 3D in the middle (drag to turn it),
/// on the right two tabs: DETAILS (specs and the select / unlock button) and WORKSHOP (condition, repair, and
/// engine / brakes / tyres / comfort upgrades for buses you own), and a toolbar to look inside, open the door,
/// switch the headlights on and sound the horn (bottom). Built by MainMenuUI on top of the menu's 3D scene.
/// </summary>
public class GarageUI : MonoBehaviour
{
    public Action onClose;
    public Action onChanged;

    MenuBackdrop backdrop;
    Dictionary<string, RenderTexture> pictures;
    readonly List<UiKit.Btn> cards = new List<UiKit.Btn>();
    readonly List<Text> cardStatus = new List<Text>();
    Text nameText, classText, priceText, messageText;
    Text[] specValue = new Text[5];
    Image[] specFill = new Image[3];
    UiKit.Btn actionButton, viewButton, doorButton, lightsButton, detailsTab, workshopTab, repairButton;
    RectTransform detailsCol, workshopCol;
    Text conditionText, workshopNote;
    Image conditionFill;
    readonly UiKit.Btn[] upgradeButtons = new UiKit.Btn[4];
    readonly Text[] upgradePips = new Text[4];
    bool workshop;
    int index;
    string pendingBuy;
    float messageTime;

    public static GarageUI Open(Transform canvas, MenuBackdrop backdrop, Dictionary<string, RenderTexture> pictures)
    {
        var root = UiKit.Area(canvas, "Garage", 0, 0, 1, 1);
        var g = root.gameObject.AddComponent<GarageUI>();
        g.backdrop = backdrop;
        g.pictures = pictures;
        g.index = Mathf.Max(0, Array.FindIndex(BusCatalog.Buses, b => b.id == SessionConfig.BusId));
        g.Build();
        if (backdrop != null) backdrop.SetView(MenuBackdrop.View.Garage);
        g.Refresh();
        return g;
    }

    void Build()
    {
        var rt = (RectTransform)transform;
        // drag anywhere that is not a panel to turn the bus (or look around inside)
        var drag = UiKit.Fill(rt, new Color(0f, 0f, 0f, 0f), "DragArea");
        drag.gameObject.AddComponent<DragArea>().onDrag = d => { if (backdrop != null) backdrop.Drag(d); };

        // top: back and title
        UiKit.RoundIcon(rt, "Back", Ic.ArrowLeft, new Vector2(0f, 1f), new Vector2(40f, -30f), 84f, Close, UiKit.Panel);
        var title = UiKit.Label(rt, "GARAGE", 56, TextAnchor.MiddleLeft, Color.white, -1f, true);
        var trt = title.rectTransform; trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0f, 1f); trt.anchoredPosition = new Vector2(144f, -28f); trt.sizeDelta = new Vector2(500f, 90f);

        // left: bus cards with pictures (scrolls)
        var listPanel = UiKit.Box(rt, "BusList", new Vector2(0f, 0f), new Vector2(40f, 40f), new Vector2(420f, 880f));
        var view = listPanel.gameObject.AddComponent<Image>(); view.sprite = UiKit.Rounded; view.type = Image.Type.Sliced; view.color = UiKit.Panel;
        listPanel.gameObject.AddComponent<RectMask2D>();
        var scroll = listPanel.gameObject.AddComponent<ScrollRect>();
        var content = UiKit.VBox(listPanel, "Cards", 14f, 18f, TextAnchor.UpperCenter);
        content.anchorMin = new Vector2(0f, 1f); content.anchorMax = new Vector2(1f, 1f); content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = content.offsetMax = Vector2.zero;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = content; scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 40f;
        for (int i = 0; i < BusCatalog.Buses.Length; i++) cards.Add(Card(content, i));

        // right: specs and the action button
        var spec = UiKit.Box(rt, "Specs", new Vector2(1f, 0f), new Vector2(-40f, 190f), new Vector2(540f, 760f));
        var sp = spec.gameObject.AddComponent<Image>(); sp.sprite = UiKit.Rounded; sp.type = Image.Type.Sliced; sp.color = UiKit.Panel;
        UiKit.Shadow(spec);
        var tabs = UiKit.HBox(spec, "Tabs", 8f);
        UiKit.Place(tabs, 0.04f, 0.905f, 0.96f, 0.98f);
        detailsTab = UiKit.MakeButton(tabs, "DETAILS", 26, UiKit.Selected, () => { workshop = false; Refresh(); }, -1f, -1f, Ic.Info);
        workshopTab = UiKit.MakeButton(tabs, "WORKSHOP", 26, UiKit.Button, () => { workshop = true; Refresh(); }, -1f, -1f, Ic.Build);
        detailsCol = UiKit.VBox(spec, "Col", 8f, 28f, TextAnchor.UpperLeft);
        UiKit.Place(detailsCol, 0f, 0f, 1f, 0.9f);
        var col = detailsCol;
        workshopCol = UiKit.VBox(spec, "Workshop", 10f, 26f, TextAnchor.UpperLeft);
        UiKit.Place(workshopCol, 0f, 0f, 1f, 0.9f);
        BuildWorkshop(workshopCol);
        nameText = UiKit.Label(col, "", 72, TextAnchor.MiddleLeft, Color.white, 80f, true);
        classText = UiKit.Label(col, "", 30, TextAnchor.MiddleLeft, UiKit.Muted, 40f);
        priceText = UiKit.Label(col, "", 30, TextAnchor.MiddleLeft, UiKit.Selected, 44f, true);
        string[] names = { "TOP SPEED", "PULL-AWAY", "COMFORT", "SEATS", "TICKET PER 6 KM" };
        for (int i = 0; i < 5; i++) SpecRow(col, names[i], i);
        actionButton = UiKit.MakeButton(rt, "", 44, UiKit.Selected, OnAction, -1f, -1f, Ic.Check);
        var art = (RectTransform)actionButton.button.transform;
        art.anchorMin = art.anchorMax = art.pivot = new Vector2(1f, 0f); art.anchoredPosition = new Vector2(-40f, 40f); art.sizeDelta = new Vector2(540f, 120f);
        UiKit.Shadow(art, 26f, 0.5f);

        // bottom: look at the bus
        var bar = UiKit.Box(rt, "Toolbar", new Vector2(0.5f, 0f), new Vector2(-30f, 40f), new Vector2(760f, 100f));
        var bimg = bar.gameObject.AddComponent<Image>(); bimg.sprite = UiKit.Rounded; bimg.type = Image.Type.Sliced; bimg.color = UiKit.Panel;
        var row = UiKit.HBox(bar, "Row", 8f);
        UiKit.Place(row, 0.01f, 0.08f, 0.99f, 0.92f);
        viewButton = UiKit.MakeButton(row, "INSIDE", 26, UiKit.Button, ToggleInterior, -1f, -1f, Ic.Seat);
        doorButton = UiKit.MakeButton(row, "DOOR", 26, UiKit.Button, () => { backdrop?.ToggleDoor(); Refresh(); }, -1f, -1f, Ic.Door);
        lightsButton = UiKit.MakeButton(row, "LIGHTS", 26, UiKit.Button, () => { backdrop?.ToggleLights(); Refresh(); }, -1f, -1f, Ic.Lights);
        UiKit.MakeButton(row, "HORN", 26, UiKit.Button, () => backdrop?.Horn(), -1f, -1f, Ic.Horn);

        messageText = UiKit.Label(rt, "", 30, TextAnchor.MiddleCenter, UiKit.Selected, -1f, true);
        UiKit.Place(messageText.rectTransform, 0.3f, 0.86f, 0.75f, 0.95f);

        StartCoroutine(UiKit.SlideIn(listPanel, new Vector2(-100f, 0f), 0.35f));
        StartCoroutine(UiKit.SlideIn(spec, new Vector2(100f, 0f), 0.35f, 0.05f));
        StartCoroutine(UiKit.SlideIn(bar, new Vector2(0f, -80f), 0.35f, 0.1f));
    }

    void BuildWorkshop(Transform col)
    {
        var top = UiKit.Area(col, "Condition", 0, 0, 1, 1);
        UiKit.Size(top, -1f, 64f);
        var l = UiKit.Label(top, "CONDITION", 24, TextAnchor.MiddleLeft, UiKit.Muted, -1f, true);
        UiKit.Place(l.rectTransform, 0f, 0.45f, 0.6f, 1f);
        conditionText = UiKit.Label(top, "", 30, TextAnchor.MiddleRight, Color.white, -1f, true);
        UiKit.Place(conditionText.rectTransform, 0.5f, 0.45f, 1f, 1f);
        var track = UiKit.Area(top, "Track", 0f, 0.05f, 1f, 0.32f).gameObject.AddComponent<Image>();
        track.sprite = UiKit.Rounded; track.type = Image.Type.Sliced; track.color = new Color(1f, 1f, 1f, 0.12f);
        conditionFill = UiKit.Area(track.transform, "Fill", 0f, 0f, 1f, 1f).gameObject.AddComponent<Image>();
        conditionFill.sprite = UiKit.Rounded; conditionFill.type = Image.Type.Sliced;
        repairButton = UiKit.MakeButton(col, "", 30, UiKit.Selected, OnRepair, -1f, 70f, Ic.Repair);

        string[] icons = { Ic.Engine, Ic.Brakes, Ic.Tyre, Ic.Comfort };
        for (int k = 0; k < 4; k++)
        {
            var kind = (UpgradeKind)k;
            var row = UiKit.Area(col, "Upgrade" + k, 0, 0, 1, 1);
            UiKit.Size(row, -1f, 86f);
            var bg = row.gameObject.AddComponent<Image>(); bg.sprite = UiKit.Rounded; bg.type = Image.Type.Sliced; bg.color = new Color(1f, 1f, 1f, 0.05f);
            var ic = UiKit.Icon(row, icons[k], 40, UiKit.Selected); UiKit.Place(ic.rectTransform, 0.01f, 0f, 0.13f, 1f);
            var n = UiKit.Label(row, BusCatalog.UpgradeNames[k], 26, TextAnchor.MiddleLeft, Color.white, -1f, true); UiKit.Place(n.rectTransform, 0.14f, 0.5f, 0.5f, 0.95f);
            upgradePips[k] = UiKit.Label(row, "", 26, TextAnchor.MiddleLeft, UiKit.Selected, -1f, true); UiKit.Place(upgradePips[k].rectTransform, 0.42f, 0.5f, 0.62f, 0.95f);
            var info = UiKit.Label(row, BusCatalog.UpgradeInfo[k], 19, TextAnchor.MiddleLeft, UiKit.Muted); UiKit.Place(info.rectTransform, 0.14f, 0.04f, 0.64f, 0.52f);
            info.resizeTextForBestFit = true; info.resizeTextMaxSize = 19; info.resizeTextMinSize = 14;
            upgradeButtons[k] = UiKit.MakeButton(row, "", 24, UiKit.Selected, () => OnUpgrade(kind));
            UiKit.Place((RectTransform)upgradeButtons[k].button.transform, 0.65f, 0.14f, 0.98f, 0.86f);
        }
        workshopNote = UiKit.Label(col, "", 22, TextAnchor.MiddleLeft, UiKit.Muted, 52f);
    }

    void RefreshWorkshop(BusOption bus, bool owned)
    {
        var st = SaveSystem.StateOf(bus.id);
        int money = SaveSystem.Data.money;
        conditionText.text = owned ? $"{st.condition:0}%" : "—";
        conditionFill.rectTransform.anchorMax = new Vector2(owned ? st.condition / 100f : 0f, 1f);
        conditionFill.color = st.condition >= 70f ? UiKit.Go : st.condition >= 40f ? UiKit.Selected : UiKit.Red;
        int cost = SaveSystem.RepairCost(bus);
        if (!owned) { repairButton.text.text = "BUY THIS BUS TO SERVICE IT"; repairButton.Paint(UiKit.Button); }
        else if (cost <= 0) { repairButton.text.text = "IN TOP CONDITION"; repairButton.Paint(UiKit.Button); }
        else { repairButton.text.text = money >= cost ? $"REPAIR  ₹{cost:N0}" : money > 0 ? $"PART REPAIR  ₹{money:N0} (FULL ₹{cost:N0})" : $"REPAIR  ₹{cost:N0}  (NO MONEY)"; repairButton.Paint(money > 0 ? UiKit.Selected : UiKit.Button); }
        for (int k = 0; k < 4; k++)
        {
            var kind = (UpgradeKind)k;
            int lvl = st.Level(kind);
            upgradePips[k].text = $"LV {lvl}/{BusCatalog.MaxUpgrade}";
            var b = upgradeButtons[k];
            if (!owned) { b.text.text = "—"; b.Paint(UiKit.Button); continue; }
            if (lvl >= BusCatalog.MaxUpgrade) { b.text.text = "MAX"; b.Paint(UiKit.Go); continue; }
            int price = BusCatalog.UpgradeCost(bus, kind, lvl + 1);
            b.text.text = $"+  ₹{price:N0}";
            b.Paint(money >= price ? UiKit.Selected : UiKit.Button);
        }
        workshopNote.text = owned ? $"Wallet ₹{money:N0}  •  {st.km:0} km in service  •  a bus below {BusCatalog.MinConditionToDrive:0}% must be repaired before a trip"
                                  : "Unlock this bus on the DETAILS tab first.";
    }

    void OnRepair()
    {
        var bus = Bus;
        if (!SaveSystem.IsUnlocked(bus.id)) { Message("Buy this bus first"); return; }
        int spent = SaveSystem.Repair(bus);
        Message(spent > 0 ? $"Repaired for ₹{spent:N0}" : SaveSystem.RepairCost(bus) > 0 ? "Not enough money: drive a trip to earn more" : "Nothing to repair");
        Refresh();
        onChanged?.Invoke();
    }

    void OnUpgrade(UpgradeKind kind)
    {
        var bus = Bus;
        if (!SaveSystem.IsUnlocked(bus.id)) { Message("Buy this bus first"); return; }
        var st = SaveSystem.StateOf(bus.id);
        int lvl = st.Level(kind);
        if (lvl >= BusCatalog.MaxUpgrade) { Message("Already at the highest level"); return; }
        int price = BusCatalog.UpgradeCost(bus, kind, lvl + 1);
        if (SaveSystem.TryUpgrade(bus, kind)) Message($"{BusCatalog.UpgradeNames[(int)kind]} upgraded to level {lvl + 1}");
        else Message($"Need ₹{price - SaveSystem.Data.money:N0} more");
        Refresh();
        onChanged?.Invoke();
    }

    UiKit.Btn Card(Transform parent, int i)
    {
        var bus = BusCatalog.Buses[i];
        var card = UiKit.MakeButton(parent, "", 28, UiKit.Button, () => { index = i; pendingBuy = null; Refresh(); }, -1f, 300f);
        var picture = new GameObject("Picture", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        picture.transform.SetParent(card.button.transform, false);
        UiKit.Place(picture.rectTransform, 0.04f, 0.30f, 0.96f, 0.95f);
        picture.raycastTarget = false;
        if (pictures != null && pictures.TryGetValue(bus.id, out var tex)) picture.texture = tex; else picture.color = new Color(1f, 1f, 1f, 0.05f);
        var n = UiKit.Label(card.button.transform, bus.name.ToUpperInvariant(), 32, TextAnchor.MiddleLeft, Color.white, -1f, true);
        UiKit.Place(n.rectTransform, 0.05f, 0.04f, 0.6f, 0.28f);
        var st = UiKit.Label(card.button.transform, "", 24, TextAnchor.MiddleRight, UiKit.Muted, -1f, true);
        UiKit.Place(st.rectTransform, 0.5f, 0.04f, 0.95f, 0.28f);
        cardStatus.Add(st);
        return card;
    }

    void SpecRow(Transform parent, string name, int i)
    {
        var row = UiKit.Area(parent, "Spec" + i, 0, 0, 1, 1);
        UiKit.Size(row, -1f, i < 3 ? 60f : 44f);
        var l = UiKit.Label(row, name, 24, TextAnchor.MiddleLeft, UiKit.Muted, -1f, true);
        UiKit.Place(l.rectTransform, 0f, i < 3 ? 0.45f : 0f, 0.65f, 1f);
        specValue[i] = UiKit.Label(row, "", 28, TextAnchor.MiddleRight, Color.white, -1f, true);
        UiKit.Place(specValue[i].rectTransform, 0.45f, i < 3 ? 0.45f : 0f, 1f, 1f);
        if (i >= 3) return;
        var track = UiKit.Area(row, "Track", 0f, 0.08f, 1f, 0.30f).gameObject.AddComponent<Image>();
        track.sprite = UiKit.Rounded; track.type = Image.Type.Sliced; track.color = new Color(1f, 1f, 1f, 0.12f);
        specFill[i] = UiKit.Area(track.transform, "Fill", 0f, 0f, 0.5f, 1f).gameObject.AddComponent<Image>();
        specFill[i].sprite = UiKit.Rounded; specFill[i].type = Image.Type.Sliced; specFill[i].color = UiKit.Selected;
    }

    BusOption Bus => BusCatalog.Buses[index];

    void Refresh()
    {
        var d = SaveSystem.Data;
        var bus = Bus;
        bool owned = SaveSystem.IsUnlocked(bus.id);
        nameText.text = bus.name.ToUpperInvariant();
        classText.text = bus.style + "  •  " + string.Join(" / ", bus.services);
        priceText.text = owned ? (bus.id == SessionConfig.BusId ? "IN SERVICE" : "OWNED") : $"PRICE  ₹{bus.price:N0}   •   WALLET  ₹{d.money:N0}";
        float top = 105f * bus.speedScale, comfort = Mathf.Clamp01(1.15f - bus.cabinNoise);
        Spec(0, top / 120f, $"{top:0} km/h");
        Spec(1, bus.torqueScale / 1.3f, bus.torqueScale >= 1.15f ? "Strong" : bus.torqueScale >= 1.0f ? "Good" : "Gentle");
        Spec(2, comfort, comfort > 0.6f ? "AC" : comfort > 0.35f ? "Semi-luxury" : "Basic");
        specValue[3].text = bus.seats.ToString();
        specValue[4].text = "₹" + FareTable.Service(bus.fareId).ratePerStage.ToString("0.00");

        if (owned)
        {
            bool inUse = bus.id == SessionConfig.BusId;
            actionButton.text.text = inUse ? "SELECTED" : "DRIVE THIS BUS";
            actionButton.Paint(inUse ? UiKit.Go : UiKit.Selected);
        }
        else
        {
            actionButton.text.text = pendingBuy == bus.id ? $"TAP AGAIN TO BUY ₹{bus.price:N0}"
                : d.money >= bus.price ? $"UNLOCK  ₹{bus.price:N0}" : $"NEED ₹{bus.price - d.money:N0} MORE";
            actionButton.Paint(d.money >= bus.price ? UiKit.Selected : UiKit.Button);
        }

        detailsCol.gameObject.SetActive(!workshop);
        workshopCol.gameObject.SetActive(workshop);
        detailsTab.Paint(workshop ? UiKit.Button : UiKit.Selected);
        workshopTab.Paint(workshop ? UiKit.Selected : UiKit.Button);
        RefreshWorkshop(bus, owned);

        for (int i = 0; i < cards.Count; i++)
        {
            var b = BusCatalog.Buses[i];
            bool own = SaveSystem.IsUnlocked(b.id);
            cards[i].Paint(i == index ? new Color(1f, 0.72f, 0.05f, 0.30f) : UiKit.Button);
            float cond = SaveSystem.StateOf(b.id).condition;
            cardStatus[i].text = (b.id == SessionConfig.BusId ? "IN SERVICE" : own ? "OWNED" : "₹" + b.price.ToString("N0")) + (own && cond < 99.5f ? $"  {cond:0}%" : "");
            cardStatus[i].color = b.id == SessionConfig.BusId ? UiKit.Go : own ? UiKit.Muted : UiKit.Selected;
        }
        if (backdrop != null)
        {
            backdrop.Show(bus, null);
            viewButton.text.text = backdrop.Current == MenuBackdrop.View.Interior ? "OUTSIDE" : "INSIDE";
            viewButton.Paint(backdrop.Current == MenuBackdrop.View.Interior ? UiKit.Selected : UiKit.Button);
            doorButton.Paint(backdrop.DoorOpen ? UiKit.Selected : UiKit.Button);
            lightsButton.Paint(backdrop.LightsOn ? UiKit.Selected : UiKit.Button);
        }
    }

    void Spec(int i, float fraction, string value)
    {
        specFill[i].rectTransform.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1f);
        specValue[i].text = value;
    }

    void ToggleInterior()
    {
        if (backdrop == null) return;
        backdrop.SetView(backdrop.Current == MenuBackdrop.View.Interior ? MenuBackdrop.View.Garage : MenuBackdrop.View.Interior);
        Refresh();
    }

    void OnAction()
    {
        var bus = Bus;
        if (SaveSystem.IsUnlocked(bus.id))
        {
            SessionConfig.BusId = bus.id;
            SessionConfig.ServiceIndex = 0;
            SaveSystem.Data.lastBus = bus.id;
            SaveSystem.Save();
            Message(bus.name + " is ready for your next trip");
        }
        else if (SaveSystem.Data.money < bus.price) Message($"Earn ₹{bus.price - SaveSystem.Data.money:N0} more on your trips");
        else if (pendingBuy != bus.id) pendingBuy = bus.id;
        else if (SaveSystem.TryUnlock(bus))
        {
            pendingBuy = null;
            SessionConfig.BusId = bus.id;
            SessionConfig.ServiceIndex = 0;
            Message(bus.name + " unlocked!");
        }
        Refresh();
        onChanged?.Invoke();
    }

    void Message(string t) { messageText.text = t; messageTime = 3f; }

    void Update()
    {
        if (messageTime > 0f && (messageTime -= Time.deltaTime) <= 0f) messageText.text = "";
    }

    public void Close()
    {
        if (backdrop != null)
        {
            if (backdrop.DoorOpen) backdrop.ToggleDoor();
            if (backdrop.LightsOn) backdrop.ToggleLights();
            backdrop.SetView(MenuBackdrop.View.Menu);
        }
        onClose?.Invoke();
        Destroy(gameObject);
    }

    /// <summary>Reports finger drags on the empty part of the screen.</summary>
    public class DragArea : MonoBehaviour, IDragHandler
    {
        public Action<Vector2> onDrag;
        public void OnDrag(PointerEventData e) { onDrag?.Invoke(e.delta); }
    }
}
