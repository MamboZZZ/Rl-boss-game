using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace ArenaRL
{
    /// Replay files (D-038). A replay re-runs the match: the game is deterministic for a given seed, match index and pair of
    /// brains (headless r1 = r2 byte for byte), so a match between bots needs nothing beyond its matches.csv row.
    /// Only a human's input cannot be re-run, so it is recorded: 6 bytes per physics step (action + mouse-aim yaw),
    /// about 18 KB for a full 60 s match. Files, all in the run's MatchLogs folder:
    ///   replay.json            who played (brain types), the BT-WR weights and the rules, written once per run
    ///   replay/m0003_A.bin     the human's input of match 3, side A (only for a human side)
    public static class ReplayFile
    {
        public const int Version = 1;

        [Serializable]
        public class Header
        {
            public int version = Version;
            public string brainA, brainB;   // BrainType names
            public string weights;          // BtWrWeights as JSON
            public string config;           // ArenaConfig as JSON (to warn when the rules have changed since)
            public string created;
        }

        public struct Input
        {
            public FighterAction action;
            public float? aim;
            public Input(FighterAction a, float? y) { action = a; aim = y; }
        }

        /// One row of matches.csv, by column name.
        public class MatchRow
        {
            readonly Dictionary<string, string> v;
            public MatchRow(Dictionary<string, string> values) { v = values; }
            public string this[string k] => v.TryGetValue(k, out var s) ? s : "";
            public int Int(string k) => int.TryParse(this[k], NumberStyles.Integer, CultureInfo.InvariantCulture, out var x) ? x : 0;
            public float Float(string k) => float.TryParse(this[k], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : 0f;
            public int Index => Int("match");
        }

        public static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "MatchLogs"));

        /// Run folders that can be listed (they have a matches.csv), newest first. brainFilter (one of BrainFilters):
        /// only runs with at least one match where either side used that brain.
        public static List<string> Runs(int max = 30, string brainFilter = null)
        {
            var list = new List<string>();
            if (!Directory.Exists(Root)) return list;
            foreach (var d in Directory.GetDirectories(Root))
                if (File.Exists(Path.Combine(d, "matches.csv"))) list.Add(d);
            list.Sort((a, b) => File.GetLastWriteTimeUtc(Path.Combine(b, "matches.csv")).CompareTo(File.GetLastWriteTimeUtc(Path.Combine(a, "matches.csv"))));
            if (!IsAll(brainFilter)) list = list.FindAll(d => Matches(d).Exists(r => HasBrain(r, brainFilter)));
            if (list.Count > max) list.RemoveRange(max, list.Count - max);
            return list;
        }

        /// Replay browser filter (log index, D-039 session): "Human" = the player (and its replay), "RL" = any RL boss.
        public static readonly string[] BrainFilters = { "All", "Human", "FSM", "BT", "BT-WR", "Random", "RL" };
        static bool IsAll(string f) => string.IsNullOrEmpty(f) || f == "All";

        /// True when either side of the match used the brain (names as in matches.csv: "Player", "FSM", "BT", "BT-WR", ...).
        public static bool HasBrain(MatchRow row, string filter) =>
            IsAll(filter) || IsBrain(row["brain_a"], filter) || IsBrain(row["brain_b"], filter);

        static bool IsBrain(string name, string filter) =>
            filter == "Human" ? name.StartsWith("Player") : filter == "RL" ? name.StartsWith("RL") : name == filter;

        public static List<MatchRow> Matches(string folder)
        {
            var rows = new List<MatchRow>();
            string path = Path.Combine(folder, "matches.csv");
            if (!File.Exists(path)) return rows;
            string[] lines;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var r = new StreamReader(fs)) lines = r.ReadToEnd().Split('\n');
            if (lines.Length < 2) return rows;
            var head = lines[0].Trim().Split(',');
            for (int i = 1; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (line.Length == 0) continue;
                var c = line.Split(',');
                var d = new Dictionary<string, string>();
                for (int k = 0; k < head.Length && k < c.Length; k++) d[head[k]] = c[k];
                rows.Add(new MatchRow(d));
            }
            return rows;
        }

        public static void WriteHeader(string folder, BrainType a, BrainType b, BtWrWeights w, ArenaConfig cfg)
        {
            string path = Path.Combine(folder, "replay.json");
            if (File.Exists(path)) return;
            var h = new Header
            {
                brainA = a.ToString(), brainB = b.ToString(), weights = JsonUtility.ToJson(w), config = JsonUtility.ToJson(cfg),
                created = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            };
            File.WriteAllText(path, JsonUtility.ToJson(h, true));
        }

        /// The run's header, or one guessed from the brain names in matches.csv (runs logged before D-038).
        public static Header ReadHeader(string folder, MatchRow row, out bool guessed)
        {
            string path = Path.Combine(folder, "replay.json");
            guessed = !File.Exists(path);
            if (!guessed) return JsonUtility.FromJson<Header>(File.ReadAllText(path));
            return new Header { brainA = FromLabel(row["brain_a"]), brainB = FromLabel(row["brain_b"]) };
        }

        [Serializable] class RunVersion { public string rules_version; }

        /// The version a run was played with, from its run.json (missing in the oldest runs).
        public static string RulesVersion(string folder)
        {
            string path = Path.Combine(folder, "run.json");
            return File.Exists(path) ? JsonUtility.FromJson<RunVersion>(File.ReadAllText(path)).rules_version : "an older version";
        }

        static string FromLabel(string label)
        {
            if (label.StartsWith("Player")) return BrainType.Player.ToString();
            foreach (var t in Brains.AiList) if (t.ToString() == label || Brains.Label(t) == label) return t.ToString();
            return label;
        }

        static string InputPath(string folder, int match, int side) => Path.Combine(folder, "replay", $"m{match:D4}_{(side == 0 ? "A" : "B")}.bin");

        public static void WriteInputs(string folder, int match, int side, List<Input> inputs)
        {
            string path = InputPath(folder, match, side);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(inputs.Count);
                foreach (var x in inputs)
                {
                    var a = x.action;
                    w.Write((byte)((int)a.move | ((int)a.strafe << 2) | ((int)a.turn << 4)));
                    w.Write((byte)a.combat);
                    w.Write(x.aim ?? float.NaN);
                }
            }
        }

        public static List<Input> ReadInputs(string folder, int match, int side)
        {
            string path = InputPath(folder, match, side);
            if (!File.Exists(path)) return null;
            var list = new List<Input>();
            using (var r = new BinaryReader(File.OpenRead(path)))
            {
                int n = r.ReadInt32();
                for (int i = 0; i < n; i++)
                {
                    int b0 = r.ReadByte(), b1 = r.ReadByte();
                    float y = r.ReadSingle();
                    list.Add(new Input(FighterAction.FromBranches(b0 & 3, (b0 >> 2) & 3, (b0 >> 4) & 3, b1), float.IsNaN(y) ? (float?)null : y));
                }
            }
            return list;
        }
    }
}
