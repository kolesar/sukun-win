# City search and Salah location

Sukun's location picker searches three catalogs at once:

| Catalog | Coverage | What it sets |
| --- | --- | --- |
| **Vaktija.ba** | 118 official Bosnia & Herzegovina / Sandžak locations | official location id, name, `Europe/Sarajevo`, coordinates for the editor |
| **Vaktija.eu** | ~6,600 European locations | id, slug, name, country, coordinates, country time zone |
| **AlAdhan / Open-Meteo** | global geocoding | city, country, coordinates, IANA time zone |

All three go through one normalizer (`CitySearch`) before matching, so users do not need the exact
diacritics, case, or punctuation used by the provider.

## Normalization rules

`CitySearch.Normalize`:

1. applies Unicode FormD and removes combining marks;
2. lower-cases with the invariant culture;
3. folds letters that do not decompose: `đ→d`, `ð→d`, `ł→l`, `ø→o`, `æ→ae`, `œ→oe`,
   `ß→ss`, `þ→th`, `ı→i`;
4. treats hyphens, underscores, dots, slashes, apostrophes and commas as spaces;
5. collapses repeated whitespace.

There is also a compact comparison (spaces removed), which makes `Tomislavgrad` match the official
`Tomislav-Grad`.

Examples that all resolve to the same official entry:

| User types | Matches |
| --- | --- |
| `Široki Brijeg` / `Siroki Brijeg` / `SIROKI-BRIJEG` / `sirokibrijeg` | Široki Brijeg, id **86** |
| `Žepče` / `Zepce` | Žepče, id **105** |
| `Bihać` / `Bihac` | Bihać, id **2** |
| `Mrkonjić-Grad` / `Mrkonjic Grad` | Mrkonjić-Grad, id **62** |
| `Tomislavgrad` / `Tomislav-Grad` | Tomislav-Grad, id **89** |
| `Tešanj` / `Tesanj` | Tešanj, id **88** |
| `Đakovo` / `Dakovo` | Đakovo |
| `København` / `Kobenhavn` | København |
| `München` / `Munchen` | München |
| `Iğdır` / `Igdir` | Iğdır |
| `Ștefănești` / `Stefanesti` | Ștefănești |
| `Straße` / `Strasse` | Straße |

## What selecting a result writes

For **Vaktija.ba**:

```text
Source                 = VaktijaBa
VaktijaLocationId      = official array index (for example 86)
VaktijaLocationName    = "Široki Brijeg"
CityName               = "Široki Brijeg"
CountryName            = "Bosnia and Herzegovina"
Latitude / Longitude   = offline coordinate table
TimeZoneIdentifier     = Europe/Sarajevo
```

The dialog then applies preferences, reloads the fields, refreshes the schedule and repaints the
prayer rows. The “today” card shows `Široki Brijeg · Vaktija.ba` once the refresh completes.

For **Vaktija.eu** it additionally stores the slug, provider id, country code, coordinates and the
country time zone. For **AlAdhan** it stores the geocoded city, country, coordinates and IANA zone.

## Offline behavior

The 118-entry Vaktija.ba fallback is generated from the live `/lokacije` array (verified
2026-11-29). Ids are array indexes and must not be reordered or guessed; older builds had a small
subset with **wrong ids**, so existing preferences are repaired by city name through
`VaktijaBaProvider.CanonicalLocationId`.

Coordinates for all 118 locations are bundled in `BiHLocationCatalog`, matched from the public
Vaktija.eu catalog, with `Čelić` filled in manually. This gives the editor truthful coordinates
offline and lets the astronomical fallback use the selected city.

## Verification

The automated 46-step UI suite includes a deterministic three-catalog fixture and:

- searches `siroki brijeg` → selects **Široki Brijeg**, asserts id 86, coordinates, time zone,
  `CityName`, `CountryName`, the refreshed `PrayerToday` label and the visible status text;
- searches `zepce` → asserts **Žepče**, id 105;
- searches `bihac` → asserts **Bihać**, id 2;
- restores the original preferences afterward.

```powershell
dotnet run --project tests/Sukun.Tests                 # 127 tests
Sukun.exe --uitest .\uitest                                    # 45 steps
```

Live probe results (catalog, real schedule, search):

```text
Vaktija.ba catalog: 118
  search 'Siroki Brijeg' -> Široki Brijeg (id 86)
  search 'Zepce'         -> Žepče (id 105)
  search 'Bihac'         -> Bihać (id 2)
Schedule for Široki Brijeg: 30 entries
Vaktija.eu catalog: 6644
  search 'Siroki Brijeg' -> Široki Brijeg (id 218, siroki-brijeg)
AlAdhan 'Bihać' cities: 4
```

## UI

![City search with diacritics](screenshots/city-search.png)

![Selected city and refreshed Salah card](screenshots/city-selected.png)
