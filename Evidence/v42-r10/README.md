# Hanae · Unity Player v42 · R10

[Character source](../../ArtSource/Ronin2/Hanae.md) · [Portrait](Portrait.png) · [Outfit](Costume.png) · [Arena](Arena.png) · [Movement](Stops.png)

Windows Player measurements from 17 December 2026, Unity 6000.3.29f1. R9 is the motion reference in the images. [R8 on v42](../v42-r8/) is the gameplay reference. No training or bot changes in this pass.

| Check | Observations |
| --- | --- |
| [Replay and simulation](Regression.csv) | Seed 1, seven pairs of 40 matches. All seven match tables and all seven decision tables match v42 by SHA-256. 280 matches and 109,140 decisions. |
| Visible and headless | Same seed, seven pairs of four matches. Identical output in 28 matches and 11,204 decisions. |
| [Controller selection](Selection.csv) | Four bots playing either side against a player or a mirror bot. All 12 cases passed. Neither RL model is present. |
| [Pose timing](Time-alignment.csv) | 13 recorded simulation and placement fields matched R9 across 1,212 frames in 15 clips. |
| [Mesh contacts](SurfaceContacts.csv) | No intersection detected for seven tested surface pairs on every third frame (404 samples). Other frames and cloth overlaps remain untested. |

[Footwork](Footwork.csv), [coverage](Coverage.csv), [common contacts](MatchedContacts.csv), [airborne intervals](Airborne.csv) and [summary](Summary.csv) use adjacent samples of the same shoe, within 15 mm of the floor in both frames. The 25 mm threshold is a project diagnostic. The largest horizontal RMS movement was 19.29 mm for R10 and 17.66 mm for R9. Their eligible sample counts differ.

[Repeat captures](Recapture.csv) compare the installed Player with the tested package. Pose-controlled shots differ by at most 0.204 per RGB channel out of 255 on average. The menu camera moves and live selections draw new spawn points. Replay hashes are the simulation check.
