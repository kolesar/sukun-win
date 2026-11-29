namespace Sukun.Core.Prayer;

/// <summary>
/// Offline coordinates for the official Vaktija.ba catalog, matched from the public Vaktija.eu
/// European catalog. Vaktija.ba itself only publishes names and ids; these coordinates keep the
/// location editor truthful, and let the offline astronomical fallback use the selected city.
/// </summary>
public static class BiHLocationCatalog
{
    private static readonly Dictionary<string, (double Latitude, double Longitude)> ByNormalizedName = new(StringComparer.Ordinal)
    {
        ["banovići"] = (44.4086, 18.5389),
        ["banja luka"] = (44.7722, 17.1910),
        ["bihać"] = (44.8169, 15.8700),
        ["bijeljina"] = (44.7575, 19.2144),
        ["bileća"] = (42.8758, 18.4297),
        ["bosanski brod"] = (45.1333, 18.0000),
        ["bosanska dubica"] = (45.0769, 16.8097),
        ["bosanska gradiška"] = (45.1500, 17.2500),
        ["bosansko grahovo"] = (44.1744, 16.3650),
        ["bosanska krupa"] = (44.8833, 16.1500),
        ["bosanski novi"] = (45.0333, 16.3667),
        ["bosanski petrovac"] = (44.5558, 16.3658),
        ["bosanski šamac"] = (45.0667, 18.4500),
        ["bratunac"] = (44.1833, 19.3333),
        ["brčko"] = (44.8728, 18.8106),
        ["breza"] = (44.0219, 18.2622),
        ["bugojno"] = (44.0531, 17.4508),
        ["busovača"] = (44.1000, 17.8833),
        ["bužim"] = (45.0536, 16.0325),
        ["cazin"] = (44.9667, 15.9431),
        ["čajniče"] = (43.5567, 19.0722),
        ["čapljina"] = (43.1194, 17.6853),
        ["čelinac"] = (44.7333, 17.3167),
        ["čitluk"] = (43.2333, 17.7000),
        ["derventa"] = (44.9819, 17.9089),
        ["doboj"] = (44.7308, 18.0856),
        ["donji vakuf"] = (44.1436, 17.4000),
        ["drvar"] = (44.3697, 16.3869),
        ["foča"] = (43.5067, 18.7781),
        ["fojnica"] = (43.9608, 17.8953),
        ["gacko"] = (43.1681, 18.5417),
        ["glamoč"] = (44.0475, 16.8506),
        ["goražde"] = (43.6667, 18.9764),
        ["gornji vakuf"] = (43.9392, 17.5908),
        ["gračanica"] = (44.7033, 18.3125),
        ["gradačac"] = (44.8792, 18.4253),
        ["grude"] = (43.3833, 17.3833),
        ["hadžići"] = (43.8219, 18.2050),
        ["han-pijesak"] = (44.0667, 18.9500),
        ["hlivno"] = (43.8269, 17.0075),
        ["ilijaš"] = (43.9519, 18.2736),
        ["jablanica"] = (43.6597, 17.7594),
        ["jajce"] = (44.3394, 17.2697),
        ["kakanj"] = (44.1286, 18.1144),
        ["kalesija"] = (44.4500, 18.8667),
        ["kalinovik"] = (43.5019, 18.4431),
        ["kiseljak"] = (43.9422, 18.0767),
        ["kladanj"] = (44.2233, 18.6917),
        ["ključ"] = (44.5333, 16.7833),
        ["konjic"] = (43.6514, 17.9600),
        ["kotor-varoš"] = (44.6167, 17.3667),
        ["kreševo"] = (43.8833, 18.0500),
        ["kupres"] = (43.9833, 17.3000),
        ["laktaši"] = (44.9000, 17.3000),
        ["lopare"] = (44.6333, 18.8500),
        ["lukavac"] = (44.5397, 18.5244),
        ["ljubinje"] = (42.9500, 18.0833),
        ["ljubuški"] = (43.1983, 17.5453),
        ["maglaj"] = (44.5497, 18.0997),
        ["modriča"] = (44.9558, 18.3028),
        ["mostar"] = (43.3438, 17.8078),
        ["mrkonjić-grad"] = (44.4167, 17.0833),
        ["neum"] = (42.9231, 17.6167),
        ["nevesinje"] = (43.2581, 18.1133),
        ["novi travnik"] = (44.1667, 17.6500),
        ["odžak"] = (45.0000, 18.3333),
        ["olovo"] = (44.1297, 18.5806),
        ["orašje"] = (45.0333, 18.7000),
        ["pale"] = (43.8167, 18.5667),
        ["posušje"] = (43.4728, 17.3286),
        ["prijedor"] = (44.9800, 16.7133),
        ["prnjavor"] = (44.8667, 17.6500),
        ["prozor"] = (43.8167, 17.6000),
        ["rogatica"] = (43.8000, 19.0033),
        ["rudo"] = (43.6167, 19.3667),
        ["sanski most"] = (44.7658, 16.6647),
        ["sarajevo"] = (43.8563, 18.4131),
        ["skender-vakuf"] = (44.4667, 17.5500),
        ["sokolac"] = (43.9333, 18.7833),
        ["srbac"] = (45.1000, 17.5333),
        ["srebrenica"] = (44.1042, 19.2981),
        ["srebrenik"] = (44.7083, 18.4917),
        ["stolac"] = (43.0842, 17.9597),
        ["šekovići"] = (44.2833, 18.8500),
        ["šipovo"] = (44.2833, 17.0833),
        ["široki brijeg"] = (43.3833, 17.5833),
        ["teslić"] = (44.6083, 17.8611),
        ["tešanj"] = (44.6103, 17.9833),
        ["tomislav-grad"] = (43.7269, 17.2250),
        ["travnik"] = (44.2269, 17.6656),
        ["trebinje"] = (42.7111, 18.3436),
        ["trnovo"] = (43.6667, 18.4500),
        ["tuzla"] = (44.5384, 18.6763),
        ["ugljevik"] = (44.6833, 19.0167),
        ["vareš"] = (44.1611, 18.3289),
        ["velika kladuša"] = (45.1833, 15.8000),
        ["visoko"] = (44.0000, 18.1833),
        ["višegrad"] = (43.7856, 19.2933),
        ["vitez"] = (44.1500, 17.7833),
        ["vlasenica"] = (44.1833, 18.9500),
        ["zavidovići"] = (44.4481, 18.1500),
        ["zenica"] = (44.2036, 17.9078),
        ["zvornik"] = (44.3831, 19.1019),
        ["žepa"] = (43.9535, 19.1327),
        ["žepče"] = (44.4286, 18.0328),
        ["živinice"] = (44.4500, 18.6500),
        ["bijelo polje"] = (43.0386, 19.7461),
        ["gusinje"] = (42.5637, 19.8330),
        ["nova varoš"] = (43.4597, 19.8231),
        ["novi pazar"] = (43.1367, 20.5122),
        ["plav"] = (42.5967, 19.9419),
        ["pljevlja"] = (43.3572, 19.3592),
        ["priboj"] = (43.5842, 19.5244),
        ["prijepolje"] = (43.3867, 19.6461),
        ["rožaje"] = (42.8397, 20.1667),
        ["sjenica"] = (43.2722, 20.0017),
        ["tutin"] = (42.9917, 20.3333),
    };

    static BiHLocationCatalog()
    {
        var normalized = new Dictionary<string, (double Latitude, double Longitude)>(StringComparer.Ordinal);
        foreach (var pair in ByNormalizedName)
        {
            normalized[CitySearch.Normalize(pair.Key)] = pair.Value;
        }
        ByNormalizedName = normalized;
    }

    /// <summary>Resolves a Vaktija.ba city name ("Å iroki Brijeg", "Siroki Brijeg", "BIHAÄ†") to coordinates.</summary>
    public static bool TryGetCoordinates(string cityName, out double latitude, out double longitude)
    {
        if (ByNormalizedName.TryGetValue(CitySearch.Normalize(cityName), out var coordinates))
        {
            latitude = coordinates.Latitude;
            longitude = coordinates.Longitude;
            return true;
        }
        latitude = 0;
        longitude = 0;
        return false;
    }
}