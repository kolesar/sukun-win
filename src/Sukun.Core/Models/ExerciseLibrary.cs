namespace Sukun.Core;

/// <summary>Clinical desk-stretch catalog, matching the macOS library one-to-one.</summary>
public static class ExerciseLibrary
{
    public static readonly Exercise EyeReset = new(
        "eye-20-20-20",
        "20-20-20 Eye Reset",
        BodyRegion.Eyes,
        BreakKind.EyeReset2020,
        20,
        "Look at an object at least 20 feet (6 meters) away—ideally out a window—and perform 5 slow, complete blinks to refresh your tear film.",
        "Relax your brow and jaw while letting your focal muscles soften.",
        "Talens-Estarelles et al., 2022/2023",
        "👀",
        false,
        new[]
        {
            new ExercisePhase("eye-gaze", "LOOK 20+ FEET AWAY", "Soften gaze out a window or across the room", 8,
                ExerciseSide.Neutral, "Soften your gaze on something at least twenty feet away."),
            new ExercisePhase("eye-blink", "5 COMPLETE SLOW BLINKS", "Close eyelids fully and gently to restore tear film", 6,
                ExerciseSide.Neutral, "Take five slow, complete blinks."),
            new ExercisePhase("eye-soften", "SOFTEN BROW & JAW", "Release focal tension and drop your shoulders", 6),
        });

    public static readonly Exercise WalkingBreak = new(
        "circulation-walk",
        "3-Minute Circulation Walk",
        BodyRegion.Cardio,
        BreakKind.WalkingBreak,
        180,
        "Step away from your desk and walk at an easy pace—grab water, climb a flight of stairs, or pace around the room.",
        "Even light walking re-activates large leg muscles and clears post-meal glucose.",
        "Diaz et al., MSSE 2023 / Duran et al., 2023",
        "🚶",
        true,
        new[]
        {
            new ExercisePhase("walk-start", "STAND & STEP AWAY", "Leave the screen behind for 3 minutes", 20,
                ExerciseSide.Neutral, "Stand up and step away from your desk for a three-minute walk."),
            new ExercisePhase("walk-pace", "EASY WALKING PACE", "Grab water, stroll a hallway, or take stairs", 125),
            new ExercisePhase("walk-return", "WIND DOWN & RETURN", "Take one long, unhurried exhale before sitting", 35,
                ExerciseSide.Neutral, "Start heading back with one calm, slow exhale."),
        });

    public static IReadOnlyList<Exercise> Exercises { get; } = new List<Exercise>
    {
        new(
            "chin-tucks",
            "Cervical Chin Tucks",
            BodyRegion.Neck,
            BreakKind.MicroStretch,
            32,
            "Sit tall looking straight ahead. Gently glide your chin straight back as if making a double chin, hold 5 seconds, and release. Repeat 4 times.",
            "Keep your chin level—do not tilt your head up or force end-range motion.",
            "Radwan et al., 2022; Cervical Posture PT",
            "🧘",
            false,
            new[]
            {
                new ExercisePhase("chin-1-in", "GLIDE CHIN BACK · 1/4", "Hold 5 seconds; eyes level, neck long", 5, ExerciseSide.Neutral, "Sit tall. Gently glide your chin straight back and hold for five seconds."),
                new ExercisePhase("chin-1-out", "RELEASE TO NEUTRAL", "Soften jaw for three seconds", 3),
                new ExercisePhase("chin-2-in", "GLIDE CHIN BACK · 2/4", "Gentle horizontal slide—no head tilt", 5),
                new ExercisePhase("chin-2-out", "RELEASE TO NEUTRAL", "Drop shoulders away from ears", 3),
                new ExercisePhase("chin-3-in", "GLIDE CHIN BACK · 3/4", "Halfway—keep chin parallel to floor", 5, ExerciseSide.Neutral, "Halfway there. Keep your chin level for five seconds."),
                new ExercisePhase("chin-3-out", "RELEASE TO NEUTRAL", "Smooth nasal breath", 3),
                new ExercisePhase("chin-4-in", "GLIDE CHIN BACK · 4/4", "Final gentle retraction", 5),
                new ExercisePhase("chin-4-out", "SETTLE TALL", "Feel head balanced over shoulders", 3),
            }),
        new(
            "lateral-neck-tilt",
            "Subtle Lateral Neck Release",
            BodyRegion.Neck,
            BreakKind.MicroStretch,
            30,
            "Drop your shoulders down. Slowly tilt your right ear toward your right shoulder for 13s, return through center, then tilt left for 13s.",
            "Mild stretch only—never pull aggressively with your hand or roll into deep extension.",
            "Waongenngarm et al., 2018",
            "🌿",
            false,
            new[]
            {
                new ExercisePhase("neck-setup", "DROP SHOULDERS", "Arms heavy at your sides", 2, ExerciseSide.Neutral, "Drop your shoulders. Gently tilt your right ear toward your right shoulder."),
                new ExercisePhase("neck-right", "TILT RIGHT EAR DOWN", "Keep left shoulder relaxed and low", 13, ExerciseSide.Right),
                new ExercisePhase("neck-switch", "SWITCH SIDES", "Lift smoothly back through center", 2, ExerciseSide.Transition, "Gently return through center and tilt to the left."),
                new ExercisePhase("neck-left", "TILT LEFT EAR DOWN", "Mild stretch along right side of neck", 13, ExerciseSide.Left),
            }),
        new(
            "scapular-retractions",
            "Scapular Retractions",
            BodyRegion.Shoulders,
            BreakKind.MicroStretch,
            30,
            "Bend elbows to 90° at your sides. Gently squeeze your shoulder blades back and down together for 5 seconds, then relax. Repeat 4 times.",
            "Keep your ribs down and avoid shrugging your shoulders toward your ears.",
            "EU-OSHA 2021; Active Microbreak Trials",
            "🩻",
            false,
            new[]
            {
                new ExercisePhase("scap-setup", "ELBOWS AT 90°", "Rest upper arms softly beside ribs", 2, ExerciseSide.Neutral, "Bend elbows to ninety degrees and gently draw your shoulder blades back."),
                new ExercisePhase("scap-1-hold", "SQUEEZE BLADES · 1/4", "Back and down—keep neck long", 5),
                new ExercisePhase("scap-1-rel", "RELAX & DROP", "Let shoulders melt downward", 2),
                new ExercisePhase("scap-2-hold", "SQUEEZE BLADES · 2/4", "Broaden collarbones gently", 5),
                new ExercisePhase("scap-2-rel", "RELAX & DROP", "Slow exhale", 2),
                new ExercisePhase("scap-3-hold", "SQUEEZE BLADES · 3/4", "Halfway—keep lower ribs down", 5, ExerciseSide.Neutral, "Halfway. Keep your ribs down and neck relaxed."),
                new ExercisePhase("scap-3-rel", "RELAX & DROP", "Soften hands and wrists", 2),
                new ExercisePhase("scap-4-hold", "SQUEEZE BLADES · 4/4", "Final steady hold", 5),
                new ExercisePhase("scap-4-rel", "SETTLE POSTURE", "Keep chest open as you release", 2),
            }),
        new(
            "thoracic-chest-opener",
            "Doorway / Seated Chest Opener",
            BodyRegion.Chest,
            BreakKind.MicroStretch,
            30,
            "Interlace fingers behind your back (or rest hands on hips), draw shoulder blades together, and expand your sternum as you inhale slowly.",
            "Keep your lower ribs stacked over your pelvis without arching your low back.",
            "Postural Counter-Stretch Protocol",
            "🫁",
            false,
            new[]
            {
                new ExercisePhase("chest-setup", "HANDS BEHIND OR ON HIPS", "Draw shoulders gently back", 4, ExerciseSide.Neutral, "Place hands behind you or on your hips and gently open your chest."),
                new ExercisePhase("chest-open", "EXPAND YOUR STERNUM", "Breathe wide across your upper chest", 13),
                new ExercisePhase("chest-breath", "STACK RIBS & EXHALE", "Keep low back neutral, shoulders low", 13, ExerciseSide.Neutral, "Stay tall and take one long, slow exhale."),
            }),
        new(
            "wrist-median-glide",
            "Gentle Wrist & Nerve Glide",
            BodyRegion.Wrists,
            BreakKind.MicroStretch,
            25,
            "Make loose fists, slowly open fingers wide, then gently extend each wrist palm-out with a neutral elbow for 10 seconds per side.",
            "Stop immediately if you feel tingling, numbness, or sharp nerve zings.",
            "AAOS Ergonomic Tendon & Median Glide",
            "🖐️",
            false,
            new[]
            {
                new ExercisePhase("wrist-open", "LOOSE FISTS → OPEN WIDE", "Spread fingers softly to warm tendons", 5, ExerciseSide.Neutral, "Make loose fists, open wide, then gently extend your right wrist."),
                new ExercisePhase("wrist-right", "RIGHT WRIST GLIDE", "Gentle palm-out stretch—elbow neutral", 10, ExerciseSide.Right),
                new ExercisePhase("wrist-left", "LEFT WRIST GLIDE", "Switch smoothly—pain-free range only", 10, ExerciseSide.Left, "Now switch gently to your left wrist."),
            }),
        new(
            "seated-thoracic-twist",
            "Seated Thoracic Rotation",
            BodyRegion.Spine,
            BreakKind.MicroStretch,
            30,
            "Sit tall with feet flat. Place your right hand on the outside of your left knee and gently rotate through your mid-back. Hold 13s each side.",
            "Lengthen upward before rotating; avoid cranking on your lower spine.",
            "Spine Disc Nutrient Diffusion",
            "🔄",
            false,
            new[]
            {
                new ExercisePhase("twist-tall", "LENGTHEN SPINE", "Feet flat, grow tall before twisting", 2, ExerciseSide.Neutral, "Sit tall, place your right hand on your left knee, and rotate gently."),
                new ExercisePhase("twist-left", "ROTATE LEFT", "Turn smoothly through your mid-back", 13, ExerciseSide.Left),
                new ExercisePhase("twist-switch", "SWITCH SIDES", "Unwind to center and grow tall again", 2, ExerciseSide.Transition, "Return to center and gently rotate to the right."),
                new ExercisePhase("twist-right", "ROTATE RIGHT", "Left hand on outer right knee", 13, ExerciseSide.Right),
            }),
        new(
            "standing-lumbar-extension",
            "Standing Back Extension",
            BodyRegion.Spine,
            BreakKind.MicroStretch,
            30,
            "Stand with feet shoulder-width apart and hands supporting your lower back. Gently lean back slightly until you feel a mild front-hip/spine release.",
            "Support your pelvis with both palms and stay within a comfortable range.",
            "Stanford EHS Desk Mobility",
            "🧍",
            true,
            new[]
            {
                new ExercisePhase("lumbar-setup", "STAND · PALMS ON LOW BACK", "Feet shoulder-width, support pelvis", 4, ExerciseSide.Neutral, "Stand with palms supporting your lower back, then gently lean back."),
                new ExercisePhase("lumbar-arc-1", "GENTLE BACK EXTENSION", "Mild release across hips and spine", 11),
                new ExercisePhase("lumbar-rest", "RETURN TO NEUTRAL", "Stand tall and take a slow breath", 4, ExerciseSide.Transition, "Return to neutral, then take one more gentle extension."),
                new ExercisePhase("lumbar-arc-2", "SECOND GENTLE ARC", "Keep knees soft and motion smooth", 11),
            }),
        new(
            "hip-flexor-lunge",
            "Standing Hip Flexor Lunge",
            BodyRegion.Hips,
            BreakKind.MicroStretch,
            40,
            "Stand in a staggered split stance. Tuck your tailbone slightly under and shift your weight gently forward until you feel a stretch at the front hip. 17s per side.",
            "Keep your torso upright and hold a desk edge for balance if needed.",
            "Prolonged Sitting Hip Tightness Relief",
            "🏃",
            true,
            new[]
            {
                new ExercisePhase("lunge-setup-r", "RIGHT FOOT BACK · SPLIT STANCE", "Rest a hand on your desk if needed", 3, ExerciseSide.Right, "Step your right foot back into a split stance and tuck your tailbone slightly."),
                new ExercisePhase("lunge-right", "SHIFT FORWARD · RIGHT HIP", "Torso upright, gentle front-hip stretch", 17, ExerciseSide.Right),
                new ExercisePhase("lunge-switch", "SWITCH LEGS", "Step through smoothly—left foot back", 3, ExerciseSide.Transition, "Halfway. Switch legs with your left foot back."),
                new ExercisePhase("lunge-left", "SHIFT FORWARD · LEFT HIP", "Keep ribs stacked and breath calm", 17, ExerciseSide.Left),
            }),
        new(
            "seated-figure-four",
            "Seated Figure-4 Glute Release",
            BodyRegion.Hips,
            BreakKind.MicroStretch,
            40,
            "Cross your right ankle over your left knee while seated tall. Hinge slightly forward from your hips for 17s, then switch sides.",
            "Keep your crossed ankle flexed and stop if you feel any knee pressure.",
            "Piriformis & Deep Hip Rotator Relief",
            "🦵",
            false,
            new[]
            {
                new ExercisePhase("fig4-setup-r", "RIGHT ANKLE OVER KNEE", "Flex right foot lightly to protect knee", 3, ExerciseSide.Right, "Cross your right ankle over your left knee and hinge slightly forward."),
                new ExercisePhase("fig4-right", "HINGE FORWARD · RIGHT GLUTE", "Keep spine long—no forcing", 17, ExerciseSide.Right),
                new ExercisePhase("fig4-switch", "SWITCH LEGS", "Uncross slowly, cross left ankle over", 3, ExerciseSide.Transition, "Uncross smoothly and switch to your left side."),
                new ExercisePhase("fig4-left", "HINGE FORWARD · LEFT GLUTE", "Soften shoulders on each exhale", 17, ExerciseSide.Left),
            }),
        new(
            "calf-raise-ankle-pump",
            "Calf Raises & Ankle Pumps",
            BodyRegion.Calves,
            BreakKind.MicroStretch,
            34,
            "Stand near your desk. Rise onto the balls of your feet, pause 4 seconds, and lower slowly for 4 controlled reps to activate your venous muscle pump.",
            "Keep ankles aligned straight ahead and rest a fingertips' touch on your desk.",
            "Venous Return & Lower-Limb Circulation",
            "🦶",
            true,
            new[]
            {
                new ExercisePhase("calf-setup", "STAND BY DESK", "Fingertips light on desk for balance", 2, ExerciseSide.Neutral, "Stand tall and rise slowly onto the balls of your feet."),
                new ExercisePhase("calf-1-up", "RISE & PAUSE · 1/4", "Lift heels smoothly, hold 4s", 4),
                new ExercisePhase("calf-1-down", "LOWER SLOWLY", "Control heels back to the floor", 4),
                new ExercisePhase("calf-2-up", "RISE & PAUSE · 2/4", "Keep ankles aligned straight", 4),
                new ExercisePhase("calf-2-down", "LOWER SLOWLY", "Feel calf muscles pump blood upward", 4),
                new ExercisePhase("calf-3-up", "RISE & PAUSE · 3/4", "Halfway—steady rhythm", 4, ExerciseSide.Neutral, "Halfway. Keep your ankles aligned straight ahead."),
                new ExercisePhase("calf-3-down", "LOWER SLOWLY", "Soft knees, calm breath", 4),
                new ExercisePhase("calf-4-up", "RISE & PAUSE · 4/4", "Final strong pause at the top", 4),
                new ExercisePhase("calf-4-down", "SETTLE HEELS", "Shake out legs gently", 4),
            }),
        new(
            "standing-quad-stretch",
            "Standing Quad Stretch",
            BodyRegion.Legs,
            BreakKind.MicroStretch,
            40,
            "Stand beside your desk for balance. Hold one ankle behind you, keep your knees aligned, and gently draw heel toward glute. 17s per leg.",
            "Avoid arching your lower back; keep your standing knee soft.",
            "Anterior Chain Counter-Posture",
            "⚡",
            true,
            new[]
            {
                new ExercisePhase("quad-setup-r", "HOLD RIGHT ANKLE", "One hand on desk, knees side by side", 3, ExerciseSide.Right, "Hold your right ankle behind you with knees aligned."),
                new ExercisePhase("quad-right", "STRETCH RIGHT QUAD", "Soft standing knee, tailbone neutral", 17, ExerciseSide.Right),
                new ExercisePhase("quad-switch", "SWITCH LEGS", "Lower gently and hold left ankle", 3, ExerciseSide.Transition, "Release gently and switch to your left ankle."),
                new ExercisePhase("quad-left", "STRETCH LEFT QUAD", "Draw left heel softly toward glute", 17, ExerciseSide.Left),
            }),
        WalkingBreak,
    };

    public static IReadOnlyList<string> AllIds { get; } = Exercises.Select(e => e.Id).ToList();

    public static Exercise? WithId(string id)
    {
        if (id == EyeReset.Id) return EyeReset;
        return Exercises.FirstOrDefault(e => e.Id == id);
    }

    /// <summary>
    /// Deterministically picks the next exercise using the same preference tiers as macOS:
    /// rotation away from recently visited regions/IDs, optional seated constraints,
    /// preferred regions from learned context, and duration caps.
    /// </summary>
    public static Exercise Select(
        BreakKind kind,
        IReadOnlyList<string> recentIds,
        IReadOnlyList<BodyRegion> recentRegions,
        int continuousSittingMinutes,
        bool preferSeated = false,
        IReadOnlyList<BodyRegion>? preferredRegions = null,
        IReadOnlySet<string>? avoidedIds = null,
        int? maxDurationSeconds = null,
        bool preferStanding = false)
    {
        preferredRegions ??= Array.Empty<BodyRegion>();
        avoidedIds ??= new HashSet<string>();

        if (kind == BreakKind.EyeReset2020) return EyeReset;
        if ((kind == BreakKind.WalkingBreak || continuousSittingMinutes >= 90)
            && !preferSeated
            && (maxDurationSeconds is null || maxDurationSeconds >= WalkingBreak.DurationSeconds))
        {
            return WalkingBreak;
        }

        var candidates = Exercises.Where(e =>
        {
            if (e.BreakKind != BreakKind.MicroStretch) return false;
            if (preferSeated && e.RequiresStanding) return false;
            if (maxDurationSeconds is int max && e.DurationSeconds > max) return false;
            return true;
        }).ToList();

        var basePool = candidates.Count > 0
            ? candidates
            : Exercises.Where(e => e.BreakKind == BreakKind.MicroStretch && (!preferSeated || !e.RequiresStanding)).ToList();
        var standingPool = preferStanding && !preferSeated
            ? basePool.Where(e => e.RequiresStanding).ToList()
            : new List<Exercise>();
        var pool = standingPool.Count > 0 ? standingPool : basePool;
        var safePool = pool.Count > 0
            ? pool
            : Exercises.Where(e => e.BreakKind == BreakKind.MicroStretch).ToList();

        var recentRegionTail = recentRegions.Skip(Math.Max(0, recentRegions.Count - 3)).ToHashSet();
        var recentIdTail = recentIds.Skip(Math.Max(0, recentIds.Count - 4)).ToHashSet();
        var recentIdShort = recentIds.Skip(Math.Max(0, recentIds.Count - 3)).ToHashSet();

        foreach (var region in preferredRegions)
        {
            var pick = safePool.FirstOrDefault(e =>
                e.BodyRegion == region
                && !avoidedIds.Contains(e.Id)
                && !recentRegionTail.Contains(e.BodyRegion)
                && !recentIdTail.Contains(e.Id));
            if (pick is not null) return pick;
        }

        var tier2 = safePool.FirstOrDefault(e =>
            !avoidedIds.Contains(e.Id)
            && !recentRegionTail.Contains(e.BodyRegion)
            && !recentIdTail.Contains(e.Id));
        if (tier2 is not null) return tier2;

        foreach (var region in preferredRegions)
        {
            var pick = safePool.FirstOrDefault(e =>
                e.BodyRegion == region
                && !avoidedIds.Contains(e.Id)
                && !recentIdTail.Contains(e.Id));
            if (pick is not null) return pick;
        }

        var tier4 = safePool.FirstOrDefault(e => !recentIdShort.Contains(e.Id) && !avoidedIds.Contains(e.Id));
        if (tier4 is not null) return tier4;

        var tier5 = safePool.FirstOrDefault(e => !avoidedIds.Contains(e.Id));
        if (tier5 is not null) return tier5;

        var tier6 = safePool.FirstOrDefault(e => !recentIdShort.Contains(e.Id));
        return tier6 ?? safePool.FirstOrDefault() ?? Exercises[0];
    }

    public static Exercise SelectAlternative(string afterId, IReadOnlySet<string> excludingIds, bool preferSeated = false)
    {
        var filtered = Exercises.Where(e => !preferSeated || !e.RequiresStanding).ToList();
        var basePool = filtered.Count > 0 ? filtered : Exercises.ToList();

        // Prefer another micro-stretch before offering the 3-minute walk.
        var orderedPool = afterId != WalkingBreak.Id
            ? basePool.Where(e => e.BreakKind == BreakKind.MicroStretch)
                .Concat(basePool.Where(e => e.BreakKind != BreakKind.MicroStretch))
                .ToList()
            : basePool;

        var unseen = orderedPool.FirstOrDefault(e => e.Id != afterId && !excludingIds.Contains(e.Id));
        if (unseen is not null) return unseen;

        var currentIndex = orderedPool.FindIndex(e => e.Id == afterId);
        if (currentIndex >= 0 && orderedPool.Count > 1)
        {
            return orderedPool[(currentIndex + 1) % orderedPool.Count];
        }

        return orderedPool.FirstOrDefault(e => e.Id != afterId) ?? orderedPool.FirstOrDefault() ?? Exercises[0];
    }
}

public static class HealthFactLibrary
{
    public static IReadOnlyList<HealthFact> Facts { get; } = new List<HealthFact>
    {
        new("glucose-walk", "Metabolism",
            "Light walking breaks of 3–5 minutes interrupt sitting-induced glucose and blood-pressure spikes far better than staying seated all afternoon.",
            "Diaz et al., MSSE 2023 & Duran et al., 2023"),
        new("eye-2020", "Vision",
            "Screen focus cuts your natural blink rate roughly in half. Looking 20 feet away for 20 seconds with slow, complete blinks restores tear-film stability.",
            "Talens-Estarelles et al., 2022–2023"),
        new("vigor-flow", "Focus & Vigor",
            "Microbreaks under 10 minutes boost vigor (d = 0.36) and reduce fatigue without harming overall productivity—especially between tasks.",
            "Albulescu et al., PLOS One 2022"),
        new("active-vs-passive", "Posture Science",
            "Active postural changes—standing, gentle scapular squeezes, and walking—outperform passive sitting pauses for easing neck and back discomfort.",
            "Waongenngarm et al., 2018; Radwan et al., 2022"),
        new("neck-load", "Cervical Load",
            "Even a 30–45° forward head tilt multiplies cervical spine load several-fold. A 30-second chin-tuck reset restores neutral head alignment.",
            "Hansraj, Surgical Technology International"),
        new("shoulders-scapula", "Shoulder Stability",
            "Brief scapular retractions counter rounded desk posture by offloading overworked upper trapezius fibers and restoring shoulder-blade balance.",
            "EU-OSHA 2021; Active Microbreak Trials"),
        new("chest-breathing", "Thoracic Mobility",
            "Opening the anterior chest wall counteracts slouched keyboard posture and gives your diaphragm room for calmer, deeper breaths.",
            "Postural Counter-Stretch & Autonomic Literature"),
        new("hips-flexors", "Hip Mobility",
            "Unbroken sitting holds hip flexors in a shortened position and lowers glute activation. Brief hip opening reduces lower-back tug when standing.",
            "Prolonged Sitting Biomechanics Literature"),
        new("legs-quads", "Lower Body",
            "Standing and lengthening the large quadriceps muscles resets pelvic alignment and boosts lower-body circulation after desk blocks.",
            "Anterior Chain Counter-Posture Guidelines"),
        new("calves-venous", "Venous Return",
            "Your calf muscles act as a secondary vascular pump—slow heel raises actively push pooled blood back upward after prolonged sitting.",
            "Lower-Limb Hemodynamics & Sedentary Physiology"),
        new("sitting-cap", "Ergonomic Cap",
            "Observational studies associate sitting bouts under 30 minutes with significantly better cardiometabolic markers than unbroken 60+ minute blocks.",
            "Diaz et al., Annals of Internal Medicine 2017"),
        new("breath-cortisol", "Autonomic Reset",
            "Cyclic sighing and slow exhale-weighted breathing (4-4-6 cadence) measurably reduce physiological arousal and improve mood in minutes.",
            "Balban et al., Cell Reports Medicine 2023"),
        new("disc-nutrition", "Spine Health",
            "Intervertebral discs rely on gentle cyclical loading and unloading rather than static posture to exchange fluid and nutrients.",
            "Spine Biomechanics Literature"),
        new("carpal-tunnel", "Wrists",
            "Gentle, pain-free finger and wrist tendon glides relieve pressure in the narrow carpal tunnel without aggravating sensitive nerves.",
            "AAOS Ergonomic Guidelines"),
    };

    public static HealthFact For(BodyRegion region)
    {
        var targetId = region switch
        {
            BodyRegion.Eyes => "eye-2020",
            BodyRegion.Cardio => "glucose-walk",
            BodyRegion.Neck => "neck-load",
            BodyRegion.Shoulders => "shoulders-scapula",
            BodyRegion.Chest => "chest-breathing",
            BodyRegion.Wrists => "carpal-tunnel",
            BodyRegion.Spine => "disc-nutrition",
            BodyRegion.Hips => "hips-flexors",
            BodyRegion.Legs => "legs-quads",
            BodyRegion.Calves => "calves-venous",
            _ => "glucose-walk",
        };
        return Facts.FirstOrDefault(f => f.Id == targetId) ?? Facts[0];
    }
}
