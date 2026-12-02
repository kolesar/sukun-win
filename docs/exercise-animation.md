# Guided exercise animation and pacing

## Evidence

- ACSM flexibility guidance: static stretches are held **10–30 seconds**, repeated **2–4 times**, for
  roughly **60 seconds total per muscle group**. ([ACSM summary table](https://link.springer.com/article/10.1007/s11764-025-01780-x/tables/1))
- Workplace microbreak research supports short, frequent breaks; a **30-second to 1-minute**
  microbreak every ~30 minutes is a practical office target. ([NIOSH/CDC work-break notes](https://www.cdc.gov/niosh/))
- The 20-20-20 rule is widely recommended but the direct evidence is not strong; a 2024 review notes
  that it "has performed poorly when tested directly" and that break frequency needs individual
  adjustment. Sukun therefore keeps 20 seconds as a calm default but does not claim proven disease
  prevention. ([Digital Eye Strain: Updated Perspectives, 2024](https://pmc.ncbi.nlm.nih.gov/articles/PMC11416787/))
- For **human movement**, instructional animation can outperform static pictures: learners map
  observed motion onto their own body (mirror-neuron account), while static explanations can be
  better for mechanical systems. Sukun uses animation only for body movement, never as decoration.
  ([Learning hand manipulative tasks](https://www.sciencedirect.com/science/article/abs/pii/S0747563208002240))
- Therefore every phase now shows a **graphical movement direction**, a **phase countdown**, and
  pacing that leaves time to read and perform the movement.

## What changed

- **Windows 1.2.1** resolves all thirteen exercises from shared Lottie JSON under `motion/`, rendered
  with `SkiaSharp.Skottie` through `ExerciseMotion` / `LottieExerciseAnimation`.
- `ExerciseAnimation` remains the native fallback for a missing or unreadable asset.
- Twelve clinical stretches and the 20-20-20 eye reset each have a hand-authored 4-second loop with a
  dotted movement path, a warm direction arrow, and a reduced-motion frame.
- The asset set is documented by `motion/manifest.json`; the app uses the exercise id as the file
  key, so adding a new exercise does not require a renderer change.
- The original fallback control still draws a calm schematic figure and an animated direction cue for:
  - eye gaze / blink / brow softening;
  - chin glide and lateral neck tilt;
  - scapular retraction and chest opening;
  - wrist/nerve glide;
  - seated thoracic rotation;
  - standing back extension, split-stance hip stretch, figure-4, quad stretch and calf raise;
  - walking gait.
- The control runs at display refresh rate with easing while the 5 Hz overlay clock advances, and
  falls back to a static pose when Windows **reduced motion** is enabled.
- The overlay shows `PhaseRemainingText` so no phase disappears before the user can act.
- **Chin tucks** changed from 6 × 3-second holds to **4 × 5-second holds with 3-second releases**
  (32 seconds), matching the 10–30-second hold range and 2–4 repetition guidance.
- **Calf raises** changed from 3-second rises to **4-second rises and 4-second lowers** (34 seconds).
- Existing 10–17-second neck/chest/twist/hip holds already sit in the evidence range and were kept.

## Design constraints

- The figure is abstract, high-contrast and non-medical; no injury risk is implied.
- Phase text remains the source of truth for accessibility and screen readers; the animation is
  supplementary and marked with the phase headline as its automation name.
- Reduced motion and high-contrast palettes are respected.
- Pacing is authored in the exercise library (single source of truth), not hard-coded in the view.

![Guided exercise animation with phase countdown](screenshots/exercise-animation.png)
