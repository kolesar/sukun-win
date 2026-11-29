namespace Sukun.Core.Prayer;

/// <summary>Grouping used to rotate and context-match remembrances.</summary>
public enum DhikrCategory
{
    [RawValue("tasbih")] Tasbih,
    [RawValue("hamd")] Hamd,
    [RawValue("istighfar")] Istighfar,
    [RawValue("tawakkul")] Tawakkul,
    [RawValue("salawat")] Salawat,
    [RawValue("breathAnchor")] BreathAnchor,
}

public static class DhikrCategoryInfo
{
    /// <summary>All categories, in declaration order (the Swift <c>CaseIterable</c> order).</summary>
    public static IReadOnlyList<DhikrCategory> Values { get; } = new[]
    {
        DhikrCategory.Tasbih,
        DhikrCategory.Hamd,
        DhikrCategory.Istighfar,
        DhikrCategory.Tawakkul,
        DhikrCategory.Salawat,
        DhikrCategory.BreathAnchor,
    };

    public static string DisplayName(this DhikrCategory category) => category switch
    {
        DhikrCategory.Tasbih => "Tasbih (Glorification)",
        DhikrCategory.Hamd => "Hamd (Gratitude)",
        DhikrCategory.Istighfar => "Istighfar (Seeking Forgiveness)",
        DhikrCategory.Tawakkul => "Tawakkul (Trust & Reliance)",
        DhikrCategory.Salawat => "Salawat (Blessings)",
        DhikrCategory.BreathAnchor => "Mindful Breath Anchor",
        _ => category.ToString(),
    };
}

/// <summary>
/// Represents a concise, authentic Dhikr (remembrance) designed to pair naturally with
/// micro-break stretching and slowed autonomic breathing.
/// </summary>
public sealed class DhikrItem
{
    public DhikrItem(
        string id,
        string arabic,
        string transliteration,
        DhikrCategory category,
        string source,
        string breathPairingCue,
        IReadOnlyDictionary<string, string> translations,
        string? inhalePrompt = null,
        string? exhalePrompt = null)
    {
        Id = id;
        Arabic = arabic;
        Transliteration = transliteration;
        Category = category;
        Source = source;
        BreathPairingCue = breathPairingCue;
        var merged = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in translations) merged[pair.Key] = pair.Value;
        if (DhikrExtraTranslations.ById.TryGetValue(id, out var extra))
        {
            foreach (var pair in extra) merged[pair.Key] = pair.Value;
        }
        Translations = merged;
        InhalePrompt = inhalePrompt;
        ExhalePrompt = exhalePrompt;
    }

    public string Id { get; }

    public string Arabic { get; }

    public string Transliteration { get; }

    public DhikrCategory Category { get; }

    public string Source { get; }

    public string BreathPairingCue { get; }

    public IReadOnlyDictionary<string, string> Translations { get; }

    public string? InhalePrompt { get; }

    public string? ExhalePrompt { get; }

    /// <summary>
    /// Localized meaning, falling back to English. Arabic-only mode intentionally returns
    /// <c>null</c> so the overlay shows the Arabic script alone.
    /// </summary>
    public string? Translation(string? languageCode)
    {
        var code = (languageCode ?? string.Empty).Trim().ToLowerInvariant();
        if (code == "ar") return null;
        if (Translations.TryGetValue(code, out var text)) return text;
        return Translations.TryGetValue("en", out var english) ? english : null;
    }

    public override string ToString() => $"{Id} ({Category.ToRaw()})";
}

/// <summary>
/// Open-source extensible library of authentic Adhkar with multi-language translations.
/// Contributors are welcome to add additional languages or verified entries.
/// </summary>
public static class DhikrLibrary
{
    /// <summary>The ten curated remembrances shipped with Sukun.</summary>
    public static IReadOnlyList<DhikrItem> Items { get; } = new List<DhikrItem>
    {
        new(
            "subhanallah-bihamdihi-azim",
            "سُبْحَانَ اللَّهِ وَبِحَمْدِهِ، سُبْحَانَ اللَّهِ الْعَظِيمِ",
            "SubhanAllahi wa bihamdihi, SubhanAllahil-'Azim",
            DhikrCategory.Tasbih,
            "Sahih al-Bukhari 6406 · Sahih Muslim 2694",
            "Inhale softly; recite on the slow exhale.",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["en"] = "Glory be to Allah and praise Him; glory be to Allah, the Supreme.",
                ["bs"] = "Slavljen neka je Allah i hvala Mu; slavljen neka je Allah Uzvišeni.",
                ["de"] = "Gepriesen sei Allah und Lob sei Ihm; gepriesen sei Allah, der Allmächtige.",
                ["tr"] = "Allah'ı hamd ile tesbih ederim; Yüce Allah her türlü noksanlıktan münezzehtir.",
                ["fr"] = "Gloire et louange à Allah ; gloire à Allah, le Tout-Puissant.",
                ["id"] = "Maha Suci Allah dan segala puji bagi-Nya; Maha Suci Allah Yang Maha Agung.",
            },
            inhalePrompt: "SubhanAllahi wa bihamdihi",
            exhalePrompt: "SubhanAllahil-'Azim"),
        new(
            "astaghfirullah-al-azim",
            "أَسْتَغْفِرُ اللَّهَ الْعَظِيمَ وَأَتُوبُ إِلَيْهِ",
            "Astaghfirullahal-'Azim wa atubu ilayh",
            DhikrCategory.Istighfar,
            "Sunan Abi Dawud 1517 · Riyad as-Salihin",
            "Release shoulder tension while exhaling this remembrance.",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["en"] = "I seek the forgiveness of Allah, the Almighty, and repent to Him.",
                ["bs"] = "Tražim oprost od Allaha Uzvišenog i Njemu se kajem.",
                ["de"] = "Ich bitte Allah, den Allmächtigen, um Vergebung und kehre reumütig zu Ihm zurück.",
                ["tr"] = "Yüce Allah'tan bağışlanma diler ve O'na tövbe ederim.",
                ["fr"] = "Je demande pardon à Allah, le Tout-Puissant, et je me repens auprès de Lui.",
                ["id"] = "Aku memohon ampun kepada Allah Yang Maha Agung dan bertobat kepada-Nya.",
            },
            inhalePrompt: "Astaghfirullahal-'Azim",
            exhalePrompt: "wa atubu ilayh"),
        new(
            "alhamdulillah-ala-kulli-hal",
            "الْحَمْدُ لِلَّهِ عَلَى كُلِّ حَالٍ",
            "Alhamdulillahi 'ala kulli hal",
            DhikrCategory.Hamd,
            "Sunan Ibn Majah 3803",
            "Pause briefly and notice gratitude in your chest.",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["en"] = "All praise is due to Allah in every circumstance.",
                ["bs"] = "Hvala Allahu u svakom stanju.",
                ["de"] = "Alles Lob gebührt Allah in jeder Lebenslage.",
                ["tr"] = "Her halükarda Allah'a hamdolsun.",
                ["fr"] = "Louange à Allah en toute circonstance.",
                ["id"] = "Segala puji bagi Allah dalam setiap keadaan.",
            },
            inhalePrompt: "Alhamdulillah",
            exhalePrompt: "'ala kulli hal"),
        new(
            "la-hawla-wa-la-quwwata",
            "لَا حَوْلَ وَلَا قُوَّةَ إِلَّا بِاللَّهِ",
            "La hawla wa la quwwata illa billah",
            DhikrCategory.Tawakkul,
            "Sahih al-Bukhari 4205 · Sahih Muslim 2704",
            "Ideal during deep stretches to release mental strain.",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["en"] = "There is no power and no strength except through Allah.",
                ["bs"] = "Nema snage niti moći osim s Allahom.",
                ["de"] = "Es gibt keine Macht und keine Kraft außer durch Allah.",
                ["tr"] = "Güç ve kuvvet yalnızca Allah'tandır.",
                ["fr"] = "Il n'y a de force ni de puissance qu'en Allah.",
                ["id"] = "Tiada daya dan upaya melainkan dengan pertolongan Allah.",
            },
            inhalePrompt: "La hawla wa la quwwata",
            exhalePrompt: "illa billah"),
        new(
            "baqiyat-as-salihat",
            "سُبْحَانَ اللَّهِ، وَالْحَمْدُ لِلَّهِ، وَلَا إِلَهَ إِلَّا اللَّهُ، وَاللَّهُ أَكْبَرُ",
            "SubhanAllah, walhamdulillah, wa la ilaha illallah, wallahu Akbar",
            DhikrCategory.BreathAnchor,
            "Sahih Muslim 2695",
            "Pair one phrase gently with each calm breath cycle.",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["en"] = "Glory be to Allah, all praise is due to Allah, there is no deity worthy of worship except Allah, and Allah is the Greatest.",
                ["bs"] = "Slavljen neka je Allah, hvala Allahu, nema boga osim Allaha i Allah je Najveći.",
                ["de"] = "Gepriesen sei Allah, alles Lob gebührt Allah, es gibt keine Gottheit außer Allah, und Allah ist der Größte.",
                ["tr"] = "Allah noksanlıklardan münezzehtir, hamd Allah'adır, Allah'tan başka ilah yoktur ve Allah en büyüktür.",
                ["fr"] = "Gloire à Allah, louange à Allah, il n'y a de divinité digne d'adoration qu'Allah, et Allah est le Plus Grand.",
                ["id"] = "Maha Suci Allah, segala puji bagi Allah, tiada tuhan selain Allah, dan Allah Maha Besar.",
            },
            inhalePrompt: "SubhanAllah · Alhamdulillah",
            exhalePrompt: "La ilaha illallah · Allahu Akbar"),
        new(
            "hasbunallah",
            "حَسْبُنَا اللَّهُ وَنِعْمَ الْوَكِيلُ",
            "Hasbunallahu wa ni'mal-wakil",
            DhikrCategory.Tawakkul,
            "Quran 3:173 · Sahih al-Bukhari 4563",
            "Recite slowly when stepping back from stressful work tasks.",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["en"] = "Sufficient for us is Allah, and He is the best Disposer of affairs.",
                ["bs"] = "Dovoljan nam je Allah i divan je On zaštitnik.",
                ["de"] = "Allah genügt uns, und welch ein trefflicher Sachwalter ist Er.",
                ["tr"] = "Allah bize yeter, O ne güzel vekildir.",
                ["fr"] = "Allah nous suffit, et Il est le meilleur Garant.",
                ["id"] = "Cukuplah Allah menjadi Penolong kami dan Allah adalah sebaik-baik Pelindung.",
            },
            inhalePrompt: "Hasbunallah",
            exhalePrompt: "wa ni'mal-wakil"),
        new(
            "salawat-ibrahimi-short",
            "اللَّهُمَّ صَلِّ وَسَلِّمْ عَلَى نَبِيِّنَا مُحَمَّدٍ",
            "Allahumma salli wa sallim 'ala nabiyyina Muhammad",
            DhikrCategory.Salawat,
            "Sahih Muslim 408 (Salawat tradition)",
            "Calmly recite once or three times during posture transitions.",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["en"] = "O Allah, send peace and blessings upon our Prophet Muhammad.",
                ["bs"] = "Allahu moj, donesi salavat i selam na našeg poslanika Muhammeda.",
                ["de"] = "O Allah, sende Segen und Frieden auf unseren Propheten Muhammad.",
                ["tr"] = "Allah'ım, Peygamberimiz Muhammed'e salat ve selam eyle.",
                ["fr"] = "Ô Allah, répands Tes bénédictions et Ta paix sur notre Prophète Muhammad.",
                ["id"] = "Ya Allah, limpahkanlah shalawat dan salam kepada Nabi kami Muhammad.",
            },
            inhalePrompt: "Allahumma salli wa sallim",
            exhalePrompt: "'ala nabiyyina Muhammad"),
        new(
            "ya-hayyu-ya-qayyum",
            "يَا حَيُّ يَا قَيُّومُ بِرَحْمَتِكَ أَسْتَغِيثُ",
            "Ya Hayyu ya Qayyum, birahmatika astaghith",
            DhikrCategory.Tawakkul,
            "Sunan at-Tirmidhi 3524",
            "Inhale clarity, exhale fatigue with this supplication.",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["en"] = "O Ever-Living, O Sustainer of all, in Your mercy I seek relief.",
                ["bs"] = "O Živi, o Vječni Održavatelju, Tvojom milošću tražim pomoć.",
                ["de"] = "O Ewiglebender, o Erhalter aller Dinge, bei Deiner Barmherzigkeit suche ich Hilfe.",
                ["tr"] = "Ey Hayy ve Kayyum olan Allah'ım, rahmetinle yardımını diliyorum.",
                ["fr"] = "Ô Vivant, Ô Subsistant par Soi-même, c'est par Ta miséricorde que j'implore secours.",
                ["id"] = "Wahai Yang Maha Hidup, Wahai Yang Terus-Menerus Mengurus makhluk-Nya, dengan rahmat-Mu aku memohon pertolongan.",
            },
            inhalePrompt: "Ya Hayyu ya Qayyum",
            exhalePrompt: "birahmatika astaghith"),
        new(
            "la-ilaha-illallah-wahdahu",
            "لَا إِلَهَ إِلَّا اللَّهُ وَحْدَهُ لَا شَرِيكَ لَهُ، لَهُ الْمُلْكُ وَلَهُ الْحَمْدُ وَهُوَ عَلَى كُلِّ شَيْءٍ قَدِيرٌ",
            "La ilaha illallahu wahdahu la sharika lah, lahul-mulku wa lahul-hamdu wa huwa 'ala kulli shay'in qadir",
            DhikrCategory.Tasbih,
            "Sahih al-Bukhari 3293 · Sahih Muslim 2691",
            "Take two relaxed breath cycles for the full remembrance.",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["en"] = "There is no deity worthy of worship except Allah alone, without partner; to Him belongs all sovereignty and praise, and He is over all things competent.",
                ["bs"] = "Nema boga osim Allaha Jedinoga, koji nema sudruga; Njemu pripada vlast i hvala, i On sve može.",
                ["de"] = "Es gibt keine Gottheit außer Allah allein, ohne Teilhaber; Sein ist die Herrschaft und Sein ist das Lob, und Er hat Macht über alle Dinge.",
                ["tr"] = "Allah'tan başka ilah yoktur, O tektir ve ortağı yoktur; mülk O'nundur, hamd O'nadır ve O her şeye kadirdir.",
                ["fr"] = "Il n'y a de divinité qu'Allah Seul, sans associé ; à Lui la royauté, à Lui la louange, et Il est Omnipotent.",
                ["id"] = "Tiada tuhan selain Allah semata, tiada sekutu bagi-Nya; milik-Nya kerajaan dan segala puji, dan Dia Maha Kuasa atas segala sesuatu.",
            },
            inhalePrompt: "La ilaha illallahu wahdahu la sharika lah",
            exhalePrompt: "lahul-mulku wa lahul-hamd"),
        new(
            "subhanaka-allahumma",
            "سُبْحَانَكَ اللَّهُمَّ وَبِحَمْدِكَ، أَشْهَدُ أَنْ لَا إِلَهَ إِلَّا أَنْتَ، أَسْتَغْفِرُكَ وَأَتُوبُ إِلَيْكَ",
            "Subhanaka Allahumma wa bihamdika, ashhadu an la ilaha illa Anta, astaghfiruka wa atubu ilayk",
            DhikrCategory.Istighfar,
            "Sunan at-Tirmidhi 3433 · Sunan Abi Dawud 4858",
            "Recommended at the end of a work session or meeting block.",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["en"] = "Glory be to You, O Allah, and praise be to You. I bear witness there is no deity except You; I seek Your forgiveness and repent to You.",
                ["bs"] = "Slavljen si Ti, Allahu, i hvala Ti. Svjedočim da nema boga osim Tebe; tražim Tvoj oprost i Tebi se kajem.",
                ["de"] = "Gepriesen seist Du, o Allah, und Lob sei Dir. Ich bezeuge, dass es keine Gottheit gibt außer Dir; ich bitte Dich um Vergebung und wende mich reuig Dir zu.",
                ["tr"] = "Allah'ım, Seni hamdinle tesbih ederim. Senden başka ilah olmadığına şahitlik eder, Senden bağışlanma diler ve Sana tövbe ederim.",
                ["fr"] = "Gloire et louange à Toi, ô Allah. J'atteste qu'il n'y a de divinité que Toi ; je Te demande pardon et me repens auprès de Toi.",
                ["id"] = "Maha Suci Engkau ya Allah dan segala puji bagi-Mu. Aku bersaksi tiada tuhan selain Engkau; aku memohon ampun dan bertobat kepada-Mu.",
            },
            inhalePrompt: "Subhanaka Allahumma wa bihamdika",
            exhalePrompt: "astaghfiruka wa atubu ilayk"),
    };

    /// <summary>
    /// Picks the next remembrance for a break using sequential rotation (optionally
    /// breath-prioritized) while avoiding anything shown in the recent lookback window.
    /// </summary>
    /// <param name="mode">Rotation strategy configured by the user.</param>
    /// <param name="recentIds">Previously shown ids, oldest first.</param>
    /// <param name="preferredCategories">Optional context-matched categories to prioritize.</param>
    public static DhikrItem SelectDhikr(
        DhikrRotationMode mode,
        IReadOnlyList<string>? recentIds = null,
        IReadOnlyList<DhikrCategory>? preferredCategories = null)
    {
        IReadOnlyList<DhikrItem> basePool;
        switch (mode)
        {
            case DhikrRotationMode.MatchBreathing:
                var breathFriendly = Items
                    .Where(item => item.Category is DhikrCategory.BreathAnchor or DhikrCategory.Tasbih or DhikrCategory.Istighfar)
                    .ToList();
                basePool = breathFriendly.Count == 0 ? Items : breathFriendly;
                break;

            default:
                basePool = Items;
                break;
        }

        var recent = recentIds ?? Array.Empty<string>();

        // True full-pool lookback so every item in the library is visited before repeating.
        var lookbackCount = Math.Max(0, basePool.Count - 1);
        var lookbackStart = Math.Max(0, recent.Count - lookbackCount);
        var recentSet = new HashSet<string>(StringComparer.Ordinal);
        for (var index = lookbackStart; index < recent.Count; index++)
        {
            recentSet.Add(recent[index]);
        }

        // Optionally prioritize context-matched categories (e.g., istighfar/tawakkul after heavy meetings).
        if (preferredCategories is { Count: > 0 })
        {
            foreach (var category in preferredCategories)
            {
                var contextual = basePool.FirstOrDefault(item => item.Category == category && !recentSet.Contains(item.Id));
                if (contextual is not null) return contextual;
            }
        }

        // Rotate sequentially after the most recently shown item to avoid repeating the first few entries.
        if (recent.Count > 0)
        {
            var lastId = recent[recent.Count - 1];
            var lastIndex = -1;
            for (var index = 0; index < basePool.Count; index++)
            {
                if (string.Equals(basePool[index].Id, lastId, StringComparison.Ordinal))
                {
                    lastIndex = index;
                    break;
                }
            }

            if (lastIndex >= 0 && basePool.Count > 0)
            {
                for (var offset = 1; offset <= basePool.Count; offset++)
                {
                    var candidate = basePool[(lastIndex + offset) % basePool.Count];
                    if (!recentSet.Contains(candidate.Id)) return candidate;
                }
                return basePool[(lastIndex + 1) % basePool.Count];
            }
        }

        foreach (var item in basePool)
        {
            if (!recentSet.Contains(item.Id)) return item;
        }

        return basePool.Count > 0 ? basePool[0] : Items[0];
    }

    /// <summary>Returns the entry after <paramref name="currentId"/> (wrapping), or the first entry.</summary>
    public static DhikrItem NextDhikr(string? currentId)
    {
        if (!string.IsNullOrEmpty(currentId))
        {
            for (var index = 0; index < Items.Count; index++)
            {
                if (string.Equals(Items[index].Id, currentId, StringComparison.Ordinal))
                {
                    return Items[(index + 1) % Items.Count];
                }
            }
        }

        return Items[0];
    }
}
