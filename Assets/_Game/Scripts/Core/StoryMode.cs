using UnityEngine;

/// <summary>
/// STORY MODE - "Lalpari". Sameer Jadhav, whose late father drove the Nagpur - Wardha Lalpari for thirty years, joins MSRTC's
/// Ganeshpeth depot. A private operator, Royal Travels (Bhosale), is undercutting ST and pulling strings to take the route
/// permits; the depot's future rides on how Sameer drives. Six chapters over the real roads of the game: each sets the
/// route, the bus, the hour and the weather, puts its story missions on (TripMissions), tells its story through the
/// people on the bus and the depot radio (StoryDirector), and is won by its goals; a win opens the next chapter and pays.
/// </summary>
public class StoryChapter
{
    public string id, title, tagline;
    public string route, bus;
    public int time, weather;                     // SessionConfig.TimeOfDay / Weather
    public string[] missions = new string[0];     // duty missions (title starts) the chapter puts on
    public bool needOnTime = true, needNoCrash = true, needNoFine;
    public int reward;
    public Line[] intro = new Line[0];            // before the trip (the chapter card in the menu)
    public Beat[] beats = new Beat[0];            // on the road, at a share of the way
    public Line[] win = new Line[0], lose = new Line[0];

    public struct Line { public string who, text; public Line(string who, string text) { this.who = who; this.text = text; } }
    public struct Beat { public float at; public string who, text; public Beat(float at, string who, string text) { this.at = at; this.who = who; this.text = text; } }
}

public static class Story
{
    // the people
    const string DM = "KULKARNI SAHEB (DEPOT MANAGER)", Bhau = "SAKHARAM BHAU (CONDUCTOR)", Control = "GANESHPETH CONTROL", Pawar = "INSPECTOR PAWAR",
        Aai = "AAI (ON THE PHONE)", Groom = "GROOM'S FATHER", Bhosale = "BHOSALE (ROYAL TRAVELS)", Police = "POLICE CONTROL";

    static StoryChapter.Line L(string who, string text) => new StoryChapter.Line(who, text);
    static StoryChapter.Beat B(float at, string who, string text) => new StoryChapter.Beat(at, who, text);

    public static readonly StoryChapter[] Chapters =
    {
        new StoryChapter
        {
            id = "pehli_duty", title = "1. PEHLI DUTY", tagline = "First duty: Nagpur to Wardha, the route your father drove",
            route = "nagpur_wardha", bus = "lalpari", time = 0, weather = 0, reward = 1500, needNoFine = true,
            missions = new[] { "ON TIME TO ", "CLEAN RECORD", "POLICE NAKABANDI" },
            intro = new[]
            {
                L(DM, "Sameer Jadhav. Your father drove the Nagpur - Wardha Lalpari for thirty years without one complaint."),
                L(DM, "Today that route is yours. Wardha by the timetable, no fines, not one scratch. The whole depot is watching."),
                L(Bhau, "Arre, don't look so scared, beta. Keep left, stop at every stand and the passengers will bless you."),
            },
            beats = new[]
            {
                B(0.01f, Bhau, "Ticket machine ready, door shut. Chalo - Ganpati Bappa Morya!"),
                B(0.12f, Aai, "Sameer, eat your dabba on time. And drive slowly, like Baba did."),
                B(0.28f, Control, "Ganeshpeth control to 5150: police nakabandi on your road today. Stop for the check."),
                B(0.52f, Bhau, "Your father stopped at the Seloo chai tapri every single day. Old Gopal still asks about him."),
                B(0.70f, Bhau, "See that white bus behind us? Royal Travels. Copying our timings, stealing our passengers."),
                B(0.88f, Bhau, "Wardha is close. Gently now - people remember a smooth arrival."),
            },
            win = new[]
            {
                L(DM, "On time and a clean record on your very first duty. Your father would be proud, Sameer."),
                L(Bhau, "Tomorrow they give you the Amravati run. And watch out - Royal Travels has started asking about you."),
            },
            lose = new[] { L(DM, "Not good enough, Jadhav. The route deserves better. Again tomorrow.") },
        },
        new StoryChapter
        {
            id = "varat", title = "2. VARAT", tagline = "A wedding party to Amravati before the muhurta",
            route = "nagpur_amravati", bus = "lalpari", time = 1, weather = 0, reward = 2200,
            missions = new[] { "VARAT (WEDDING PARTY)", "ON TIME TO " },
            intro = new[]
            {
                L(DM, "A varat from the villages on the Amravati road booked an ST bus - not Royal Travels. Bhosale is furious."),
                L(Bhau, "The muhurta is at sunset. If the groom misses it, the whole village will blame ST for a hundred years."),
                L(DM, "No racing, no shortcuts. Get them there safe and on time and the bookings are ours for good."),
            },
            beats = new[]
            {
                B(0.02f, Bhau, "Pick up the varat at their village stop - dhol, band and all. Gently over the humps!"),
                B(0.2f, Control, "Royal Travels bus reported racing ahead on NH 53. Don't race them, 5150. Drive our way."),
                B(0.4f, Bhau, "The dhol is going in the back! The groom's mama says go faster. Ignore him, beta."),
                B(0.62f, Groom, "Driver saheb, the bride's family has called eleven times. Will we make it?"),
                B(0.85f, Control, "Amravati stand: a platform kept free for you. Bring them in."),
            },
            win = new[]
            {
                L(Groom, "On time for the muhurta! Driver saheb, you will eat at the wedding. ST is ours forever!"),
                L(DM, "Bhosale lost that booking in front of the whole district. He will not forget it. Neither will I."),
            },
            lose = new[] { L(DM, "The varat arrived late and angry. Royal Travels is already telling everyone ST cannot be trusted.") },
        },
        new StoryChapter
        {
            id = "raat", title = "3. RAATRANI", tagline = "The night bus in the rain - and a passenger who cannot wait",
            route = "wardha_amravati", bus = "lalpari", time = 3, weather = 1, reward = 2600, needOnTime = false,
            missions = new[] { "MEDICAL EMERGENCY", "NIGHT DUTY", "MONSOON CARE" },
            intro = new[]
            {
                L(DM, "The night bus to Amravati. Rain all the way, wipers on, dip your lights for the trucks."),
                L(Bhau, "A full bus tonight - families going home, a lady going to her mother's for her first baby."),
            },
            beats = new[]
            {
                B(0.02f, Bhau, "Wipers on, beta. Slow on the wet road. The trucks at night do not care about anyone."),
                B(0.3f, Aai, "It is raining in Wardha too. Call me when you reach. I will not sleep until then."),
                B(0.5f, Bhau, "Sameer! The lady in the third row - her pains have started. Hazard lights on, we need the hospital!"),
                B(0.7f, Bhau, "Breathe, tai, breathe. Driver saheb is the best on the depot. We are close."),
                B(0.9f, Control, "Ambulance waiting at the next stand. Well driven, 5150."),
            },
            win = new[]
            {
                L(Bhau, "A baby girl! Born ten minutes after we reached. They want to name her after the bus - Laxmi."),
                L(DM, "The newspapers are calling it 'the ST that saved a life'. Bhosale is not smiling today."),
            },
            lose = new[] { L(Bhau, "We were too late, beta, or too rough. Mother and child are safe, thank God, but the doctor scolded us.") },
        },
        new StoryChapter
        {
            id = "samruddhi", title = "4. SAMRUDDHI", tagline = "The expressway in a Shivshahi - and an inspector watching",
            route = "nagpur_wardha_samruddhi", bus = "shivshahi", time = 0, weather = 0, reward = 3000, needNoFine = true,
            missions = new[] { "ON TIME TO ", "CLEAN RECORD", "DIESEL SAVER" },
            intro = new[]
            {
                L(DM, "Royal Travels complained to the RTO: they say ST drivers race on the Samruddhi. An inspector rides with you today."),
                L(Pawar, "Inspector Pawar, flying squad. I will be in the front seat with a stopwatch. 80 means 80, Jadhav."),
                L(Bhau, "The AC Shivshahi! Soft seats, quiet engine. Smooth like butter, beta - smooth."),
            },
            beats = new[]
            {
                B(0.02f, Pawar, "Toll plaza at the entry. FASTag lane. Slow down for the boom, please."),
                B(0.3f, Pawar, "Steady at 80. Good. Bhosale's buses were clocked at 110 here last week."),
                B(0.55f, Control, "Diesel prices up again. The depot is counting every litre - easy on the pedal."),
                B(0.8f, Pawar, "Exit toll ahead. I have seen enough, Jadhav. You drive like a government servant should."),
            },
            win = new[]
            {
                L(Pawar, "My report says: speed in limit, no fines, fuel well used. The complaint is rejected."),
                L(DM, "And Pawar told me something else: Royal Travels' permits may be forged. Keep this quiet."),
            },
            lose = new[] { L(Pawar, "I am sorry, Jadhav. My report cannot say what you did not do. Royal Travels wins this round.") },
        },
        new StoryChapter
        {
            id = "melghat", title = "5. MELGHAT", tagline = "Up the ghat to Chikhaldara in the monsoon - where no private bus will go",
            route = "amravati_chikhaldara", bus = "hirkani", time = 2, weather = 1, reward = 3200,
            missions = new[] { "MONSOON CARE", "ON TIME TO " },
            intro = new[]
            {
                L(DM, "Royal Travels cancelled the Chikhaldara run - 'not profitable in the monsoon'. The Melghat villages have nobody else."),
                L(Bhau, "Hairpin bends, rain, fog, and the forest on both sides. ST never stops, beta. Not on this road."),
            },
            beats = new[]
            {
                B(0.03f, Bhau, "Low gear on the climb, horn before every blind bend. The villagers know our horn."),
                B(0.35f, Control, "Rain warning for Melghat. Under 50 all the way, 5150."),
                B(0.6f, Bhau, "Look at them waiting in the rain at the village stop. For them, this bus is the whole world."),
                B(0.85f, Bhau, "Chikhaldara! Up in the clouds. Your father used to say: the ghat teaches patience."),
            },
            win = new[]
            {
                L(DM, "The gram panchayats of Melghat have written to Mumbai about you. The Divisional Controller wants to meet you."),
                L(Bhau, "One last duty, they say. The Khandala ghat, in the Shivneri. The DC himself will ride."),
            },
            lose = new[] { L(Bhau, "We made it, but late and shaken. The villagers are kind - but the DC will hear of it.") },
        },
        new StoryChapter
        {
            id = "khandala", title = "6. KHANDALA", tagline = "The Shivneri down the Khandala ghat at night - the depot's future on the line",
            route = "pune_khopoli", bus = "shivneri", time = 3, weather = 0, reward = 5000, needNoFine = true,
            missions = new[] { "NIGHT DUTY", "CLEAN RECORD", "POLICE NAKABANDI", "ON TIME TO " },
            intro = new[]
            {
                L(DM, "Tonight decides it: the Divisional Controller rides your Shivneri down the Khandala ghat. If it goes well, the route permits stay with ST."),
                L(Police, "And Sameer - the police have a nakabandi on the old highway tonight. Inspector Pawar asked for it. Stop for them."),
                L(Bhau, "Your father drove this ghat once, in 1998, in a storm. Tonight is clear. Make him proud."),
            },
            beats = new[]
            {
                B(0.02f, Bhau, "Pune behind us. Dip the lights for the trucks coming up the ghat."),
                B(0.25f, Police, "Nakabandi ahead. Every bus is being checked tonight. Every single one."),
                B(0.45f, Police, "The Royal Travels bus behind you has been stopped. Forged permits, overloaded, no insurance. Bhosale is in custody."),
                B(0.65f, Bhau, "Did you hear that, beta? Thirty years your father fought them with honest driving. Tonight you finished it."),
                B(0.88f, Control, "Khopoli stand ready. The DC is smiling - I have never seen that before."),
            },
            win = new[]
            {
                L(DM, "The permits stay with ST. Ganeshpeth depot stays open. And you are now Senior Driver Sameer Jadhav."),
                L(Aai, "Baba's photo is garlanded tonight. Come home soon, Sameer. Drive slowly."),
            },
            lose = new[] { L(DM, "The DC was not convinced. The permits hearing is next month - we will have to try again.") },
        },
    };

    public static StoryChapter Get(int i) => i >= 0 && i < Chapters.Length ? Chapters[i] : null;

    /// <summary>Chapters finished so far (the next one is open).</summary>
    public static int Done => Mathf.Clamp(SaveSystem.Data.storyDone, 0, Chapters.Length);

    /// <summary>Sets up the trip for a chapter (route, bus, hour, weather) and marks it as the one being played.</summary>
    public static void Prepare(int i)
    {
        var c = Get(i);
        if (c == null) return;
        SessionConfig.Mode = SessionConfig.PlayMode.Story;
        SessionConfig.Chapter = i;
        SessionConfig.RouteId = c.route; SessionConfig.JourneyLegs = null;
        SessionConfig.BusId = c.bus; SessionConfig.ServiceIndex = 0;
        SessionConfig.TimeOfDay = c.time; SessionConfig.Weather = c.weather;
    }
}
