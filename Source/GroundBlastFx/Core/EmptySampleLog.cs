using System.Globalization;
using GroundBlastFx.Surface;
using UnityEngine;

namespace GroundBlastFx.Core
{
    /// <summary>
    /// Journal des sondages vides : un foyer perd son jet pendant un ou quelques sondages, puis le retrouve alors que le
    /// moteur n'a pas cessé de brûler. Une ligne nomme l'étape qui n'a rien donné (vaisseau, moteurs, rayon ou hauteur) et ce
    /// qui a été lu à ce moment-là.
    /// Aucun effet sur les foyers ni sur le rendu. Un foyer qui ne revient pas dans la seconde (vrai arrêt) n'écrit rien.
    /// </summary>
    public sealed class EmptySampleLog
    {
        private const int LineLimit = 12;       // par scène de vol
        private const float ReturnLimitS = 1f;

        private sealed class Gap
        {
            public bool Open;
            public int SpotId;
            public int Missed;
            public float Time;
            public string Step;
        }

        private readonly Gap[] _gaps = new Gap[ClusterTracker.MaxClusters];
        private int _linesLeft = LineLimit;

        public EmptySampleLog()
        {
            for (int i = 0; i < _gaps.Length; i++) _gaps[i] = new Gap();
        }

        /// <summary>À appeler juste après ClusterTracker.EndTick : les jets et les impacts du sondage sont encore là.</summary>
        public void Step(ClusterTracker tracker, EngineSampler engines, SurfaceProbe probe, ImpactAggregator groups, JetBuffer jets, JetHit[] hits)
        {
            if (_linesLeft <= 0) return;
            for (int i = 0; i < _gaps.Length; i++)
            {
                ClusterState s = tracker[i];
                Gap gap = _gaps[i];
                if (gap.Open && (!s.InUse || s.Id != gap.SpotId || Time.time - gap.Time > ReturnLimitS)) gap.Open = false;
                if (!s.InUse || s.IsDemo) continue;

                if (s.MatchedThisTick)
                {
                    if (gap.Open) Write(gap);
                    gap.Open = false;
                }
                else if (gap.Open)
                {
                    gap.Missed++;
                }
                else if (s.EnginesActive && s.MissedTicks == 1)
                {
                    gap.Step = FindStep(s, engines, probe, groups, jets, hits);
                    gap.Open = gap.Step != null;
                    gap.SpotId = s.Id;
                    gap.Missed = 1;
                    gap.Time = Time.time;
                }
            }
        }

        private void Write(Gap gap)
        {
            if (_linesLeft <= 0) return;
            _linesLeft--;
            GeLog.Info(string.Format(CultureInfo.InvariantCulture, "Sondage vide : foyer {0}, t={1:F3}s, sondages manqués={2}, étape={3}. {4}{5}",
                gap.SpotId, gap.Time, gap.Missed, gap.Step,
                gap.Missed < ClusterTracker.MissedTickLimit ? "Vapeur maintenue." : "Vapeur coupée puis reprise.",
                _linesLeft == 0 ? " (limite de " + LineLimit + " lignes atteinte pour cette scène)" : ""));
        }

        /// <summary>Première étape du sondage qui n'a rien donné pour ce foyer ; null si son jet a rejoint un foyer voisin.</summary>
        private static string FindStep(ClusterState s, EngineSampler engines, SurfaceProbe probe, ImpactAggregator groups, JetBuffer jets, JetHit[] hits)
        {
            Vessel v = s.LeadVessel;
            if (v == null) return "vaisseau (disparu)";
            if (!v.loaded || v.packed) return "vaisseau (chargé=" + v.loaded + ", figé=" + v.packed + ")";
            if (!FlightGlobals.VesselsLoaded.Contains(v)) return "vaisseau (absent de la liste des vaisseaux chargés)";
            if (engines.LostJets(v, out string engineNote)) return "moteurs (" + engineNote + ")";

            int jetCount = 0;
            for (int i = 0; i < jets.Count; i++)
            {
                if (jets.Items[i].Vessel != v) continue;
                jetCount++;
                // Sol trouvé à peu près à la même distance qu'au dernier bon sondage : ce rayon a marché.
                if (hits[i].Hit && Mathf.Abs(hits[i].DistanceM - s.StandoffM) < 2f + 0.5f * s.StandoffM) continue;
                return "rayon (" + DescribeRay(ref jets.Items[i], ref hits[i], probe) + ", dernier sol à " + Metres(s.StandoffM) + ")";
            }
            if (jetCount == 0) return "vaisseau (ignoré au moment du sondage)";
            if (groups.GroupCount == 0) return "hauteur (foyer jugé trop haut, dernier sol à " + Metres(s.StandoffM) + ")";
            return null;
        }

        /// <summary>Ce que le lot de rayons a donné sous cette tuyère, et ce que donne le même rayon relancé tout de suite.</summary>
        private static string DescribeRay(ref JetSample jet, ref JetHit hit, SurfaceProbe probe)
        {
            string found = hit.Hit ? hit.Surface + " à " + Metres(hit.DistanceM) : "rien";
            string again = "rien";
            if (Physics.Raycast(jet.NozzleWorld, jet.AxisWorld, out RaycastHit direct, jet.ProbeLengthM, probe.SceneryMask, QueryTriggerInteraction.UseGlobal))
                again = "« " + (direct.collider != null ? direct.collider.name : "?") + " » à " + Metres(direct.distance);
            return "trouvé=" + found + ", couronne=" + hit.RingHits + ", même rayon relancé=" + again + ", portée=" + Metres(jet.ProbeLengthM);
        }

        private static string Metres(float value) { return value.ToString("0.00", CultureInfo.InvariantCulture) + " m"; }
    }
}
