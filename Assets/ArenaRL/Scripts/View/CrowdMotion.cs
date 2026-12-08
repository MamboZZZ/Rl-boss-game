using UnityEngine;

namespace ArenaRL
{
    /// The crowd bobs gently, and jumps for a moment when a hit lands or a fighter is knocked out. Decoration only.
    public class CrowdMotion : MonoBehaviour
    {
        public Transform[] groups;
        MatchManager match;
        float excitement;
        bool wasDeadA, wasDeadB;

        void Start()
        {
            match = FindAnyObjectByType<MatchManager>();
            if (match == null) return;
            match.fighterA.HitLanded += OnHit;
            match.fighterB.HitLanded += OnHit;
        }

        void OnHit(Fighter target, float dmg, bool blocked) { if (!MatchManager.Seeking) excitement = Mathf.Max(excitement, blocked ? 0.35f : 0.7f); }

        void Update()
        {
            if (match != null)
            {
                bool da = match.fighterA.IsDead, db = match.fighterB.IsDead;
                if ((da && !wasDeadA) || (db && !wasDeadB)) excitement = 2f;   // knock-out: big cheer
                wasDeadA = da; wasDeadB = db;
            }
            excitement = Mathf.MoveTowards(excitement, 0f, Time.deltaTime * 0.8f);
            float t = Time.time;
            for (int i = 0; i < groups.Length; i++)
            {
                float idle = 0.03f * Mathf.Sin(t * 1.3f + i * 1.7f);
                float jump = Mathf.Min(1f, excitement) * 0.18f * Mathf.Abs(Mathf.Sin(t * 9f + i * 0.9f));
                var p = groups[i].localPosition; p.y = idle + jump; groups[i].localPosition = p;
            }
        }
    }
}
