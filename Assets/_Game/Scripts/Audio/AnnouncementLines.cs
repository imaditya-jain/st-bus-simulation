using System.Collections.Generic;

/// <summary>
/// Every announcement line: file key, Marathi text (what you record) and the English subtitle shown on screen.
/// Recordings go in Assets/_Game/Resources/Announcements/<key>.wav (or .ogg/.mp3). Missing keys fall back to chime + subtitle.
/// The Marathi is a draft: have a native speaker check wording before you record.
/// </summary>
public static class AnnouncementLines
{
    public struct Line { public string key, marathi, english; }

    public static readonly Line[] All =
    {
        new Line { key = "welcome", marathi = "महाराष्ट्र राज्य मार्ग परिवहन महामंडळाच्या बसमध्ये आपले स्वागत आहे.", english = "Welcome aboard the Maharashtra State Road Transport bus." },
        new Line { key = "platform_1", marathi = "ही बस फलाट क्रमांक एक वर उभी आहे.", english = "This bus is at platform number one." },
        new Line { key = "platform_2", marathi = "ही बस फलाट क्रमांक दोन वर उभी आहे.", english = "This bus is at platform number two." },
        new Line { key = "platform_3", marathi = "ही बस फलाट क्रमांक तीन वर उभी आहे.", english = "This bus is at platform number three." },
        new Line { key = "platform_4", marathi = "ही बस फलाट क्रमांक चार वर उभी आहे.", english = "This bus is at platform number four." },
        new Line { key = "depart_wardha", marathi = "वर्धा कडे जाणारी बस लवकरच सुटत आहे. प्रवाशांनी कृपया आपापल्या जागी बसावे.", english = "The bus to Wardha will leave shortly. Passengers, please take your seats." },
        new Line { key = "depart_nagpur", marathi = "नागपूर कडे जाणारी बस लवकरच सुटत आहे. प्रवाशांनी कृपया आपापल्या जागी बसावे.", english = "The bus to Nagpur will leave shortly. Passengers, please take your seats." },
        new Line { key = "next_nagpur", marathi = "पुढील थांबा नागपूर.", english = "Next stop: Nagpur." },
        new Line { key = "next_village", marathi = "पुढील थांबा, गावातील थांबा.", english = "Next stop: the village stop." },
        new Line { key = "next_seloo", marathi = "पुढील थांबा सेलू.", english = "Next stop: Seloo." },
        new Line { key = "arrive_seloo", marathi = "सेलू आले आहे. उतरणाऱ्या प्रवाशांनी कृपया तयार राहावे.", english = "We have reached Seloo. Passengers getting off, please get ready." },
        new Line { key = "next_karanja", marathi = "पुढील थांबा कारंजा.", english = "Next stop: Karanja." },
        new Line { key = "arrive_karanja", marathi = "कारंजा आले आहे. उतरणाऱ्या प्रवाशांनी कृपया तयार राहावे.", english = "We have reached Karanja. Passengers getting off, please get ready." },
        new Line { key = "next_butibori", marathi = "पुढील थांबा बुटीबोरी.", english = "Next stop: Butibori." },
        new Line { key = "arrive_butibori", marathi = "बुटीबोरी आले आहे. उतरणाऱ्या प्रवाशांनी कृपया तयार राहावे.", english = "We have reached Butibori. Passengers getting off, please get ready." },
        new Line { key = "next_wardha", marathi = "पुढील थांबा वर्धा.", english = "Next stop: Wardha." },
        new Line { key = "arrive_village", marathi = "गावातील थांबा आला आहे. उतरणाऱ्या प्रवाशांनी कृपया तयार राहावे.", english = "We have reached the village stop. Passengers getting off, please get ready." },
        new Line { key = "arrive_wardha", marathi = "आपण वर्धा बसस्थानकावर पोहोचलो आहोत. कृपया आपले सामान घेऊन उतरावे. धन्यवाद.", english = "We have reached Wardha bus stand. Please take your belongings and get off. Thank you." },
        new Line { key = "arrive_nagpur", marathi = "आपण नागपूर गणेशपेठ बसस्थानकावर पोहोचलो आहोत. कृपया आपले सामान घेऊन उतरावे. धन्यवाद.", english = "We have reached Nagpur Ganeshpeth bus stand. Please take your belongings and get off. Thank you." },
        new Line { key = "depart_amravati", marathi = "अमरावती कडे जाणारी बस लवकरच सुटत आहे. प्रवाशांनी कृपया आपापल्या जागी बसावे.", english = "The bus to Amravati will leave shortly. Passengers, please take your seats." },
        new Line { key = "next_kondhali", marathi = "पुढील थांबा कोंढाळी.", english = "Next stop: Kondhali." },
        new Line { key = "next_talegaon", marathi = "पुढील थांबा तळेगाव.", english = "Next stop: Talegaon." },
        new Line { key = "next_amravati", marathi = "पुढील थांबा अमरावती.", english = "Next stop: Amravati." },
        new Line { key = "arrive_kondhali", marathi = "कोंढाळी आले आहे. उतरणाऱ्या प्रवाशांनी कृपया तयार राहावे.", english = "We have reached Kondhali. Passengers getting off, please get ready." },
        new Line { key = "arrive_talegaon", marathi = "तळेगाव आले आहे. उतरणाऱ्या प्रवाशांनी कृपया तयार राहावे.", english = "We have reached Talegaon. Passengers getting off, please get ready." },
        new Line { key = "arrive_amravati", marathi = "आपण अमरावती बसस्थानकावर पोहोचलो आहोत. कृपया आपले सामान घेऊन उतरावे. धन्यवाद.", english = "We have reached Amravati bus stand. Please take your belongings and get off. Thank you." },
        new Line { key = "next_pulgaon", marathi = "पुढील थांबा पुलगाव.", english = "Next stop: Pulgaon." },
        new Line { key = "next_dhamangaon", marathi = "पुढील थांबा धामणगाव.", english = "Next stop: Dhamangaon." },
        new Line { key = "arrive_pulgaon", marathi = "पुलगाव आले आहे. उतरणाऱ्या प्रवाशांनी कृपया तयार राहावे.", english = "We have reached Pulgaon. Passengers getting off, please get ready." },
        new Line { key = "arrive_dhamangaon", marathi = "धामणगाव आले आहे. उतरणाऱ्या प्रवाशांनी कृपया तयार राहावे.", english = "We have reached Dhamangaon. Passengers getting off, please get ready." },
    };

    static Dictionary<string, Line> map;

    public static bool TryGet(string key, out Line line)
    {
        if (map == null) { map = new Dictionary<string, Line>(); foreach (var l in All) map[l.key] = l; }
        return map.TryGetValue(key, out line);
    }
}
