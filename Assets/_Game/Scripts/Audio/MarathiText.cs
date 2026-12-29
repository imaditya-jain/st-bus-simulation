using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// Builds MSRTC bus-stand style announcements in Marathi (spoken by MarathiVoice) with an English subtitle, e.g.
///   "प्रवाशांचे लक्ष असावे. गाडी संख्या एक सात पाच दोन, नागपूर ते अमरावती, कोंढाळी, तळेगाव मार्गे जाणारी शिवशाही गाडी
///    फलाट क्रमांक एक वर लागली आहे."
/// Bus numbers are read digit by digit, as on the stand loudspeakers. City names are in Devanagari below.
/// Have a native speaker check the wording before recording real voice files (Resources/Announcements/&lt;key&gt;).
/// </summary>
public static class MarathiText
{
    static readonly Dictionary<string, string> Cities = new Dictionary<string, string>
    {
        { "NAGPUR", "नागपूर" }, { "WARDHA", "वर्धा" }, { "AMRAVATI", "अमरावती" }, { "BUTIBORI", "बुटीबोरी" }, { "SELOO", "सेलू" },
        { "KONDHALI", "कोंढाळी" }, { "TALEGAON", "तळेगाव" }, { "PULGAON", "पुलगाव" }, { "DHAMANGAON", "धामणगाव" },
        { "PUNE", "पुणे" }, { "MUMBAI", "मुंबई" }, { "NASHIK", "नाशिक" }, { "KOLHAPUR", "कोल्हापूर" }, { "SATARA", "सातारा" },
        { "SANGLI", "सांगली" }, { "MIRAJ", "मिरज" }, { "SOLAPUR", "सोलापूर" }, { "AKOLA", "अकोला" }, { "YAVATMAL", "यवतमाळ" },
        { "CHANDRAPUR", "चंद्रपूर" }, { "GONDIA", "गोंदिया" }, { "BHANDARA", "भंडारा" }, { "NANDED", "नांदेड" }, { "LATUR", "लातूर" },
        { "JALGAON", "जळगाव" }, { "SAMBHAJINAGAR", "छत्रपती संभाजीनगर" }, { "BULDHANA", "बुलढाणा" }, { "WASHIM", "वाशिम" },
        { "SHIRDI", "शिर्डी" }, { "HINGANGHAT", "हिंगणघाट" }, { "KATOL", "काटोल" }, { "KARANJA", "कारंजा लाड" },
        { "MURTIZAPUR", "मूर्तिजापूर" }, { "BADNERA", "बडनेरा" }, { "UMRED", "उमरेड" }, { "RAMTEK", "रामटेक" },
        { "SAMRUDDHI", "समृद्धी" }, { "ARVI", "आर्वी" }, { "DARYAPUR", "दर्यापूर" }, { "PARATWADA", "परतवाडा" },
        { "KARANJA_GHADGE", "कारंजा घाडगे" }, { "JAM", "जाम" }, { "MANGRULPIR", "मंगरूळपीर" }, { "MANORA", "मानोरा" },
        { "MALEGAON", "मालेगाव" }, { "RISOD", "रिसोड" }, { "MEDSHI", "मेडशी" }, { "CHIKHALDARA", "चिखलदरा" },
        { "LONAVALA", "लोणावळा" }, { "KHOPOLI", "खोपोली" }, { "KHANDALA", "खंडाळा" }, { "TALEGAON_DABHADE", "तळेगाव दाभाडे" },
        { "ACHALPUR", "अचलपूर" }, { "PUSAD", "पुसद" }, { "KHAMGAON", "खामगाव" }, { "GADCHIROLI", "गडचिरोली" },
        { "JALNA", "जालना" }, { "MEHKAR", "मेहकर" }, { "IGATPURI", "इगतपुरी" }, { "THANE", "ठाणे" }, { "KASARA", "कसारा" },
        { "BHIWANDI", "भिवंडी" }, { "KALYAN", "कल्याण" }, { "MURBAD", "मुरबाड" }, { "AHMEDNAGAR", "अहिल्यानगर" }, { "KOPARGAON", "कोपरगाव" },
    };

    static readonly Dictionary<string, string> EnglishNames = new Dictionary<string, string>
    {
        { "KARANJA_GHADGE", "Karanja Ghadge" }, { "KARANJA", "Karanja Lad" }, { "TALEGAON_DABHADE", "Talegaon Dabhade" },
        { "SAMBHAJINAGAR", "Chhatrapati Sambhajinagar" }, { "PUNE", "Pune" },
    };

    public static bool Knows(string id) => Cities.ContainsKey(id.ToUpperInvariant());

    static readonly string[] Digits = { "शून्य", "एक", "दोन", "तीन", "चार", "पाच", "सहा", "सात", "आठ", "नऊ" };
    static readonly string[] SmallNumbers = { "शून्य", "एक", "दोन", "तीन", "चार", "पाच", "सहा", "सात", "आठ", "नऊ", "दहा", "अकरा", "बारा" };

    /// <summary>Where buses from each stand go (for the other buses announced while you wait at a stand).</summary>
    static readonly Dictionary<string, (string to, string[] via)[]> StandRoutes = new Dictionary<string, (string, string[])[]>
    {
        { "NAGPUR", new[] { ("PUNE", new[] { "AMRAVATI", "AKOLA", "SAMBHAJINAGAR" }), ("CHANDRAPUR", new[] { "UMRED" }), ("BHANDARA", new string[0]),
                            ("YAVATMAL", new[] { "WARDHA" }), ("GONDIA", new[] { "BHANDARA" }), ("RAMTEK", new string[0]), ("SHIRDI", new[] { "SAMRUDDHI" }),
                            ("KATOL", new string[0]), ("NANDED", new[] { "WARDHA", "YAVATMAL" }) } },
        { "WARDHA", new[] { ("NAGPUR", new[] { "SELOO", "BUTIBORI" }), ("YAVATMAL", new string[0]), ("CHANDRAPUR", new[] { "HINGANGHAT" }),
                            ("ARVI", new string[0]), ("PUNE", new[] { "AMRAVATI", "AKOLA" }), ("HINGANGHAT", new string[0]) } },
        { "HINGANGHAT", new[] { ("NAGPUR", new[] { "JAM", "BUTIBORI" }), ("WARDHA", new string[0]), ("CHANDRAPUR", new string[0]), ("YAVATMAL", new string[0]) } },
        { "AKOLA", new[] { ("AMRAVATI", new[] { "MURTIZAPUR" }), ("WASHIM", new[] { "MEDSHI", "MALEGAON" }), ("PUNE", new[] { "SAMBHAJINAGAR" }), ("BULDHANA", new[] { "KHAMGAON" }) } },
        { "WASHIM", new[] { ("AKOLA", new[] { "MALEGAON" }), ("KARANJA", new[] { "MANGRULPIR" }), ("RISOD", new string[0]), ("PUSAD", new string[0]), ("PUNE", new[] { "SAMBHAJINAGAR" }) } },
        { "KARANJA", new[] { ("WASHIM", new[] { "MANGRULPIR" }), ("MANORA", new string[0]), ("AMRAVATI", new string[0]), ("AKOLA", new string[0]) } },
        { "RISOD", new[] { ("WASHIM", new string[0]), ("MALEGAON", new string[0]) } },
        { "MANORA", new[] { ("KARANJA", new string[0]), ("WASHIM", new[] { "MANGRULPIR" }) } },
        { "CHIKHALDARA", new[] { ("AMRAVATI", new[] { "PARATWADA" }), ("PARATWADA", new string[0]) } },
        { "PUNE", new[] { ("MUMBAI", new[] { "LONAVALA" }), ("KHOPOLI", new[] { "LONAVALA" }), ("SATARA", new string[0]), ("NASHIK", new string[0]), ("KOLHAPUR", new[] { "SATARA" }) } },
        { "KHOPOLI", new[] { ("PUNE", new[] { "LONAVALA" }), ("MUMBAI", new string[0]) } },
        { "AMRAVATI", new[] { ("NAGPUR", new[] { "TALEGAON", "KONDHALI" }), ("AKOLA", new[] { "MURTIZAPUR" }), ("PARATWADA", new string[0]),
                              ("YAVATMAL", new[] { "BADNERA" }), ("DARYAPUR", new string[0]), ("PUNE", new[] { "AKOLA", "SAMBHAJINAGAR" }),
                              ("MUMBAI", new[] { "AKOLA", "NASHIK" }) } },
    };

    public static string City(string id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        return Cities.TryGetValue(id.ToUpperInvariant(), out var m) ? m : id;
    }

    public static string English(string id) =>
        string.IsNullOrEmpty(id) ? "" : EnglishNames.TryGetValue(id, out var e) ? e : char.ToUpperInvariant(id[0]) + id.Substring(1).ToLowerInvariant();

    /// <summary>"1752" -> "एक सात पाच दोन".</summary>
    public static string DigitWords(int number)
    {
        var sb = new StringBuilder();
        foreach (char c in number.ToString())
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(Digits[c - '0']);
        }
        return sb.ToString();
    }

    public static string Number(int n) => n >= 0 && n < SmallNumbers.Length ? SmallNumbers[n] : DigitWords(n);

    /// <summary>A four-digit service number that stays the same for a route and bus type.</summary>
    public static int BusNumber(string routeId, string busId)
    {
        unchecked
        {
            int h = 17;
            foreach (char c in routeId + "/" + busId) h = h * 31 + c;
            return 1000 + Mathf.Abs(h % 9000);
        }
    }

    public static string BusType(string busId)
    {
        switch (busId)
        {
            case "lalpari": return "लालपरी";
            case "hirkani": return "हिरकणी";
            case "shivshahi": return "शिवशाही";
            case "shivai": return "शिवाई";
            case "shayanyaan": return "शयनयान";
            case "shivneri": return "शिवनेरी";
            default: return "";
        }
    }

    static string Via(string[] via, bool marathi)
    {
        if (via == null || via.Length == 0) return "";
        var parts = new List<string>();
        foreach (var v in via) parts.Add(marathi ? City(v) : English(v));
        return marathi ? ", " + string.Join(", ", parts) + " मार्गे" : " via " + string.Join(", ", parts);
    }

    /// <summary>Your bus at the stand, e.g. "गाडी संख्या एक सात पाच दोन, नागपूर ते अमरावती, कोंढाळी, तळेगाव मार्गे जाणारी ... फलाट क्रमांक एक वर लागली आहे."</summary>
    public static (string marathi, string english) Departure(int number, string from, string to, string[] via, string busId, int platform)
    {
        string type = BusType(busId);
        string m = $"प्रवाशांचे लक्ष असावे. गाडी संख्या {DigitWords(number)}, {City(from)} ते {City(to)}{Via(via, true)} जाणारी {type} गाडी" +
                   (platform > 0 ? $" फलाट क्रमांक {Number(platform)} वर लागली आहे." : " लवकरच सुटत आहे.") +
                   " प्रवाशांनी आपापल्या जागी बसावे.";
        string e = $"Attention please. Bus number {number}, {English(from)} to {English(to)}{Via(via, false)}" +
                   (platform > 0 ? $", is at platform number {platform}." : ", will leave shortly.") + " Passengers, please take your seats.";
        return (m, e);
    }

    /// <summary>Another bus at the stand (heard while you wait): standing at a platform, leaving, or arriving soon.</summary>
    public static (string marathi, string english) OtherBus(string standId, System.Random rnd)
    {
        if (!StandRoutes.TryGetValue(standId, out var list)) list = StandRoutes["NAGPUR"];
        var (to, via) = list[rnd.Next(list.Length)];
        int number = 1000 + rnd.Next(9000), platform = 2 + rnd.Next(7);
        int kind = rnd.Next(3);
        string from = City(standId), fromE = English(standId);
        if (kind == 0)
            return ($"गाडी संख्या {DigitWords(number)}, {from} ते {City(to)}{Via(via, true)} जाणारी गाडी फलाट क्रमांक {Number(platform)} वर लागली आहे.",
                    $"Bus number {number}, {fromE} to {English(to)}{Via(via, false)}, is at platform {platform}.");
        if (kind == 1)
            return ($"{from} ते {City(to)} जाणारी गाडी संख्या {DigitWords(number)} फलाट क्रमांक {Number(platform)} वरून थोड्याच वेळात सुटेल.",
                    $"Bus number {number}, {fromE} to {English(to)}, will leave from platform {platform} shortly.");
        return ($"{City(to)} हून येणारी गाडी संख्या {DigitWords(number)} थोड्याच वेळात फलाट क्रमांक {Number(platform)} वर येत आहे.",
                $"Bus number {number} from {English(to)} is arriving at platform {platform} shortly.");
    }

    public static (string marathi, string english) NextStop(string id) =>
        ($"पुढील थांबा {City(id)}.", $"Next stop: {English(id)}.");

    public static (string marathi, string english) Arrive(string id, bool terminal) => terminal
        ? ($"आपण {City(id)} बसस्थानकावर पोहोचलो आहोत. कृपया आपले सामान घेऊन उतरावे. धन्यवाद.",
           $"We have reached {English(id)} bus stand. Please take your belongings. Thank you.")
        : ($"{City(id)} आले आहे. उतरणाऱ्या प्रवाशांनी तयार राहावे.",
           $"We have reached {English(id)}. Passengers getting off, please get ready.");

    public static (string marathi, string english) Welcome() =>
        ("महाराष्ट्र राज्य मार्ग परिवहन महामंडळाच्या बसमध्ये आपले स्वागत आहे.", "Welcome aboard the Maharashtra State Road Transport bus.");
}
