// ExperimentConfig.cs
// The JSON experiment file. Every field here can be edited in the .json on the headset
// (Android/data/<package>/files/AVMotionConfigs/) without rebuilding the app.
// Enum-like settings are strings so the file stays human-readable; they are checked by
// ConfigValidator before the session starts. See README_AVMotionVR.md for the full reference.
//
// Serialised with Unity's JsonUtility: public fields only, no dictionaries, no nulls.
// A field missing from the JSON takes the default written here.

using System;

namespace AVMotion
{
    [Serializable]
    public class ExperimentConfig
    {
        public string name = "Untitled";
        public string description = "";
        public SessionSettings session = new SessionSettings();
        public StimulusSettings stimulus = new StimulusSettings();
        public ResponseSettings response = new ResponseSettings();
        public FeedbackSettings feedback = new FeedbackSettings();
        public MonitoringSettings monitoring = new MonitoringSettings();
        public EEGSettings eeg = new EEGSettings();
        public BlockConfig[] blocks = new BlockConfig[0];
    }

    [Serializable]
    public class SessionSettings
    {
        public int seed = 0;                        // 0 = derive from participant + session + clock (logged)
        public string blockOrder = "asListed";      // asListed | randomWithinGroups | latinSquareWithinGroups
        public string welcomeText =
            "Welcome.\n\nKeep your eyes on the red cross and your head still during every trial.\n" +
            "Respond as quickly and accurately as you can.\n\nPress A or X to continue.";
        public string endText = "All done. Thank you!\n\nPlease remove the headset.";
        public bool allowResume = true;
    }

    /// Everything that defines the physical stimulus. Block overrides and within-block factors
    /// address these fields by path, e.g. "visual.speedDegPerSec", "av.soaMs", "timing.stimulusDurationSec".
    [Serializable]
    public class StimulusSettings
    {
        public StimulusSettings Clone() => new StimulusSettings { visual = visual.Clone(), auditory = auditory.Clone(), av = av.Clone(), timing = timing.Clone(), staticStim = staticStim.Clone() };
        public VisualSettings visual = new VisualSettings();
        public AuditorySettings auditory = new AuditorySettings();
        public AVSettings av = new AVSettings();
        public TimingSettings timing = new TimingSettings();
        public StaticStimSettings staticStim = new StaticStimSettings();   // static and pan-alignment blocks only
    }

    /// Stimulus settings for taskType "static" and "panAlignment" blocks (Pilot v0). Motion blocks ignore them.
    /// Visual: a Gaussian cloud of dots drawn with the RDK dot settings (size, colours). Auditory: a band-passed
    /// noise burst with the motion stimulus's filter, level and pan law, at a fixed pan position.
    /// A and V always have the same duration.
    [Serializable]
    public class StaticStimSettings
    {
        public StaticStimSettings Clone() => (StaticStimSettings)MemberwiseClone();
        public float durationSec = 0.1f;             // A and V duration (always identical)
        public float rampSec = 0.005f;               // auditory on/off ramps
        public float levelRoveDb = 3f;               // overall auditory level roved uniformly by +/- this much per trial
        public int cloudDotCount = 20;               // dots in the visual cloud
        public float cloudSdDeg = 14f;               // horizontal SD of the cloud (deg); sets visual reliability (Rohe & Noppeney low-reliability cloud)
        public float cloudSdYDeg = 2f;               // vertical SD (deg); <= 0 = same as cloudSdDeg. Small: a horizontal band, since only left/right matters
        public bool recenterCloud = false;           // false: the cloud's centre varies around the target by SD/sqrt(n) (logged as cloud_centroid_deg); true: centre exactly on target
        public float lightSizeDeg = 0.6f;            // pan-alignment "light": one disc of this diameter
        public float lightElevationDeg = -2f;        // light drawn this far below fixation so the cross never hides it
        public string responseMode = "singleInterval"; // singleInterval (left/right of fixation); twoIFC is not built yet
        public string panMapSource = "participant";  // participant (map saved by the pan-alignment block) | linear (testing only)
        public float linearPanRangeDeg = 30f;        // linear source: pan 0 / 1 at -/+ this azimuth
        public float maxAzimuthDeg = 30f;            // validator limit on |azimuth|
    }

    [Serializable]
    public class VisualSettings
    {
        public VisualSettings Clone() => (VisualSettings)MemberwiseClone();
        // Aperture
        public string apertureShape = "circle";     // circle | square
        public float apertureDiameterDeg = 14f;     // circle diameter or square side
        public float apertureCenterAzDeg = 0f;      // aperture centre relative to fixation (+ right)
        public float apertureCenterElDeg = 0f;      // (+ up)
        // Dots
        public float dotDensity = 0.765f;           // dots / deg^2 visible (CRT version: 150 / 14^2)
        public int dotCount = 0;                    // > 0 overrides density: expected number visible in the aperture
        public float dotDiameterDeg = 0.2f;
        public string dotColor = "#FFFFFF";
        public string dotColor2 = "#000000";        // second dot colour (mixed polarity)
        public float fractionColor2 = 0f;           // 0 = all dotColor, 0.5 = half each, 1 = all dotColor2
        public string backgroundColor = "#000000";
        // Motion
        public float speedDegPerSec = 20f;
        public string algorithm = "limitedLifetime"; // limitedLifetime | shadlen3
        public float dotLifetimeSec = 0.15f;         // limitedLifetime only; <= 0 = unlimited
        public string noiseType = "randomDirection"; // randomDirection | randomWalk | randomPosition
        public string signalSelection = "fixed";     // fixed (signal slots fixed, dots refreshed by lifetime) | redraw (new signal subset every frame)
        public float fieldMarginDeg = 1f;            // wrapping field extends this far beyond the aperture
        public float fixationExclusionDeg = 0f;      // no dots drawn within this radius of fixation
        // Viewing geometry & fixation
        public float viewingDistanceM = 1.2f;
        public float fixationSizeDeg = 0.5f;
        public float fixationThicknessDeg = 0.08f;
        public string fixationColor = "#FF0000";
    }

    [Serializable]
    public class AuditorySettings
    {
        public AuditorySettings Clone() => (AuditorySettings)MemberwiseClone();
        public float durationSec = -1f;              // <= 0: same as timing.stimulusDurationSec
        public float rampSec = 0.010f;
        public float leadSilenceSec = 0f;
        public float noiseInterauralCorrelation = 0.5f;
        public string panLaw = "equalPower";         // equalPower | linear
        public float panStart = 0f;                  // pan position at onset for RIGHTWARD motion (0 = full left, 1 = full right)
        public float panEnd = 1f;                    // pan position at offset for rightward motion (mirrored for leftward)
        public float lowCutHz = 0f;                  // 0 = no high-pass
        public float highCutHz = 0f;                 // 0 = no low-pass
        public float levelDb = 0f;                   // re referenceGain; calibrate SPL at the ear
        public float referenceGain = 0.12f;
    }

    [Serializable]
    public class AVSettings
    {
        public AVSettings Clone() => (AVSettings)MemberwiseClone();
        public float soaMs = 0f;                     // auditory onset minus visual onset (+ = audio later)
    }

    [Serializable]
    public class TimingSettings
    {
        public TimingSettings Clone() => (TimingSettings)MemberwiseClone();
        public float stimulusDurationSec = 0.7f;     // visual duration (and auditory if auditory.durationSec <= 0)
        public float preStimulusMinSec = 0f;         // fixation-only period before each stimulus (uniform min..max)
        public float preStimulusMaxSec = 0f;
        public bool allowResponseDuringStimulus = true;
        public bool waitForResponse = false;         // false: fixed response window (CRT version); true: wait for a response
        public float responseWindowMinSec = 1.5f;    // after stimulus offset (fixed-window mode)
        public float responseWindowMaxSec = 2.5f;
        public float responseDeadlineSec = 0f;       // waitForResponse mode; 0 = no deadline
        public float postResponseSec = 0.5f;         // waitForResponse mode: blank fixation after the response
        public float scheduleLeadSec = 0.15f;        // audio DSP scheduling lead
        public float avOffsetCalibrationMs = 0f;     // measured hardware A-V offset correction (+ = delay audio)
        public float fallbackRefreshHz = 90f;
    }

    [Serializable]
    public class ResponseSettings
    {
        // The two response options as motion directions (deg; 0 = right, 90 = up):
        // option[0] = LEFT trigger, option[1] = RIGHT trigger. Target = option closest to the cued direction.
        public float[] optionDirectionsDeg = { 180f, 0f };
        public string mapping = "fixed";             // fixed | swapped | byParticipantParity (odd participants swapped)
        public bool collectConfidence = false;
        public int confidenceLevels = 4;
        public float confidenceTimeoutSec = 4f;
        public string confidencePrompt = "How confident are you?\nThumbstick to choose, A or X to confirm.";
    }

    [Serializable]
    public class FeedbackSettings
    {
        public float correctToneHz = 2000f;
        public float incorrectToneHz = 800f;
        public float toneDurationSec = 0.1f;
        public float toneGain = 0.1f;
        public bool fixationColorFeedback = false;   // fixation briefly turns green/red
        public float fixationFeedbackSec = 0.3f;
    }

    [Serializable]
    public class MonitoringSettings
    {
        public float headRotationFlagDeg = 2f;
        public bool useEyeTracking = false;
        public float gazeFlagDeg = 2.5f;
        public bool repeatFlaggedTrials = false;     // re-queue flagged trials at the end of the block (constant stimuli)
        public int maxRepeatsPerTrial = 1;
    }

    [Serializable]
    public class EEGSettings
    {
        public bool syncPatch = false;               // photodiode patch: white during the visual stimulus, black otherwise
        public float syncPatchAzDeg = -30f;
        public float syncPatchElDeg = -25f;
        public float syncPatchSizeDeg = 3f;
        public int syncPatchFrames = 0;              // 0 = whole stimulus; > 0 = only the first N frames
        public bool syncPatchOnAudioOnly = true;     // also flash on auditory-only trials (marks audio onset)
        public bool lslMarkers = false;              // requires LSL4Unity and the AVMOTION_LSL scripting define
        public string lslStreamName = "AVMotionMarkers";
    }

    [Serializable]
    public class BlockConfig
    {
        public string name = "Block";
        public string instructions = "Report the direction of motion.\n\nPress A or X to start.";
        public string cue = "none";                  // none | auditory | visual | both  (which modality defines the correct answer in AV)
        public string[] modalities = { "V" };        // any of A, V, AV; more than one = interleaved within the block
        public string method = "constant";           // constant | staircase
        public int repeats = 1;                      // run this block n times in a row
        public bool feedback = false;
        public int breakEvery = 0;
        public bool isPractice = false;
        public float practiceCriterion = 0f;         // repeat practice until proportion correct >= this (0 = no criterion)
        public int maxPracticeRepeats = 3;
        public string counterbalanceGroup = "";      // consecutive blocks sharing a group are reordered per session.blockOrder
        public string counterbalanceUnit = "";       // consecutive blocks in a group sharing a unit move together (e.g. a practice and its task)
        public string taskType = "motion";           // motion (default; the existing task) | static | panAlignment | audioPan
        public string report = "";                   // "" = use cue (existing behaviour) | A | V | event (sets the correct answer on AV trials)

        // Directions (deg; 0 = right, 180 = left, 90 = up). Auditory motion is left/right only.
        public float[] directionsDeg = { 0f, 180f };

        // Constant stimuli
        public CoherenceSet visualCoherences = new CoherenceSet();
        public CoherenceSet auditoryCoherences = new CoherenceSet();
        public string avPairing = "matched";         // matched (level i with level i) | crossed (all combinations)
        public int trialsPerCondition = 10;          // per modality x coherence x direction x factor level
        public int incongruentPerCondition = 0;      // AV: extra trials with auditory direction opposite to visual
        public int noiseTrialsPerModality = 0;       // 0% coherence trials per modality (x factor levels drawn at random)
        public string ordering = "random";           // random | maxRun | balancedTransitions
        public int maxRunLength = 4;                 // maxRun: longest run of the same direction
        public string balanceOn = "direction";       // balancedTransitions: direction | modality | condition

        // Static task (taskType "static"): signed azimuths re fixation (deg, + = right), crossed with modalities.
        // AV trials set the auditory and visual azimuths separately (equal in Pilot v0).
        public float[] azimuthsDeg = { 0f, -2f, 2f, -5f, 5f, -10f, 10f };

        // Auditory-only pan check (taskType "audioPan"): noise bursts at these raw pan values (0 = left, 0.5 = centre,
        // 1 = right), "left or right of straight ahead?". No pan map; correct answer = side of 0.5.
        public float[] pans = { 0.3f, 0.35f, 0.4f, 0.45f, 0.5f, 0.55f, 0.6f, 0.65f, 0.7f };

        // Pan alignment (taskType "panAlignment")
        public PanAlignmentConfig panAlignment = new PanAlignmentConfig();

        // Staircases (one per modality, randomly interleaved)
        public StaircaseConfig staircase = new StaircaseConfig();

        // Stimulus changes for this block only, and within-block factors (crossed with conditions)
        public ParamOverride[] overrides = new ParamOverride[0];
        public Factor[] factors = new Factor[0];
    }

    /// "Was the sound left or right of the light?" with the light at each azimuth and the pan varied around a
    /// linear first guess. The block fits a PSE per light and saves the participant's pan-to-degree map.
    [Serializable]
    public class PanAlignmentConfig
    {
        public float[] lightAzimuthsDeg = { -16f, -8f, 0f, 8f, 16f };
        public float[] panOffsets = { -0.3f, -0.2f, -0.1f, 0f, 0.1f, 0.2f, 0.3f };   // added to the guessed pan for each light
        public float guessPanPerDeg = 0.5f / 30f;    // first guess: pan = 0.5 + guessPanPerDeg * azimuth
    }

    [Serializable]
    public class CoherenceSet
    {
        public string mode = "list";                 // list | linear | log | thresholdScaled
        public float[] values = { 0.05f, 0.1f, 0.2f, 0.4f };   // list mode
        public int nLevels = 5;                       // linear / log
        public float min = 0.02f;
        public float max = 0.64f;
        public string thresholdKey = "";              // thresholdScaled: e.g. "A" or "V" (saved by an earlier staircase block)
        public float[] multipliers = { 0.5f, 1f, 2f };
    }

    [Serializable]
    public class StaircaseConfig
    {
        public string type = "weighted";             // weighted (CRT version) | nDown1Up | quest
        public float startCoherence = 1f;
        public float stepFactor = 1.41421356f;
        public float minCoherence = 0.005f;
        public float maxCoherence = 1f;
        // weighted: after correct lower with pLower, after error raise with pRaise
        public float pLowerAfterCorrect = 1f / 3f;
        public float pRaiseAfterIncorrect = 2f / 3f;
        // nDown1Up
        public int nDown = 2;
        // stopping (weighted / nDown1Up)
        public int reversalsToStop = 30;
        public int reversalsForThreshold = 10;       // threshold = geometric mean of the last n reversal values
        // QUEST (Watson & Pelli 1983), in log10(coherence)
        public float questPriorThreshold = 0.15f;    // prior mean threshold (coherence)
        public float questPriorSdLog10 = 0.5f;
        public float questBeta = 3.5f;
        public float questDelta = 0.01f;
        public float questGamma = 0.5f;
        public float questTargetPCorrect = 0.75f;    // trial placement target
        public int questTrials = 60;
        public float questStopSdLog10 = 0f;          // > 0: stop early when posterior SD falls below this
        // all types
        public int maxTrials = 400;
        public float noiseTrialProbability = 0f;     // 0% catch trials (do not update the staircase)
        public bool saveThreshold = true;            // thresholds saved under the modality name (A, V, AV) for thresholdScaled sets
        public string thresholdKeyPrefix = "";       // e.g. "pre_" -> keys pre_A, pre_V
    }

    [Serializable]
    public class ParamOverride
    {
        public string key = "visual.speedDegPerSec";
        public float value = 20f;
        public string text = "";                     // for string fields (e.g. "visual.noiseType"); used when non-empty
    }

    [Serializable]
    public class Factor
    {
        public string key = "visual.speedDegPerSec";
        public float[] values = { 10f, 20f };
    }
}
