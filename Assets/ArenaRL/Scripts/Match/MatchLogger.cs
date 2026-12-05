using System.Globalization;
using System.IO;
using UnityEngine;

namespace ArenaRL
{
    /// Writes two CSV files per run into MatchLogs/<runId>/ next to the project (or the build):
    ///   decisions.csv: one row per fighter per decision step (input for the RQ1 predictors)
    ///   matches.csv:   one row per match (win/draw/loss, damage, spawn)
    public class MatchLogger : MonoBehaviour
    {
        public bool logDecisions = true;
        public string LogFolder { get; private set; }

        StreamWriter decisions, matches;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public void Open(string runId)
        {
            LogFolder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "MatchLogs", runId));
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
