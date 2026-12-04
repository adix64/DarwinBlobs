using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using BatGizmo;
using UnityEngine;
using UnityEngine.UI;

public partial class DarwinGame
{
    internal IEnumerator ProbeSeededEcology(DarwinSeedEcologyProbe.Report report, BGChallengeDescriptor descriptor)
    {
        const float Timeout = 155;
        var shell = BGShell.I;
        var nativeCollider = player.t.GetComponentsInChildren<Collider>(true);
        SeedProbeRequire(SpermvilleEcologyPlan.Creatures == npcs.Count &&
            SpermvilleEcologyPlan.Nutrients + 1 == food.Count && nativeCollider.Length > 0 &&
            Array.TrueForAll(nativeCollider, c => !c.enabled) && player.t.Find("PlayerMesh") && player.visual,
            "seed uses the native 30 pooled actors, disabled legacy colliders and original rendered player");
        report.nativeActors = npcs.Count;
        report.nativeFood = food.Count;
        report.disabledPlayerColliders = nativeCollider.Length;
        var main = Path.Combine(Application.persistentDataPath, "BGAutoTest", "bgsave.json");
        BGSave.WipeAll();
        if (!report.virgin)
        {
            BGSave.SetInt("coins", 137);
            BGSave.SetInt("best", 2100);
            BGSave.SetInt("bg.runs", 41);
            BGSave.SetFloat("s.blobs_eaten", 67);
            BGSave.SetBool("discovery.v1.first_prey", true);
            BGSave.SetBool("ms.c.legacy_fixture.1", true);
            BGSave.SetString("spermville.seed.fixture", "keep");
        }
        // The ordinary menu initializes the daily board on a fresh profile.
        // Establish that baseline before the seed selection, including in the virgin case.
        shell.ShowMenu();
        BGSave.Flush();
        var originalState = DarwinSeedEcologyProbe.ReadSave(main);
        report.saveBefore = DarwinSeedEcologyProbe.Fingerprint(originalState);
        report.baselineMissionDay = BGSave.GetInt("ms.day", -1);
        SeedProbeRequire(report.baselineMissionDay >= 0 && originalState.ContainsKey("ms.day"),
            "ordinary Menu initializes and saves the mission board before the seed trial");
        SeedProbeRequire(!report.virgin || !BGSave.Has("bg.runs") && !BGSave.Has("coins") && !BGSave.Has("best"),
            "virgin run count, wallet and best start absent after the ordinary Menu");
        if (report.shiftVisuals)
        {
            seedFixtureVisualSalt = 0x5c18d739;
            for (int i = 0; i < 384; i++) _ = UnityEngine.Random.value;
            var visual = new BGCalendarRng(739994);
            for (int i = 0; i < 77; i++) visual.NextUInt();
        }
        SeedProbeRequire(MilestoneActiveSecondsOverride == null &&
            !shell.TryMilestone("Fixture", "Menu must reject recovery"), "the menu keeps the default clock and rejects a milestone");
        SeedProbeRequire(SelectSeededEcology(descriptor), "menu selected the explicit daily or weekly seed");
        SeededEcologyEnded += result => report.terminals.Add(result.ToString());
        botActive = true;
        seedFixtureInput = () => Vector3.zero;
        ClickSeedProbeButton(shell.transform, BGLoc.T("play", "PLAY"));

        string expected = ActiveSeededEcology.GameplayKey();
        report.signature = DarwinSeedEcologyProbe.Digest(Encoding.UTF8.GetBytes(expected));
        report.id = descriptor.Id;
        report.renderSeed = SeededVisualSeed;
        SeedProbeRequire(!BGRun.Active && !BGRun.CalendarChallenge.HasValue && !BGRun.Continued,
            "opt-in used no Classic settlement or calendar ledger");
        SeedProbeRequire(MilestoneActiveSecondsOverride == 0 &&
            !shell.TryMilestone("Fixture", "Early recovery must reject"),
            "admitted launch clock starts at zero and the real SDK refuses early recovery");

        yield return null;
        yield return null;
        float ageBeforeStall = genAge;
        double stallStarted = Time.realtimeSinceStartupAsDouble;
        System.Threading.Thread.Sleep(225);
        yield return null;
        report.foregroundStallSeconds = (float)(Time.realtimeSinceStartupAsDouble - stallStarted);
        report.stallSimulatedSeconds = genAge - ageBeforeStall;
        SeedProbeRequire(report.stallSimulatedSeconds >= .2f &&
            Mathf.Abs(report.stallSimulatedSeconds - report.foregroundStallSeconds) < .07f,
            "a genuine foreground frame stall retains its real elapsed physics and adaptation time");

        // No injected damage or forced time. An idle player loses to an ordinary
        // live pursuer, and the typed terminal is raised exactly once.
        double until = Time.realtimeSinceStartupAsDouble + 18;
        while (seededResult == SeededEcologyResult.None && Time.realtimeSinceStartupAsDouble < until)
            yield return null;
        SeedProbeRequire(seededResult == SeededEcologyResult.Eaten && report.terminals.Count == 1 && seededIngress,
            $"ordinary idle contact did not produce the expected native failure ({seededResult}, age {genAge:F2}, focused {Application.isFocused})");
        report.idleFailureAt = genAge;
        var failedCard = seededResultLayer;
        shell.Back();
        SeedProbeRequire(shell.Current == BGShell.State.Paused && failedCard && !failedCard.gameObject.activeSelf,
            "Back pauses and hides the game-owned failure overlay");
        float failedAge = genAge, failedClock = seededActiveSeconds;
        // Let the original unscaled death floater finish before a retry capture.
        yield return new WaitForSecondsRealtime(1.1f);
        yield return new WaitForEndOfFrame();
        SeedProbeRequire(shell.Current == BGShell.State.Paused && seededResult == SeededEcologyResult.Eaten &&
            seededResultLayer == failedCard && failedCard && !failedCard.gameObject.activeSelf &&
            genAge == failedAge && seededActiveSeconds == failedClock,
            "the paused failure settled visually without advancing gameplay");
        ClickSeedProbeButton(shell.transform, BGLoc.T("resume", "RESUME"));
        SeedProbeRequire(shell.Current == BGShell.State.Playing && seededResultLayer == failedCard &&
            failedCard.gameObject.activeSelf && report.terminals.Count == 1,
            "native Resume preserves the same failure and controls without another result");
        report.failureBackResume = true;
        ClickSeedProbeButton(failedCard, BGLoc.T("restart", "RESTART"));
        yield return null;

        var firstPoint = food[0].position;
        var pauseAge = genAge;
        var pausedPlayer = player.t.position;
        shell.Pause();
        for (int i = 0; i < 20; i++) yield return null;
        SeedProbeRequire(shell.Current == BGShell.State.Paused && genAge == pauseAge && player.t.position == pausedPlayer &&
            seededResult == SeededEcologyResult.None, "pause freezes ecology movement, timing and outcome");
        report.pausedFrames = 20;
        ClickSeedProbeButton(shell.transform, BGLoc.T("restart", "RESTART"));
        SeedProbeRequire(report.terminals.Count == 2 && report.terminals[1] == "Abandoned" &&
            ActiveSeededEcology.GameplayKey() == expected && food[0].position == firstPoint && seededActiveSeconds == 0,
            "native pause Restart abandons once and restores the entire gameplay seed and opening");

        seedCystThreats ??= new SpermvilleSeedTactics.CystThreat[SpermvilleEcologyPlan.Creatures];
        seedFixtureInput = () =>
        {
            Vector3 steering = SeedProbeSteering(report.controlledLoss);
            RecordBloomCystStep(report, steering);
            return steering;
        };
        for (int g = 1; g <= SpermvilleEcologyPlan.Visits; g++)
        {
            var stage = RecordSeedProbeOpening(report, expected);
            ScreenCapture.CaptureScreenshot(Path.Combine(report.outputDirectory, $"visit-{g}.png"));
            if (g == 4)
            {
                double milestoneWait = Time.realtimeSinceStartupAsDouble + 7;
                while (shell.Current != BGShell.State.Recovery && Time.realtimeSinceStartupAsDouble < milestoneWait)
                    yield return null;
                SeedProbeRequire(shell.Current == BGShell.State.Recovery && seededMilestones == 1 && genAge == 0,
                    "the three real choices opened the authentic lineage milestone");
                float before = seededActiveSeconds;
                report.admittedSecondsAtRecovery = MilestoneActiveSecondsOverride ?? -1f;
                report.shellSecondsAtRecovery = shell.ActiveSegmentSeconds;
                report.generationAgeAtRecovery = genAge;
                SeedProbeRequire(report.admittedSecondsAtRecovery >= 72f &&
                    (!report.clockStress || report.shellSecondsAtRecovery < 40f) &&
                    !shell.TryMilestone("Fixture", "Duplicate recovery must reject"),
                    "only the admitted gameplay clock opens the real recovery and duplicate admission is rejected");
                var recovery = shell.transform.GetComponentsInChildren<RectTransform>();
                SeedProbeRequire(Array.Exists(recovery, p => p.name == "MilestoneRecovery"),
                    "the native lineage recovery card is rendered");
                yield return new WaitForSecondsRealtime(.8f);
                ScreenCapture.CaptureScreenshot(Path.Combine(report.outputDirectory, "three-evolution-recovery.png"));
                SeedProbeRequire(seededActiveSeconds == before, "the native lineage break does not consume active time");
                while (shell.Current == BGShell.State.Recovery && Time.realtimeSinceStartupAsDouble < milestoneWait)
                    yield return null;
                SeedProbeRequire(shell.Current == BGShell.State.Playing && seededMilestoneResumes == 1 &&
                    seededSegmentStart == before && MilestoneActiveSecondsOverride >= 0 &&
                    MilestoneActiveSecondsOverride < .12f,
                    "the native lineage callback resumes once and starts a fresh admitted gameplay epoch");
            }

            var traceHunter = npcs[SpermvilleEcologyPlan.Creatures - 1];
            int oldPhase = -1;
            double deadline = Time.realtimeSinceStartupAsDouble + Timeout;
            while (!choosing && seededResult == SeededEcologyResult.None && Time.realtimeSinceStartupAsDouble < deadline)
            {
                if (report.controlledLoss && g == 3 && seededIngress && traceHunter.alive && currentRide >= SpermvilleEcologyPlan.RideSeconds &&
                    !report.hunterRecycled)
                {
                    SeedProbeRequire(seededNearMisses == 0 && ObjectiveReady, "actual current is already earned without dodge credit");
                    // Failure injection only. This is the real recycle route used for
                    // a lost actor and after a swallowed actor's animation ends.
                    float separation = Vector3.Distance(player.t.position, traceHunter.t.position);
                    stage.hunterPhases.Add(FormattableString.Invariant($"recycle:{genAge:F3}:{separation:F3}"));
                    stage.minimumHunterClearance = separation - SpermvilleEcologyPlan.ContactRadius(player.size, traceHunter.size);
                    Respawn(traceHunter, false);
                    SeedProbeRequire(!traceHunter.alive && !traceHunter.t.gameObject.activeSelf && ObjectiveReady,
                        "the same current objective stays available after the sole hunter is lost");
                    report.hunterRecycled = true;
                    report.recycleAge = genAge;
                    ScreenCapture.CaptureScreenshot(Path.Combine(report.outputDirectory, "controlled-hunter-loss.png"));
                }
                if (traceHunter.alive && oldPhase != traceHunter.huntState)
                {
                    oldPhase = traceHunter.huntState;
                    if (stage.hunterPhases.Count < 20)
                        stage.hunterPhases.Add(FormattableString.Invariant($"{oldPhase}:{genAge:F3}:{Vector3.Distance(player.t.position, traceHunter.t.position):F3}"));
                    if (g == 3 && oldPhase == 1 && stage.hunterTells++ == 0)
                        ScreenCapture.CaptureScreenshot(Path.Combine(report.outputDirectory, "hunter-windup.png"));
                    if (g == 3 && oldPhase == 2 && stage.hunterLunges++ == 0)
                        ScreenCapture.CaptureScreenshot(Path.Combine(report.outputDirectory, "hunter-lunge.png"));
                }
                if (g == 2 && DiagnosticBloomTarget && !stage.cystSeen)
                {
                    stage.cystSeen = true;
                    ScreenCapture.CaptureScreenshot(Path.Combine(report.outputDirectory, "golden-cyst.png"));
                }
                if (traceHunter.alive && traceHunter.size > player.size * EatRatio(false))
                    stage.minimumHunterClearance = Mathf.Min(stage.minimumHunterClearance,
                        Vector3.Distance(traceHunter.t.position, player.t.position) -
                        SpermvilleEcologyPlan.ContactRadius(player.size, traceHunter.size));
                if (!DiagnosticFinite) throw new InvalidOperationException("Native ecosystem lost finite geometry.");
                yield return null;
            }

            stage.activeSeconds = genAge;
            stage.nutrients = foodEaten - genFoodStart;
            stage.size = player.size;
            stage.target = targetSize;
            stage.prey = eaten - stage.prey;
            stage.currentSeconds = currentRide;
            stage.cystEaten = cystThisGen;
            stage.evadedLunges = seededNearMisses;
            SeedProbeRequire(choosing && cardLayer && player.alive && seededIngress && genAge >= MinimumStageSeconds &&
                genAge < MinimumStageSeconds + 4f && player.size >= targetSize,
                $"visit {g} did not reach a real, on-time evolution (age {genAge:F2}, size {player.size:F2}/{targetSize:F2}, nutrients {stage.nutrients}, prey {stage.prey}, result {seededResult})");
            if (g == 1) SeedProbeRequire(stage.prey > 0, "ordinary mouth contact caught real native prey");
            if (g == 2) SeedProbeRequire(stage.cystSeen && stage.cystEaten, "the real timed cyst was deliberately collected");
            if (g == 3)
            {
                SeedProbeRequire(currentRide >= SpermvilleEcologyPlan.RideSeconds, "ordinary swimming earned four seconds of actual current");
                if (report.controlledLoss)
                    SeedProbeRequire(report.hunterRecycled && seededNearMisses == 0 && !traceHunter.alive,
                        "the controlled loss case reaches the genuine chooser with no hunter or dodge credit");
                else
                    SeedProbeRequire(seededNearMisses > 0 && hunterTells > 0 && hunterLunges > 0 && stage.minimumHunterClearance > 0,
                        "ordinary steering escaped the live committed strike without a bite");
            }
            if (g == 1)
            {
                float before = seededActiveSeconds;
                shell.Pause();
                for (int i = 0; i < 12; i++) yield return null;
                SeedProbeRequire(choosing && !cardLayer.gameObject.activeSelf && seededActiveSeconds == before,
                    "pausing an actual choice preserves its pending native state");
                shell.Resume();
            }
            yield return new WaitForSecondsRealtime(.8f);
            var chooser = cardLayer;
            var choices = chooser.GetComponentsInChildren<Button>();
            SeedProbeRequire(choices.Length == 3 && Array.TrueForAll(choices, button => button.interactable),
                "ordinary mutation chooser has three real enabled buttons");
            float shotAge = genAge, shotClock = seededActiveSeconds;
            int shotFrame = Time.frameCount;
            string shotPath = Path.Combine(report.outputDirectory, $"adaptation-{g}.png");
            SeedProbeRequire(!File.Exists(shotPath), "adaptation evidence requires a new native capture");
            ScreenCapture.CaptureScreenshot(shotPath);
            yield return new WaitForEndOfFrame();
            yield return null;
            double shotDeadline = Time.realtimeSinceStartupAsDouble + 4;
            while (!SeedProbeCaptureReady(shotPath) && Time.realtimeSinceStartupAsDouble < shotDeadline)
                yield return null;
            var stillVisible = chooser.GetComponentsInChildren<Button>();
            SeedProbeRequire(SeedProbeCaptureReady(shotPath) && Time.frameCount > shotFrame &&
                choosing && cardLayer == chooser && chooser.gameObject.activeInHierarchy && gen == g &&
                genAge == shotAge && seededActiveSeconds == shotClock && stillVisible.Length == 3 &&
                Array.TrueForAll(choices, button => button && button.interactable && Array.IndexOf(stillVisible, button) >= 0),
                "a fresh rendered image preserves the same paused native chooser and all three controls before selection");
            int[] levels = muts.ConvertAll(m => m.lv).ToArray();
            int choice = PreferredSeedProbeChoice(choices);
            foreach (var button in choices) stage.options.Add(SeedProbeChoiceTitle(button));
            choices[choice].onClick.Invoke();
            if (g == 4)
            {
                choices[choice].onClick.Invoke();
                BotForceEnd();
                SeedProbeRequire(seededResult == SeededEcologyResult.Complete && report.terminals.Count == 3,
                    "a stale choice and late gameplay end cannot settle the terminal twice");
                report.lateTerminalCallbacksRejected = true;
            }
            for (int i = 0; i < muts.Count; i++)
                if (muts[i].lv == levels[i] + 1) stage.mutation = muts[i].id;
            SeedProbeRequire(stage.mutation != null && seededVisitsCompleted == g,
                "one native choice applied one mutation and advanced exactly one visit");
        }

        report.totalActiveSeconds = seededActiveSeconds;
        report.milestones = seededMilestones;
        report.milestoneResumes = seededMilestoneResumes;
        SeedProbeRequire(seededResult == SeededEcologyResult.Complete && report.terminals.Count == 3 &&
            seededVisitsCompleted == 4 && seededMilestones == 1 && seededActiveSeconds >= 100 &&
            seededActiveSeconds <= SpermvilleEcologyPlan.RunLimit && !BGRun.Active &&
            !BGRun.CalendarChallenge.HasValue && BGRun.Score == 0 && BGRun.Coins == 0,
            "four eligible native choices completed this seed contract once without any settlement");
        yield return new WaitForSecondsRealtime(.45f);
        ScreenCapture.CaptureScreenshot(Path.Combine(report.outputDirectory, "completed.png"));
        yield return null;
        var completedCard = seededResultLayer;
        // The SDK suppresses OS notifications during automated tests. Deliver its
        // actual lifecycle callback in this isolated player and restore the flag.
        var automation = BGAutoTest.Started;
        try
        {
            BGAutoTest.Started = false;
            shell.SendMessage("OnApplicationPause", true, SendMessageOptions.RequireReceiver);
        }
        finally { BGAutoTest.Started = automation; }
        SeedProbeRequire(shell.Current == BGShell.State.Paused && completedCard && !completedCard.gameObject.activeSelf,
            "the SDK application-pause callback hides the completed overlay without discarding it");
        yield return null;
        ClickSeedProbeButton(shell.transform, BGLoc.T("resume", "RESUME"));
        SeedProbeRequire(seededResultLayer == completedCard && completedCard.gameObject.activeSelf &&
            report.terminals.Count == 3 && shell.Current == BGShell.State.Playing,
            "native Resume keeps the same completion and no duplicate terminal was delivered");
        report.completionApplicationPauseResume = true;
        ClickSeedProbeButton(completedCard, BGLoc.T("home", "HOME"));
        seedFixtureInput = null;
        botActive = false;
        seedFixtureVisualSalt = 0;
        SeedProbeRequire(shell.Current == BGShell.State.Menu && ActiveSeededEcology == null && !seededEcologySelection.HasValue,
            "Home restores the ordinary pool and clears the opt-in");

        BGSave.Flush();
        var resultState = DarwinSeedEcologyProbe.ReadSave(main);
        report.saveAfter = DarwinSeedEcologyProbe.Fingerprint(resultState);
        if (report.virgin)
        {
            SeedProbeRequire(!originalState.ContainsKey("bg.runs") && resultState.TryGetValue("bg.runs", out string count) &&
                count == "0", "virgin SDK Begin/Abort materializes precisely a zero run count");
            report.virginZeroRunCount = true;
            originalState.Add("bg.runs", "0");
        }
        SeedProbeRequire(DarwinSeedEcologyProbe.Fingerprint(originalState) == report.saveAfter,
            "no other Classic, wallet, tutorial, mission, discovery or v1 state changed");
        report.finished = true;
    }

    internal IEnumerator ProbeMilestoneGates(DarwinSeedEcologyProbe.Report report, BGChallengeDescriptor descriptor)
    {
        // This isolated admission matrix supplies scalar test values. It never
        // represents an earned recovery or runs alongside the live-play witness.
        var shell = BGShell.I;
        var shellClock = typeof(BGShell).GetField("activeSegmentSeconds",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        SeedProbeRequire(shellClock != null, "current SDK exposes its usual private clock to this validation seam");
        void Check(string name, bool pass)
        {
            SeedProbeRequire(pass, "milestone guard " + name);
            report.milestoneGateChecks.Add(name);
        }
        Check("menu-refuses", !shell.TryMilestone("Fixture", "Menu"));
        shell.StartRun();
        BGRun.Abort();
        Check("classic-default-null", MilestoneActiveSecondsOverride == null);
        shellClock.SetValue(shell, 39.9f);
        Check("default-39.9-refuses", !shell.TryMilestone("Fixture", "Default"));
        shellClock.SetValue(shell, 40f);
        int callbacks = 0;
        Check("default-40-opens", shell.TryMilestone("Fixture", "Default", () => callbacks++));
        yield return WaitForGateCard(shell, () => callbacks);
        Check("default-native-card-once", callbacks == 1 && shell.Current == BGShell.State.Playing);

        shell.ShowMenu();
        Check("seed-selected", SelectSeededEcology(descriptor));
        shell.StartRun();
        shellClock.SetValue(shell, 100f);
        foreach (var sample in new[]
        {
            ("override-39.9-refuses", 39.9f), ("override-negative-refuses", -1f),
            ("override-nan-refuses", float.NaN), ("override-infinity-refuses", float.PositiveInfinity),
            ("override-negative-infinity-refuses", float.NegativeInfinity),
        })
        {
            seededActiveSeconds = sample.Item2;
            Check(sample.Item1, !shell.TryMilestone("Fixture", "Override"));
        }
        seededActiveSeconds = 40f;
        shell.Pause();
        Check("paused-refuses", !shell.TryMilestone("Fixture", "Paused"));
        shell.Resume();
        shell.Modal("Fixture", 500, 300);
        Check("modal-refuses", !shell.TryMilestone("Fixture", "Modal"));
        shell.CloseTop();
        shellClock.SetValue(shell, 0f);
        callbacks = 0;
        Check("override-40-opens-with-early-shell", shell.TryMilestone("Fixture", "Override", () => callbacks++));
        Check("recovery-refuses-duplicate", !shell.TryMilestone("Fixture", "Duplicate", () => callbacks++));
        yield return WaitForGateCard(shell, () => callbacks);
        Check("override-native-card-once", callbacks == 1 && shell.Current == BGShell.State.Playing);
        CleanupRun();
        shell.ShowMenu();
        report.finished = true;
    }

    static IEnumerator WaitForGateCard(BGShell shell, Func<int> callbacks)
    {
        RectTransform card = Array.Find(shell.transform.GetComponentsInChildren<RectTransform>(), r => r.name == "MilestoneRecovery");
        SeedProbeRequire(card && shell.Current == BGShell.State.Recovery, "the native milestone recovery card is visible");
        var button = card.GetComponentInChildren<Button>();
        double timeout = Time.realtimeSinceStartupAsDouble + 5;
        while (button && !button.interactable && Time.realtimeSinceStartupAsDouble < timeout) yield return null;
        SeedProbeRequire(button && button.interactable && callbacks() == 0, "native recovery waits for its real enabled button");
        button.onClick.Invoke();
        button.onClick.Invoke();
        yield return new WaitForSecondsRealtime(.8f);
    }

    DarwinSeedEcologyProbe.VisitRecord RecordSeedProbeOpening(DarwinSeedEcologyProbe.Report report, string expected)
    {
        SeedProbeRequire(ActiveSeededEcology.GameplayKey() == expected &&
            food[CystIndex].gameObject.activeSelf == false && !npcs[SpermvilleEcologyPlan.Creatures - 1].alive,
            "live opener retains the seed and has no immediate hunter/cyst overlap");
        for (int n = 0; n < SeededVisit.Prey.Length; n++)
        {
            var actor = npcs[n];
            SeedProbeRequire(actor.alive && actor.species == SeededVisit.Prey[n].Species &&
                Mathf.Abs(actor.size * 100 - SeededVisit.Prey[n].SizePercent) < .001f &&
                ((actor.t.position - seededVisitOrigin) - Water(SeededVisit.Prey[n].Position)).sqrMagnitude < .000001f,
                "authored prey pool matches emitted geometry and species");
        }
        for (int i = 0; i < SeededVisit.Food.Length; i++)
            SeedProbeRequire(food[i].gameObject.activeSelf &&
                ((food[i].position - seededVisitOrigin) - Water(SeededVisit.Food[i])).sqrMagnitude < .000001f,
                "authored food placement matches emitted geometry");
        var stage = new DarwinSeedEcologyProbe.VisitRecord {
            generation = gen, habitat = habitat, minimum = MinimumStageSeconds, prey = eaten,
            hunterScheduled = SeededVisit.HunterAtMilliseconds, cystScheduled = SeededVisit.CystAtMilliseconds,
        };
        report.stages.Add(stage);
        return stage;
    }

    internal bool SeedProbeClockStressLive => seededEcology != null && !lineageMilestonePending && SeededMotionActive;

    void RecordBloomCystStep(DarwinSeedEcologyProbe.Report report, Vector3 steering)
    {
        if (report.bloomCystTrace == null || habitat != 1 || genAge < 6f || genAge > 24f ||
            report.bloomCystTrace.Count >= DarwinSeedEcologyProbe.BloomCystTraceLimit) return;

        var cyst = food[CystIndex];
        var hunter = npcs[SpermvilleEcologyPlan.Creatures - 1];
        Vector3 toHunter = hunter.t.position - player.t.position;
        bool danger = hunter.alive && hunter.size > player.size * EatRatio(false);
        float contactRadius = SpermvilleEcologyPlan.ContactRadius(player.size, hunter.size);
        float fleeDistance = contactRadius + (hunter.huntState == 3 ? 1f : 2.4f);
        bool originalFlee = danger && toHunter.magnitude < fleeDistance;
        bool originalCyst = !originalFlee && !cystThisGen && cyst.gameObject.activeSelf;
        report.bloomCystTrace.Add(new DarwinSeedEcologyProbe.BloomCystStep
        {
            index = report.bloomCystTrace.Count,
            fixedSeconds = (float)SpermvilleEcologyPlan.FixedStep,
            generationAge = genAge,
            admittedSeconds = seededActiveSeconds,
            playerPosition = player.t.position,
            playerVelocity = player.vel,
            playerSize = player.size,
            cystActive = cyst.gameObject.activeSelf,
            cystEaten = cystThisGen,
            cystPosition = cyst.position,
            cystSeconds = cystT,
            cystCaptureRadius = SpermvilleEcologyPlan.CaptureRadius(player.size, true),
            hunterAlive = hunter.alive,
            hunterPosition = hunter.t.position,
            hunterVelocity = hunter.vel,
            hunterDesired = hunter.desired,
            hunterSize = hunter.size,
            hunterState = hunter.huntState,
            hunterContactRadius = contactRadius,
            hunterDistance = toHunter.magnitude,
            originalFleeDistance = fleeDistance,
            originalDanger = danger,
            originalFlee = originalFlee,
            originalCyst = originalCyst,
            steering = steering,
        });
    }

    SpermvilleSeedTactics.CystThreat[] seedCystThreats;

    Vector3 SeedProbeCystSteering(Vector3 cyst)
    {
        Vector3 position = player.t.position, awayFromNearest = Vector3.zero;
        float nearest = float.PositiveInfinity;
        int count = 0;
        foreach (var actor in npcs)
        {
            if (!actor.alive || actor.size <= player.size * EatRatio(false)) continue;
            seedCystThreats[count++] = new SpermvilleSeedTactics.CystThreat(ToWater(actor.t.position),
                ToWater(actor.vel), player.size, actor.size, actor.species, actor.huntState);
            var away = position - actor.t.position;
            if (away.sqrMagnitude < nearest)
            {
                nearest = away.sqrMagnitude;
                awayFromNearest = away;
            }
        }
        if (SpermvilleSeedTactics.TryBloomCystApproach(ToWater(position), ToWater(player.vel), player.size,
            Lv("flagella"), dashT, ToWater(cyst), cystT, seedCystThreats.AsSpan(0, count), out var steering))
            return Water(steering);
        return awayFromNearest.normalized;
    }

    Vector3 SeedProbeSteering(bool controlledLoss)
    {
        Vector3 position = player.t.position;
        var hunter = npcs[SpermvilleEcologyPlan.Creatures - 1];
        var toHunter = hunter.t.position - position;
        float distance = toHunter.magnitude;
        bool danger = hunter.alive && hunter.size > player.size * EatRatio(false);
        if (controlledLoss && habitat == 2 && currentRide < SpermvilleEcologyPlan.RideSeconds)
            return SeedProbeCurrentDirection(position);
        if (habitat == 1 && !cystThisGen && DiagnosticBloomTarget)
            return SeedProbeCystSteering(DiagnosticBloomTarget.position);
        if (danger)
        {
            if (habitat == 2 && seededNearMisses == 0)
            {
                var choice = SpermvilleSeedTactics.Escape(ToWater(toHunter), ToWater(hunter.strikeDir), true, hunter.huntState);
                return Water(choice) / (1 + .15f * Lv("flagella"));
            }
            float threat = SpermvilleEcologyPlan.ContactRadius(player.size, hunter.size) + (hunter.huntState == 3 ? 1f : 2.4f);
            if (distance < threat) return -toHunter.normalized;
        }
        if (genAge < 1f) return Vector3.forward;
        if (habitat == 2 && currentRide < SpermvilleEcologyPlan.RideSeconds &&
            (player.size >= targetSize || genAge > 12f))
        {
            return SeedProbeCurrentDirection(position);
        }
        if (player.size >= targetSize) return Vector3.zero;
        B prey = null;
        float bestPrey = 24f;
        foreach (var actor in npcs)
        {
            if (!actor.alive || player.size <= actor.size * EatRatio(true)) continue;
            var offset = actor.t.position - position;
            float cost = offset.sqrMagnitude * (actor.species == 2 ? 1.3f : 1);
            if (danger && (actor.t.position - hunter.t.position).sqrMagnitude < 9f) continue;
            if (cost < bestPrey) { prey = actor; bestPrey = cost; }
        }
        if (prey != null) return (prey.t.position + prey.vel * .12f - position).normalized;
        Transform nutrient = NearestFood();
        return nutrient ? (nutrient.position - position).normalized : currentDir;
    }

    Vector3 SeedProbeCurrentDirection(Vector3 position)
    {
        var offset = ToWater(position - seededVisitOrigin);
        var axis = SeededVisit.CurrentDirection;
        var across = SpermvilleSeedTactics.Side(axis);
        float targetLane = (Mathf.PI * .5f - genAge * .12f) / .34f;
        float correction = Mathf.Clamp((targetLane - System.Numerics.Vector2.Dot(offset, across)) * .45f, -.7f, .7f);
        return Water(SpermvilleSeedTactics.Unit(axis + across * correction));
    }

    static System.Numerics.Vector2 ToWater(Vector3 point) => new System.Numerics.Vector2(point.x, point.z);

    int PreferredSeedProbeChoice(Button[] buttons)
    {
        // Prefer useful native foraging and evasion mutations without changing the offered cards.
        foreach (var id in new[] { "metab", "camo", "magnet", "mouth", "flagella" })
        {
            var mutation = muts.Find(m => m.id == id);
            string label = BGLoc.T("mut_" + id, mutation.name);
            for (int i = 0; i < buttons.Length; i++)
                if (SeedProbeChoiceTitle(buttons[i]) == label) return i;
        }
        return 0;
    }

    static string SeedProbeChoiceTitle(Button button)
    {
        foreach (var label in button.GetComponentsInChildren<TMPro.TextMeshProUGUI>())
            if (!string.IsNullOrWhiteSpace(label.text)) return label.text;
        return "";
    }

    static void ClickSeedProbeButton(Transform root, string label)
    {
        var buttons = root.GetComponentsInChildren<Button>();
        var button = Array.FindLast(buttons, b => b.interactable && b.name == "Btn_" + label);
        SeedProbeRequire(button, $"native button {label} is visible and enabled");
        button.onClick.Invoke();
    }

    static bool SeedProbeCaptureReady(string path) => File.Exists(path) && new FileInfo(path).Length > 0;

    static void SeedProbeRequire(bool pass, string condition)
    {
        if (!pass) throw new InvalidOperationException(condition);
    }
}

/// <summary>Isolated standalone acceptance fixture. Steering uses the live movement/input/capture path.</summary>
public sealed class DarwinSeedEcologyProbe : MonoBehaviour
{
    public const int BloomCystTraceLimit = 1600;

    [Serializable]
    public struct BloomCystStep
    {
        public int index, hunterState;
        public float fixedSeconds, generationAge, admittedSeconds, playerSize, cystSeconds, cystCaptureRadius;
        public float hunterSize, hunterContactRadius, hunterDistance, originalFleeDistance;
        public bool cystActive, cystEaten, hunterAlive, originalDanger, originalFlee, originalCyst;
        public Vector3 playerPosition, playerVelocity, cystPosition, hunterPosition, hunterVelocity, hunterDesired, steering;
    }

    [Serializable]
    public sealed class VisitRecord
    {
        public int generation, habitat, nutrients, prey, evadedLunges, hunterTells, hunterLunges, hunterScheduled, cystScheduled;
        public float minimum, activeSeconds, size, target, currentSeconds, minimumHunterClearance = 100;
        public bool cystEaten, cystSeen;
        public string mutation;
        public List<string> options = new List<string>(), hunterPhases = new List<string>();
    }

    [Serializable]
    public sealed class Report
    {
        public string id, signature, error, saveBefore, saveAfter;
        [NonSerialized] public string outputDirectory;
        public bool finished, shiftVisuals, virgin, virginZeroRunCount, controlledLoss, hunterRecycled, clockStress;
        public bool failureBackResume, completionApplicationPauseResume, lateTerminalCallbacksRejected, milestoneGatesOnly;
        public int nativeActors, nativeFood, disabledPlayerColliders, milestones, milestoneResumes, pausedFrames, renderSeed, stressStalls;
        public int baselineMissionDay = -1;
        public float totalActiveSeconds, idleFailureAt, foregroundStallSeconds, stallSimulatedSeconds;
        public float shellSecondsAtRecovery, admittedSecondsAtRecovery, generationAgeAtRecovery, recycleAge;
        public List<string> terminals = new List<string>(), milestoneGateChecks = new List<string>();
        public List<VisitRecord> stages = new List<VisitRecord>();
        public List<BloomCystStep> bloomCystTrace;
    }

    [Serializable]
    sealed class Save
    {
        public List<string> k = new List<string>(), v = new List<string>();
    }

    internal static SortedDictionary<string, string> ReadSave(string path)
    {
        var values = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(path)) return values;
        var save = JsonUtility.FromJson<Save>(File.ReadAllText(path));
        if (save == null || save.k == null || save.v == null || save.k.Count != save.v.Count)
            throw new InvalidOperationException("Unexpected isolated save format.");
        for (int i = 0; i < save.k.Count; i++) values.Add(save.k[i], save.v[i]);
        return values;
    }

    internal static string Fingerprint(SortedDictionary<string, string> values)
    {
        var encoded = new StringBuilder();
        foreach (var pair in values)
            encoded.Append(pair.Key.Length).Append(':').Append(pair.Key).Append(pair.Value.Length).Append(':').Append(pair.Value);
        return Digest(Encoding.UTF8.GetBytes(encoded.ToString()));
    }

    internal static string Digest(byte[] bytes)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap()
    {
        if (!BG.HasArg("-darwinseedcheck")) return;
        if (!BG.HasArg("-bgautotest"))
        {
            Debug.LogError("Seed ecology validation requires the -bgautotest profile.");
            Application.Quit(2);
            return;
        }
        BGAutoTest.Started = true;
        var root = new GameObject("[Spermville seeded ecology validation]");
        DontDestroyOnLoad(root);
        root.AddComponent<DarwinSeedEcologyProbe>();
    }

    Report runningReport;
    DarwinGame runningGame;
    int stressFrames;

    void LateUpdate()
    {
        if (runningReport?.clockStress == true && runningGame && runningGame.SeedProbeClockStressLive && ++stressFrames % 3 == 0)
        {
            runningReport.stressStalls++;
            System.Threading.Thread.Sleep(90);
        }
    }

    IEnumerator Start()
    {
        Application.runInBackground = true;
        Application.targetFrameRate = 60;
        var directory = BG.ArgValue("-darwinseedcheck", Application.temporaryCachePath);
        Directory.CreateDirectory(directory);
        var report = new Report { outputDirectory = directory, virgin = BG.HasArg("-darwinseedvirgin"),
            shiftVisuals = BG.HasArg("-darwinseedvisuals"), controlledLoss = BG.HasArg("-darwinseedcontrolledloss"),
            clockStress = BG.HasArg("-darwinseedclockstress"), milestoneGatesOnly = BG.HasArg("-darwinseedmilestonegates") };
        if (BG.HasArg("-darwinseedcysttrace"))
            report.bloomCystTrace = new List<BloomCystStep>(BloomCystTraceLimit);
        var cadence = BG.HasArg("-darwinseedweekly") ? BGChallengeCadence.Weekly : BGChallengeCadence.Daily;
        var day = int.Parse(BG.ArgValue("-darwinseedday", "2524"), NumberStyles.None, CultureInfo.InvariantCulture);
        var descriptor = BGCalendar.Describe(SpermvilleEcologyPlan.GameId, cadence, day);
        for (int i = 0; i < 300 && !BGShell.I; i++) yield return null;
        yield return new WaitForSecondsRealtime(.8f);
        var game = BGShell.I ? BGShell.I.Game as DarwinGame : null;
        if (!game) report.error = "Missing the native DarwinGame.";
        else
        {
            float originalMaximumDelta = Time.maximumDeltaTime;
            runningReport = report;
            runningGame = game;
            try
            {
                if (report.clockStress) Time.maximumDeltaTime = .025f;
                var steps = report.milestoneGatesOnly ? game.ProbeMilestoneGates(report, descriptor) :
                    game.ProbeSeededEcology(report, descriptor);
                var pending = new Stack<IEnumerator>();
                pending.Push(steps);
                while (pending.Count > 0)
                {
                    var current = pending.Peek();
                    bool step;
                    try { step = current.MoveNext(); }
                    catch (Exception exception) { report.error = exception.ToString(); break; }
                    if (!step) { pending.Pop(); continue; }
                    if (current.Current is IEnumerator child) pending.Push(child);
                    else yield return current.Current;
                }
            }
            finally
            {
                Time.maximumDeltaTime = originalMaximumDelta;
                runningGame = null;
                runningReport = null;
            }
        }
        File.WriteAllText(Path.Combine(directory, "seeded-ecology.json"), JsonUtility.ToJson(report, true));
        if (!report.finished) Debug.LogError("Spermville seed validation failed: " + report.error);
        Debug.Log("BG_RESULT darwin_seed_native failures=" + (report.finished ? "0" : "1") + " signature=" + report.signature);
        yield return null;
        Application.Quit(report.finished ? 0 : 1);
    }
}
