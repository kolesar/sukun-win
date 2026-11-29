using Sukun.Core.Prayer;

namespace Sukun.Tests;

/// <summary>
/// Guards the city search against the scripts and diacritics users actually type: Bosnian/Croatian
/// ć/č/š/ž/đ, German umlauts, Scandinavian ø/å, Turkish ğ/ı, Polish ł, and Romanian ș/ț.
/// </summary>
public static class CitySearchTests
{
    [Test]
    public static void Normalization_Folds_Balkan_And_European_Letters()
    {
        var cases = new (string Input, string Expected)[]
        {
            ("Bihać", "bihac"),
            ("Bihac", "bihac"),
            ("Široki Brijeg", "siroki brijeg"),
            ("SIROKI-BRIJEG", "siroki brijeg"),
            ("Žepče", "zepce"),
            ("Tešanj", "tesanj"),
            ("Gračanica", "gracanica"),
            ("Goražde", "gorazde"),
            ("Brčko", "brcko"),
            ("Đakovo", "dakovo"),
            ("Łódź", "lodz"),
            ("København", "kobenhavn"),
            ("Malmö", "malmo"),
            ("Göteborg", "goteborg"),
            ("Zürich", "zurich"),
            ("München", "munchen"),
            ("Iğdır", "igdir"),
            ("Ștefănești", "stefanesti"),
            ("Straße", "strasse"),
            ("  Široki   Brijeg  ", "siroki brijeg"),
        };

        foreach (var (input, expected) in cases)
        {
            Assert.Equal(expected, CitySearch.Normalize(input));
        }
    }

    [Test]
    public static void Normalization_Handles_Punctuation_And_Empty_Queries()
    {
        Assert.Equal("banja luka", CitySearch.Normalize("Banja-Luka"));
        Assert.Equal("banja luka", CitySearch.Normalize("Banja_Luka"));
        Assert.Equal("banja luka", CitySearch.Normalize("Banja.Luka"));
        Assert.Equal(string.Empty, CitySearch.Normalize(null));
        Assert.Equal(string.Empty, CitySearch.Normalize("   "));
    }

    [Test]
    public static void VaktijaBa_Fallback_Ids_Match_The_Live_Catalog()
    {
        var locations = VaktijaBaProvider.FallbackLocations;
        Assert.Equal(118, locations.Count);
        Assert.Equal(2, VaktijaBaProvider.SearchLocations(locations, "Bihac").First().Id);
        Assert.Equal(14, VaktijaBaProvider.SearchLocations(locations, "Brcko").First().Id);
        Assert.Equal(86, VaktijaBaProvider.SearchLocations(locations, "Siroki Brijeg").First().Id);
        Assert.Equal(105, VaktijaBaProvider.SearchLocations(locations, "Zepce").First().Id);
        Assert.Equal(88, VaktijaBaProvider.SearchLocations(locations, "Tesanj").First().Id);
        Assert.Equal(77, VaktijaBaProvider.SearchLocations(locations, "Sarajevo").First().Id);
    }

    [Test]
    public static void Legacy_Fallback_Ids_Are_Repaired_By_Name()
    {
        Assert.Equal(2, VaktijaBaProvider.CanonicalLocationId(3, "Biha\u0107"));
        Assert.Equal(14, VaktijaBaProvider.CanonicalLocationId(7, "Br\u010Dko"));
        Assert.Equal(86, VaktijaBaProvider.CanonicalLocationId(3, "\u0160iroki Brijeg"));
        Assert.Equal(99, VaktijaBaProvider.CanonicalLocationId(99, "Unknown place"));
        Assert.Equal(99, VaktijaBaProvider.CanonicalLocationId(99, ""));
    }
    [Test]
    public static void BiH_Coordinates_Are_Available_Offline()
    {
        Assert.True(BiHLocationCatalog.TryGetCoordinates("Biha\u0107", out var bihacLat, out var bihacLon));
        Assert.True(Math.Abs(bihacLat - 44.8169) < 0.001);
        Assert.True(Math.Abs(bihacLon - 15.8700) < 0.001);

        Assert.True(BiHLocationCatalog.TryGetCoordinates("Siroki Brijeg", out var sirokiLat, out var sirokiLon));
        Assert.True(Math.Abs(sirokiLat - 43.3833) < 0.001);
        Assert.True(Math.Abs(sirokiLon - 17.5833) < 0.001);
    }
    [Test]
    public static void VaktijaBa_Fallback_Search_Is_Diacritic_Insensitive()
    {
        var locations = VaktijaBaProvider.FallbackLocations;

        Assert.Equal("Bihać", VaktijaBaProvider.SearchLocations(locations, "bihac").First().Name);
        Assert.Equal("Bihać", VaktijaBaProvider.SearchLocations(locations, "Bihać").First().Name);
        Assert.Equal("Tešanj", VaktijaBaProvider.SearchLocations(locations, "tesanj").First().Name);
        Assert.Equal("Gračanica", VaktijaBaProvider.SearchLocations(locations, "gracanica").First().Name);
        Assert.Equal("Goražde", VaktijaBaProvider.SearchLocations(locations, "gorazde").First().Name);
        Assert.Equal("Brčko", VaktijaBaProvider.SearchLocations(locations, "brcko").First().Name);
        Assert.Equal("Sarajevo", VaktijaBaProvider.SearchLocations(locations, "SARAJEVO").First().Name);
        Assert.Equal("Tomislav-Grad", VaktijaBaProvider.SearchLocations(locations, "Tomislavgrad").First().Name);
        Assert.Equal("Banja Luka", VaktijaBaProvider.SearchLocations(locations, "banjaluka").First().Name);
        Assert.Equal("Hlivno", VaktijaBaProvider.SearchLocations(locations, "Livno").First().Name);
        Assert.Equal("Skender-Vakuf", VaktijaBaProvider.SearchLocations(locations, "Knezevo").First().Name);
    }

    [Test]
    public static void VaktijaEu_Search_Ranks_Exact_And_Prefix_First()
    {
        var locations = new[]
        {
            new VaktijaEuLocation(1, "Široki Brijeg", "siroki-brijeg", 43.38, 17.59, "BA", "Bosnia & Herzegovina"),
            new VaktijaEuLocation(2, "Žepče", "zepce", 44.43, 18.04, "BA", "Bosnia & Herzegovina"),
            new VaktijaEuLocation(3, "Sarajevo", "sarajevo", 43.86, 18.41, "BA", "Bosnia & Herzegovina"),
            new VaktijaEuLocation(4, "Wien", "wien", 48.21, 16.37, "AT", "Austria"),
        };

        Assert.Equal("Široki Brijeg", VaktijaEuProvider.SearchLocations(locations, "siroki brijeg").First().Name);
        Assert.Equal("Široki Brijeg", VaktijaEuProvider.SearchLocations(locations, "SIROKI-BRIJEG").First().Name);
        Assert.Equal("Žepče", VaktijaEuProvider.SearchLocations(locations, "zepce").First().Name);
        Assert.Equal("Sarajevo", VaktijaEuProvider.SearchLocations(locations, "sarajevo").First().Name);
        Assert.Equal(3, VaktijaEuProvider.SearchLocations(locations, "bosnia").Count);
        Assert.Equal(0, VaktijaEuProvider.SearchLocations(locations, "not-a-city").Count);
    }

    [Test]
    public static void Search_Respects_Limit_And_Returns_Stable_Order()
    {
        var first = VaktijaBaProvider.SearchLocations(VaktijaBaProvider.FallbackLocations, "a", limit: 5);
        var second = VaktijaBaProvider.SearchLocations(VaktijaBaProvider.FallbackLocations, "a", limit: 5);
        Assert.Equal(5, first.Count);
        Assert.Equal(string.Join("|", first.Select(location => location.Name)), string.Join("|", second.Select(location => location.Name)));
    }
}
