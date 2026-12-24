using System;
using System.Collections.Generic;
using System.Reflection;
using GroundBlastFx.Contracts;
using GroundBlastFx.Core;
using UnityEngine;

namespace GroundBlastFx.Tests
{
    /// <summary>
    /// Grosse fusée : plus de foyers au sol que de places à l'écran (quatre). Un foyer qui perd sa place recommence son nuage
    /// de zéro quand il la reprend. La vapeur affichée ne doit donc dépendre ni de la caméra, ni du moteur qui la nourrit.
    /// </summary>
    public static class CameraTests
    {
        private const int Places = 4;

        /// <summary>Ajoute un cercle de moteurs éteints autour de l'axe (centerX, 0).</summary>
        private static List<ModuleEngines> AddCircle(LaunchPadBench b, int count, float radiusM, float firstHeadingDeg, float centerX = 0f, Vessel vessel = null)
        {
            var engines = new List<ModuleEngines>();
            for (int i = 0; i < count; i++)
            {
                float a = (firstHeadingDeg + 360f * i / count) * Mathf.Deg2Rad;
                engines.Add(b.AddEngine(centerX + radiusM * Mathf.Sin(a), vessel, radiusM * Mathf.Cos(a)));
            }
            return engines;
        }

        private static void SetThrust(List<ModuleEngines> engines, float thrustKN)
        {
            foreach (ModuleEngines engine in engines) LaunchPadBench.SetThrust(engine, thrustKN);
        }

        private static Vector3 Around(float centerX, float headingDeg, float distanceM)
        {
            float a = headingDeg * Mathf.Deg2Rad;
            return new Vector3(centerX + distanceM * Mathf.Sin(a), 15f, distanceM * Mathf.Cos(a));
        }

        /// <summary>Décollage : hauteur des tuyères t secondes après l'allumage.</summary>
        private static float Height(float t) { return 0.7f + 0.9f * t * t; }

        /// <summary>
        /// Film du tir : bouffées visibles à chaque image. Une bouffée ne disparaît pas d'un coup et ne saute pas : à 140 m/s au
        /// plus, elle avance de 2,4 m par image. Un nuage affiché ne change pas d'un coup non plus.
        /// </summary>
        private static List<int> Film(LaunchPadBench b, float seconds, string when, Action<float> beforeFrame)
        {
            var counts = new List<int>();
            var before = new Vector3?[0];
            List<ImpingementCluster> cloudsBefore = b.DrawnClouds();
            for (float t = 0f; t < seconds; t += LaunchPadBench.FrameS)
            {
                beforeFrame(t);
                b.Frame();
                List<ImpingementCluster> clouds = b.DrawnClouds();
                foreach (ImpingementCluster old in cloudsBefore)
                    foreach (ImpingementCluster cloud in clouds)
                        if (cloud.Id == old.Id) CheckOneFrame(old, cloud, when + ", nuage " + cloud.Id + " à t=" + t.ToString("F2") + " s : ");
                cloudsBefore = clouds;
                if (b.Events.Count == 0) continue;
                Vector3?[] now = b.PuffPositions();
                int visible = 0, lost = 0;
                for (int i = 0; i < now.Length; i++)
                {
                    if (now[i].HasValue) visible++;
                    if (i >= before.Length || !before[i].HasValue) continue;
                    if (!now[i].HasValue) lost++;
                    else Assert.True((now[i].Value - before[i].Value).magnitude < 3f, when + " : une bouffée saute à t=" + t.ToString("F2") + " s");
                }
                Assert.Equal(0, lost, when + " : bouffées disparues d'un coup à t=" + t.ToString("F2") + " s [" + b.Story() + "]");
                before = now;
                counts.Add(visible);
            }
            return counts;
        }

        /// <summary>Un nuage garde sa place et son âge ; taille, opacité, apport et lumière évoluent sans saut, même si son jet change.</summary>
        private static void CheckOneFrame(ImpingementCluster old, ImpingementCluster now, string where)
        {
            Assert.Near(0.0, Vector3.Distance(old.CloudAnchorWorld, now.CloudAnchorWorld), 0.01, where + "origine (m)");
            Assert.Near(LaunchPadBench.FrameS, now.TimeSinceIgnitionS - old.TimeSinceIgnitionS, 0.001, where + "âge (s)");
            Assert.True(now.MaxCloudRadiusM >= old.MaxCloudRadiusM, where + "le nuage prévu rétrécit");
            Assert.Near(0.0, now.CloudFrontRadiusM - old.CloudFrontRadiusM, 2.5, where + "front (m)");
            Assert.Near(0.0, now.Intensity01 - old.Intensity01, 0.05, where + "intensité");
            Assert.Near(0.0, now.Visibility01 - old.Visibility01, 0.05, where + "visibilité");
            Assert.Near(0.0, now.FlameLightIntensity - old.FlameLightIntensity, 0.5, where + "lumière");
            if (now.EnginesActive) Assert.True(now.Source01 > old.Source01 - 0.05f, where + "l'apport retombe");
        }

        /// <summary>Foyers dont la vapeur est repartie de zéro : alimentés de nouveau sans avoir été coupés.</summary>
        private static int Restarts(LaunchPadBench b)
        {
            var feeding = new HashSet<int>();
            int restarts = 0;
            foreach (PadEvent e in b.Events)
            {
                if (e.Names.Contains("FeedStart") && !feeding.Add(e.Spot)) restarts++;
                if (e.Names.Contains("FeedStop")) feeding.Remove(e.Spot);
            }
            return restarts;
        }

        /// <summary>Numéros des nuages affichés dont le moteur brûle avec au moins cette poussée.</summary>
        private static List<int> DrawnIds(LaunchPadBench b, float thrustKN)
        {
            var ids = new List<int>();
            for (int i = 0; i < b.Tracker.Capacity; i++)
            {
                ClusterState s = b.Tracker[i];
                if (s.InUse && s.Drawn && s.EnginesActive && s.ThrustN >= 1000f * thrustKN) ids.Add(s.Id);
            }
            return ids;
        }

        private static int DrawnSpots(LaunchPadBench b, float thrustKN) { return DrawnIds(b, thrustKN).Count; }

        /// <summary>Quatre gros moteurs près de l'axe et quatre boosters autour : huit foyers à l'allumage, un seul plus haut.</summary>
        private static List<int> LiftOff(string when, Func<float, float> cameraHeading, out LaunchPadBench bench)
        {
            var b = new LaunchPadBench();
            List<ModuleEngines> main = AddCircle(b, 4, 5f, 0f), boosters = AddCircle(b, 4, 9f, 45f);
            b.Run(0.5f);
            SetThrust(main, 4100f);
            SetThrust(boosters, 1160f);
            bench = b;
            return Film(b, 8f, when, t =>
            {
                b.HeightM = Height(t);
                b.CameraPosition = Around(0f, cameraHeading(t), 60f);
            });
        }

        [Test]
        public static void MovingTheCameraRoundTheRocketChangesNothing()
        {
            List<int> still = LiftOff("caméra fixe", t => 90f, out LaunchPadBench b);
            Assert.Equal(0, Restarts(b), "caméra fixe : nuages repartis de zéro [" + b.Story() + "]");
            var moves = new Dictionary<string, Func<float, float>>
            {
                { "caméra de l'autre côté", t => 270f },
                { "un tour en 4 s", t => 90f * t },
                { "d'un côté à l'autre chaque seconde", t => (int)t % 2 == 0 ? 90f : 270f },
            };
            foreach (KeyValuePair<string, Func<float, float>> move in moves)
            {
                List<int> film = LiftOff(move.Key, move.Value, out b);
                Assert.Equal(0, Restarts(b), move.Key + " : nuages repartis de zéro [" + b.Story() + "]");
                for (int i = 0; i < still.Count; i++)
                    Assert.Equal(still[i], film[i], move.Key + " : bouffées à l'image " + i);
            }
        }

        /// <summary>
        /// Moteur central plus faible que les boosters : il n'a pas de place à l'écran. Au décollage, toutes les taches se
        /// réunissent sur la sienne. Un nuage affiché doit continuer avec ce jet.
        /// </summary>
        [Test]
        public static void JetsThatMergeUnderAHiddenEngineKeepTheCloudOnScreen()
        {
            var b = new LaunchPadBench();
            ModuleEngines core = b.AddEngine(0f);
            List<ModuleEngines> boosters = AddCircle(b, 5, 8f, 0f);
            b.Run(0.5f);
            LaunchPadBench.SetThrust(core, 800f);
            SetThrust(boosters, 2000f);
            Film(b, 0.5f, "allumage", t => { });
            Assert.Equal(6, b.BurningSpots, "six taches séparées à l'allumage");
            Assert.Equal(Places, DrawnSpots(b, 2000f), "boosters affichés à l'allumage");
            Film(b, 6f, "décollage", t => b.HeightM = Height(t));
            Assert.Equal(1, b.BurningSpots, "une seule tache plus haut");
            Assert.Equal(1, DrawnSpots(b, 10000f), "la tache réunie est affichée");
            Assert.Equal(0, Restarts(b), "nuages repartis de zéro [" + b.Story() + "]");
            Assert.Equal(Places, b.Count("FeedStart"), "aucun nouveau nuage [" + b.Story() + "]");
        }

        /// <summary>Le jet réuni continue un des nuages qu'il réunit ; les moteurs restés à l'écart gardent le leur.</summary>
        [Test]
        public static void AMergeLeavesTheOtherCloudsAlone()
        {
            var b = new LaunchPadBench();
            ModuleEngines core = b.AddEngine(0f);
            List<ModuleEngines> near = AddCircle(b, 2, 4f, 90f), apart = AddCircle(b, 2, 10f, 0f);
            b.Run(0.5f);
            LaunchPadBench.SetThrust(core, 400f);
            SetThrust(near, 4000f);
            SetThrust(apart, 1000f);
            Film(b, 0.5f, "allumage", t => { });
            List<int> merging = DrawnIds(b, 4000f);
            Assert.Equal(2, merging.Count, "les deux gros moteurs sont affichés");
            Film(b, 5f, "montée jusqu'à la réunion", t => { if (b.BurningSpots == 5) b.HeightM += 0.1f; });
            Assert.Equal(3, b.BurningSpots, "les trois taches du milieu sont réunies");
            List<int> merged = DrawnIds(b, 8000f);
            Assert.Equal(1, merged.Count, "la tache réunie est affichée");
            Assert.True(merging.Contains(merged[0]), "le jet réuni a pris le nuage d'un moteur resté à l'écart");
        }

        /// <summary>Un moteur s'arrête juste après l'allumage d'un autre : le nuage passe à un jet qui démarre à peine, sans creux.</summary>
        [Test]
        public static void ACloudKeepsItsFeedWhenAnotherEngineTakesOver()
        {
            var b = new LaunchPadBench();
            List<ModuleEngines> first = AddCircle(b, 4, 6f, 0f);
            ModuleEngines next = b.AddEngine(0f);
            b.Run(0.5f);
            SetThrust(first, 2000f);
            Film(b, 2f, "quatre moteurs", t => { });
            LaunchPadBench.SetThrust(next, 2000f);
            Film(b, 0.05f, "cinquième moteur", t => { });
            Assert.Equal(5, b.BurningSpots, "cinq taches séparées");
            LaunchPadBench.SetThrust(first[0], 0f);
            Film(b, 1f, "relève", t => { });
            Assert.Equal(Places, DrawnSpots(b, 2000f), "quatre moteurs affichés");
            Assert.Equal(0, b.Count("FeedStop"), "la vapeur ne s'arrête pas [" + b.Story() + "]");
        }

        [Test]
        public static void BigEnginesLitAfterSmallOnesTakeTheWeakestClouds()
        {
            var b = new LaunchPadBench();
            List<ModuleEngines> small = AddCircle(b, 5, 9f, 0f), big = AddCircle(b, 2, 4f, 90f);
            b.Run(0.5f);
            SetThrust(small, 300f);
            LaunchPadBench.SetThrust(small[2], 500f);
            Film(b, 1f, "petits moteurs", t => { });
            Assert.Equal(Places, DrawnSpots(b, 300f), "petits moteurs affichés");
            int blasts = b.Count("PulseStart");
            SetThrust(big, 4000f);
            Film(b, 1f, "gros moteurs", t => { });
            Assert.Equal(7, b.BurningSpots, "sept taches séparées");
            Assert.Equal(2, DrawnSpots(b, 4000f), "gros moteurs affichés");
            Assert.Equal(3, DrawnSpots(b, 500f), "le plus fort des petits reste affiché");
            Assert.Equal(2, b.Count("PulseStart") - blasts, "une déflagration par gros moteur [" + b.Story() + "]");
            Assert.Equal(0, b.Count("FeedStop"), "la vapeur ne s'arrête pas [" + b.Story() + "]");
        }

        /// <summary>
        /// Le jeu a donné 0 kN pour des moteurs allumés pendant 5 à 7 sondages, juste après l'allumage. Leurs nuages continuent
        /// avec les jets des boosters, puis reviennent aux moteurs.
        /// </summary>
        [Test]
        public static void EnginesReadAsStoppedDoNotStopTheSteam()
        {
            var b = new LaunchPadBench();
            List<ModuleEngines> main = AddCircle(b, 4, 5f, 0f), boosters = AddCircle(b, 4, 9f, 45f);
            b.Run(0.5f);
            SetThrust(main, 4100f);
            SetThrust(boosters, 1160f);
            Film(b, 1f, "allumage", t => { });
            Assert.Equal(Places, DrawnSpots(b, 4100f), "gros moteurs affichés");
            foreach (ModuleEngines engine in main) engine.finalThrust = 0f;
            Film(b, 0.3f, "moteurs lus à 0 kN", t => { });
            Assert.Equal(Places, DrawnSpots(b, 1160f), "boosters affichés");
            SetThrust(main, 4100f);
            Film(b, 1f, "moteurs de retour", t => { });
            Assert.Equal(Places, DrawnSpots(b, 4100f), "gros moteurs de nouveau affichés");
            Assert.Equal(0, b.Count("FeedStop"), "la vapeur ne s'arrête pas [" + b.Story() + "]");
        }

        [Test]
        public static void TheCameraStillChoosesBetweenRocketsFarApart()
        {
            const float Far = 1000f;
            var b = new LaunchPadBench();
            List<ModuleEngines> here = AddCircle(b, 4, 5f, 0f), there = AddCircle(b, 4, 5f, 0f, Far, new Vessel());
            b.Run(0.5f);
            SetThrust(here, 1160f);
            SetThrust(there, 1160f);
            foreach (float x in new[] { 0f, Far, 0f })
            {
                b.CameraPosition = Around(x, 90f, 60f);
                b.Run(0.5f);
                Assert.Equal(8, b.BurningSpots, "foyers des deux fusées");
                Assert.Equal(Places, DrawnSpots(b, 1160f), "foyers affichés");
                for (int i = 0; i < b.Tracker.Capacity; i++)
                {
                    ClusterState s = b.Tracker[i];
                    if (s.InUse && s.Drawn) Assert.Near(x, s.WorldImpact.x, 50.0, "foyer affiché près de la caméra");
                }
            }
        }

        /// <summary>Loin du pas de tir : le nouveau foyer est trop loin pour continuer un des nuages, mais né à l'intérieur.</summary>
        [Test]
        public static void ANewFireTakesThePlaceOfTheOldestCloud()
        {
            var b = new LaunchPadBench();
            List<ModuleEngines> first = AddCircle(b, 4, 5f, 0f, 500f);
            ModuleEngines apart = b.AddEngine(650f, new Vessel());
            b.Run(0.5f);
            SetThrust(first, 4100f);
            b.Run(2f);
            int[] order = { 2, 0, 3, 1 }; // ordre d'extinction, une par seconde
            var clouds = new List<ClusterState>();
            foreach (int i in order)
            {
                LaunchPadBench.SetThrust(first[i], 0f);
                b.Run(1f);
                for (int j = 0; j < b.Tracker.Capacity; j++)
                    if (b.Tracker[j].InUse && !b.Tracker[j].EnginesActive && !clouds.Contains(b.Tracker[j])) clouds.Add(b.Tracker[j]);
            }
            Assert.Equal(4, clouds.Count, "quatre nuages qui se dissipent");
            LaunchPadBench.SetThrust(apart, 1160f);
            b.NextSample();
            Assert.Equal(1, DrawnSpots(b, 1160f), "le nouveau foyer est affiché tout de suite");
            Assert.True(!clouds[0].Drawn, "le plus vieux nuage laisse sa place");
            for (int i = 1; i < 4; i++) Assert.True(clouds[i].Drawn, "nuage n° " + (i + 1) + " toujours affiché");
        }

        /// <summary>
        /// Un champ oublié dans SwapCloud ferait sauter le nuage. Les champs du nuage passent à l'autre foyer ; ceux du jet restent.
        /// </summary>
        [Test]
        public static void ASwapMovesTheWholeCloudAndLeavesTheJet()
        {
            var cloudFields = new HashSet<string>
            {
                "Id", "Drawn", "PriorityFade", "TimeSinceIgnitionS", "FrontM", "MaxCloudRadiusM", "Intensity", "FlameIntensity", "PadRef",
                "CALat", "CALon", "CAAlt", "CloudAnchorLocal", "CloudUpLocal", "WorldCloudAnchor", "WorldCloudNorth", "WorldCloudUp",
            };
            var a = new ClusterState();
            var b = new ClusterState();
            foreach (FieldInfo field in typeof(ClusterState).GetFields())
            {
                field.SetValue(a, TestValue(field.FieldType, 1));
                field.SetValue(b, TestValue(field.FieldType, 2));
            }
            var oldA = new Dictionary<string, object>();
            var oldB = new Dictionary<string, object>();
            foreach (FieldInfo field in typeof(ClusterState).GetFields())
            {
                oldA[field.Name] = field.GetValue(a);
                oldB[field.Name] = field.GetValue(b);
            }
            a.SwapCloud(b);
            foreach (FieldInfo field in typeof(ClusterState).GetFields())
            {
                bool moves = cloudFields.Remove(field.Name);
                Assert.True(!Equals(oldA[field.Name], oldB[field.Name]), field.Name + " : même valeur dans les deux foyers, rien n'est vérifié");
                Assert.True(Equals(field.GetValue(a), (moves ? oldB : oldA)[field.Name]), field.Name + " : premier foyer");
                Assert.True(Equals(field.GetValue(b), (moves ? oldA : oldB)[field.Name]), field.Name + " : second foyer");
            }
            Assert.Equal(0, cloudFields.Count, "champs absents de ClusterState : " + string.Join(", ", cloudFields));
        }

        /// <summary>Valeur quelconque de ce type, différente pour chaque numéro (1 ou 2).</summary>
        private static object TestValue(Type type, int number)
        {
            if (type == typeof(bool)) return number == 1;
            if (type == typeof(string)) return "valeur " + number;
            if (type == typeof(Vector3)) return new Vector3(number, 0f, 0f);
            if (type == typeof(Vector3d)) return new Vector3d(number, 0.0, 0.0);
            if (type == typeof(Color)) return new Color(number, 0f, 0f);
            if (type.IsEnum) return Enum.ToObject(type, number);
            if (type == typeof(int) || type == typeof(float) || type == typeof(double)) return Convert.ChangeType(number, type);
            if (type == typeof(float?)) return (float)number;
            return Activator.CreateInstance(type);
        }
    }
}
