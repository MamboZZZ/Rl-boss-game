using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace ArenaRL
{
    /// Writes per run into MatchLogs/<runId>/ next to the project (or the build):
    ///   decisions.csv: one row per fighter per decision step (input for the RQ1 predictors)
    ///   matches.csv:   one row per match (win/draw/loss, damage, spawn)
    ///   run.json:      who played, mode, rules version, build commit, seed (written once per run)
    /// and appends one row per match to MatchLogs/index.csv, the list of every match of every run (to filter by brain in
    /// Excel: column "brains" contains "|FSM|"). The index lives outside the run folders, so the run's CSVs stay
    /// byte-identical between repeat runs.
    public class MatchLogger : MonoBehaviour
    {
        public bool logDecisions = true;
        public string LogFolder { get; private set; }

        StreamWriter decisions, matches;
        string runId, mode = "";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        [Serializable]
        class RunInfo
        {
            public string run_id, created, mode, rules_version, build_commit, unity_version;
            public string brain_a, brain_b;           // BrainType names
            public int seed, matches_planned;
        }

        const string IndexHeader = "run_id,match,date,mode,rules_version,brain_a,brain_b,brains,winner,winner_brain,seed,swapped,steps,hp_a,hp_b,folder";

        public void Open(string runId)
        {
            LogFolder = Path.GetFullPath(Path.Combine(ReplayFile.Root, runId));
            this.runId = runId; mode = "";
            Directory.CreateDirectory(LogFolder);
            string dPath = Path.Combine(LogFolder, "decisions.csv"), mPath = Path.Combine(LogFolder, "matches.csv");
            bool newD = !File.Exists(dPath), newM = !File.Exists(mPath);
            if (logDecisions)
            {
                decisions = new StreamWriter(dPath, append: true);
                if (newD) decisions.WriteLine("match,step,fighter,brain,move,strafe,turn,combat,state,hp,x,z,yaw,dist,angle_to_opp,attack_cd,dodge_cd,opp_state,heavy,opp_heavy,combo,opp_combo");
            }
            matches = new StreamWriter(mPath, append: true);
            if (newM) matches.WriteLine("match,seed,swapped,brain_a,brain_b,winner,winner_brain,hp_a,hp_b,steps,dmg_a,dmg_b,hits_a,hits_b,blocked_a,blocked_b,guardbreaks_a,guardbreaks_b,spawn_ax,spawn_az,spawn_bx,spawn_bz");
            Debug.Log($"[ArenaRL] Logging to {LogFolder}");
        }

        /// mode: "headless" (command line, no menu), "pvai" or "aivai" (menu sets).
        public void WriteRunInfo(string mode, BrainType a, BrainType b, int seed, int matchesPlanned)
        {
            this.mode = mode;
            string path = Path.Combine(LogFolder, "run.json");
            if (File.Exists(path)) return;
            var info = new RunInfo
            {
                run_id = runId, created = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Inv), mode = mode,
                rules_version = ArenaConfig.RulesVersion, build_commit = BuildCommit(), unity_version = Application.unityVersion,
                brain_a = a.ToString(), brain_b = b.ToString(), seed = seed, matches_planned = matchesPlanned
            };
            File.WriteAllText(path, JsonUtility.ToJson(info, true));
        }

        public void LogDecisionStep(MatchManager m, Fighter a, Fighter b, in FighterObservation oa, in FighterObservation ob)
        {
            if (decisions == null) return;
            Row(m, "A", m.BrainNameA, a, oa);
            Row(m, "B", m.BrainNameB, b, ob);
        }

        void Row(MatchManager m, string side, string brain, Fighter f, in FighterObservation o)
        {
            var act = f.CurrentAction; var p = f.transform.position;
            decisions.WriteLine(string.Join(",",
                m.MatchIndex, m.Step, side, brain,
                (int)act.move, (int)act.strafe, (int)act.turn, (int)act.combat,
                (int)f.State, F(f.Hp), F(p.x), F(p.z), F(f.transform.eulerAngles.y),
                F(o.distance), F(o.angleToOpp), f.AttackCooldownSteps, f.DodgeCooldownSteps, (int)o.oppState,
                o.selfHeavy ? 1 : 0, o.oppHeavy ? 1 : 0, o.selfComboStep, o.oppComboStep));
        }

        public void LogMatch(MatchManager m, string winner, bool swapped, Vector3 sa, Vector3 sb, Fighter a, Fighter b)
        {
            string wb = winner == "A" ? m.BrainNameA : winner == "B" ? m.BrainNameB : "";
            matches.WriteLine(string.Join(",",
                m.MatchIndex, m.seed, swapped ? 1 : 0, m.BrainNameA, m.BrainNameB, winner, wb,
                F(a.Hp), F(b.Hp), m.Step, F(a.DamageDealt), F(b.DamageDealt),
                a.HitsLanded, b.HitsLanded, a.HitsBlocked, b.HitsBlocked, a.GuardBreaks, b.GuardBreaks,
                F(sa.x), F(sa.z), F(sb.x), F(sb.z)));
            matches.Flush();
            decisions?.Flush();

            AppendIndex(string.Join(",",
                runId, m.MatchIndex, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Inv), mode, ArenaConfig.RulesVersion,
                m.BrainNameA, m.BrainNameB, $"|{m.BrainNameA}|{m.BrainNameB}|", winner, winner == "draw" ? "draw" : wb,
                m.seed, swapped ? 1 : 0, m.Step, F(a.Hp), F(b.Hp), runId));
        }

        /// Several headless runs may write at the same time: the file is opened for one row with a write lock, and a
        /// writer that finds it locked tries again.
        static void AppendIndex(string line)
        {
            string path = Path.Combine(ReplayFile.Root, "index.csv");
            for (int attempt = 0; attempt < 50; attempt++)
            {
                try
                {
                    using (var fs = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read))
                    using (var w = new StreamWriter(fs))
                    {
                        bool empty = fs.Length == 0;
                        fs.Seek(0, SeekOrigin.End);
                        if (empty) w.WriteLine(IndexHeader);
                        w.WriteLine(line);
                    }
                    return;
                }
                catch (IOException) { System.Threading.Thread.Sleep(10 + attempt * 5); }
            }
            Debug.LogWarning("[ArenaRL] MatchLogs/index.csv is locked; one row was not written.");
        }

        /// The commit the build was made from (build_info.txt next to the exe, written by BuildInfoWriter), or in the Editor
        /// the repository's HEAD marked "(editor)", since the working tree may have changes. Empty if neither is found.
        static string BuildCommit()
        {
            try
            {
                string info = Path.Combine(Application.dataPath, "..", "build_info.txt");
                if (File.Exists(info)) return File.ReadAllLines(info)[0].Trim();
                if (!Application.isEditor) return "";
                string git = Path.Combine(Application.dataPath, "..", ".git");
                string head = File.ReadAllText(Path.Combine(git, "HEAD")).Trim();
                if (!head.StartsWith("ref: ")) return head.Substring(0, Math.Min(7, head.Length)) + " (editor)";
                string refName = head.Substring(5);
                string refPath = Path.Combine(git, refName);
                if (File.Exists(refPath)) return File.ReadAllText(refPath).Trim().Substring(0, 7) + " (editor)";
                foreach (var l in File.ReadAllLines(Path.Combine(git, "packed-refs")))
                    if (l.EndsWith(" " + refName)) return l.Substring(0, 7) + " (editor)";
            }
            catch (Exception) { }
            return "";
        }

        public void Close()
        {
            decisions?.Dispose(); decisions = null;
            matches?.Dispose(); matches = null;
        }

        void OnDestroy() => Close();

        static string F(float v) => v.ToString("0.###", Inv);
    }
}
