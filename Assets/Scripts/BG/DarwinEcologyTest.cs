using System.Collections;
using System.Collections.Generic;
using System.IO;
using BatGizmo;
using UnityEngine;

/// <summary>Real bot play, without granting size or food. Run with -bgautotest -darwinecologytest.</summary>
public sealed class DarwinEcologyTest : MonoBehaviour
{
    [System.Serializable] class Result { public int seed, blobsEaten, generation; public float seconds; public bool evolved, fiveBlobs, finite; }
    [System.Serializable] class DriverSample { public string phase; public int ecology, generic; }
    [System.Serializable] class Report
    {
        public int fails;
        public List<Result> runs = new List<Result>();
        public List<DriverSample> drivers = new List<DriverSample>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Hook()
    {
        if (!BG.HasArg("-darwinecologytest")) return;
        if (!BG.HasArg("-bgautotest"))
        {
            Debug.LogError("BG_RESULT darwin_ecology FAIL requires_-bgautotest_to_protect_normal_save");
            Application.Quit(2);
            return;
        }

        // Claim this fixture before BGShell can create its generic play-through.
        BGAutoTest.Started = true;
        var host = new GameObject("Darwin ecology regression");
        DontDestroyOnLoad(host);
        host.AddComponent<DarwinEcologyTest>();
    }

    IEnumerator Start()
    {
        Application.runInBackground = true;
        for (float t = 0; !BGShell.I && t < 15; t += Time.unscaledDeltaTime) yield return null;
        if (!BGShell.I) { Debug.LogError("BG_RESULT darwin_ecology FAIL no_shell"); Application.Quit(1); yield break; }
        string dir = BG.ArgValue("-bgshots", Path.Combine(Application.persistentDataPath, "ecology")); Directory.CreateDirectory(dir);
        var report = new Report();
        if (!RecordDrivers(report, "before-wipe"))
        {
            yield return Finish(dir, report);
            yield break;
        }
        BGSave.WipeAll(); BGSettings.Load(); BGTutorial.SkipAll = true;
        yield return new WaitForSecondsRealtime(1f);
        for (int seed = 731; seed <= 733; seed++)
        {
            if (!RecordDrivers(report, "before-" + seed)) break;
            Time.timeScale = 1; Random.InitState(seed); BGShell.I.StartRun();
            var game = BGShell.I.Game as DarwinGame;
            float age = 0; bool finite = true; int photographed = -1;
            while (game && game.DiagnosticPlaying && game.DiagnosticGeneration == 1 && age < 75f)
            {
                game.BotTick(); finite &= game.DiagnosticFinite; age += Time.unscaledDeltaTime;
                if (game.DiagnosticEaten != photographed && (game.DiagnosticEaten == 0 || game.DiagnosticEaten == 5))
                {
                    photographed = game.DiagnosticEaten;
                    yield return new WaitForEndOfFrame();
                    ScreenCapture.CaptureScreenshot(Path.Combine(dir, "seed_" + seed + "_eaten_" + photographed + ".png"));
                }
                yield return null;
            }
            var r = new Result { seed = seed, blobsEaten = game ? game.DiagnosticGen1Eaten : 0, generation = game ? game.DiagnosticGeneration : 0, seconds = age, evolved = game && game.DiagnosticGeneration > 1, finite = finite };
            r.fiveBlobs = r.blobsEaten >= 5; report.runs.Add(r);
            bool pass = r.evolved && r.fiveBlobs && r.finite;
            if (!pass) report.fails++;
            Debug.Log("BG_RESULT darwin_ecology " + (pass ? "PASS" : "FAIL") + " seed=" + seed + " eaten=" + r.blobsEaten + " evolved=" + r.evolved + " seconds=" + age.ToString("0.0"));
            bool exclusive = RecordDrivers(report, "after-" + seed);
            BGShell.I.Game.CleanupRun(); BGShell.I.CloseAllModals(); BGShell.I.ShowMenu();
            if (!exclusive) break;
            yield return new WaitForSecondsRealtime(.8f);
        }
        yield return Finish(dir, report);
    }

    static bool RecordDrivers(Report report, string phase)
    {
        var sample = new DriverSample
        {
            phase = phase,
            ecology = FindObjectsByType<DarwinEcologyTest>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
            generic = FindObjectsByType<BGAutoTest>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length
        };
        report.drivers.Add(sample);
        Debug.Log($"BG_RESULT darwin_ecology_drivers {phase} ecology={sample.ecology} generic={sample.generic}");
        if (sample.ecology == 1 && sample.generic == 0) return true;
        report.fails++;
        return false;
    }

    static IEnumerator Finish(string dir, Report report)
    {
        File.WriteAllText(Path.Combine(dir, "ecology.json"), JsonUtility.ToJson(report, true));
        Debug.Log("BG_RESULT darwin_ecology_fails=" + report.fails);
        yield return new WaitForSecondsRealtime(.5f); Application.Quit(report.fails == 0 ? 0 : 1);
    }
}
