using System;
using System.Collections.Generic;
using GroundBlastFx.Contracts;
using GroundBlastFx.Core;

namespace GroundBlastFx.Tests
{
    /// <summary>
    /// Vapeur du pas de tir pendant un tir complet, sur le banc : elle coule sans à-coups tant qu'un moteur brûle, s'arrête
    /// avec lui, et chaque allumage donne une seule déflagration. Poussées, hauteurs et sondages vides viennent de journaux
    /// de vol (fusée de 570 kN, avion à deux moteurs de 97 kN, pas de tir de niveau 2).
    /// </summary>
    public static class PadSteamTests
    {
        private const float RocketKN = 570f, JetKN = 97f;

        private static readonly SampleFault[] AllFaults =
        {
            SampleFault.EngineOut, SampleFault.RaysEmpty, SampleFault.SceneryGone, SampleFault.VesselPacked,
        };

        private static LaunchPadBench Rocket(float heightM)
        {
            var b = new LaunchPadBench { HeightM = heightM };
            b.AddEngine(0f);
            b.Run(0.5f);
            return b;
        }

        /// <summary>Deux moteurs à 3 m l'un de l'autre : deux foyers près du sol, un seul dès que leurs taches se touchent.</summary>
        private static LaunchPadBench TwinJet(float heightM)
        {
            var b = new LaunchPadBench { HeightM = heightM };
            b.AddEngine(-1.5f);
            b.AddEngine(1.5f);
            b.Run(0.5f);
            return b;
        }

        /// <summary>Les deux sondages qui sont revenus vides à chaque décollage de la fusée dans les journaux.</summary>
        private static void FailTheLoggedSamples(LaunchPadBench b, SampleFault fault)
        {
            b.FailSample(4, fault);
            b.FailSample(7, fault);
        }

        private static void Expect(LaunchPadBench b, string name, int expected, string when)
        {
            Assert.Equal(expected, b.Count(name), when + " : nombre de " + name + " [" + b.Story() + "]");
        }

        // --- Sondages vides, arrêt, allumage ---

        [Test]
        public static void EmptySamplesAtLiftOffLeaveOneBlastAndASteadyFeed()
        {
            foreach (SampleFault fault in AllFaults)
            {
                LaunchPadBench b = Rocket(0.05f);
                FailTheLoggedSamples(b, fault);
                b.Ignite(RocketKN);
                b.Run(3f);
                Expect(b, "PulseStart", 1, fault + " au décollage");
                Expect(b, "FeedStart", 1, fault + " au décollage");
                Expect(b, "FeedStop", 0, fault + " au décollage");
            }
        }

        [Test]
        public static void AnEmptySampleInFullBurnChangesNothing()
        {
            foreach (SampleFault fault in AllFaults)
            {
                LaunchPadBench b = Rocket(5f);
                b.FailSample(75, fault);
                b.Ignite(RocketKN);
                b.Run(2.8f);
                float before = b.SteamAtMouth(0);
                b.Run(1.2f);
                Expect(b, "PulseStart", 1, fault + " en plein tir");
                Expect(b, "FeedStop", 0, fault + " en plein tir");
                Assert.Near(before, b.SteamAtMouth(0), 0.15, fault + " en plein tir : vapeur à la bouche");
            }
        }

        [Test]
        public static void TwoMissingSamplesKeepTheFeedAndTheThirdStopsIt()
        {
            LaunchPadBench b = Rocket(1f);
            b.Ignite(RocketKN);
            b.Run(2f);
            b.Shutdown();
            b.NextSample();
            b.NextSample();
            Expect(b, "FeedStop", 0, "deux sondages sans jet");
            b.Ignite(RocketKN);
            b.Run(1f);
            Expect(b, "PulseStart", 1, "retour après deux sondages");
            b.Shutdown();
            b.NextSample();
            b.NextSample();
            Expect(b, "FeedStop", 0, "deux nouveaux sondages sans jet");
            b.NextSample();
            Expect(b, "FeedStop", 1, "troisième sondage sans jet");
        }

        [Test]
        public static void LosingOneOfTwoJetsBrieflyDoesNotRetriggerTheBlast()
        {
            var b = new LaunchPadBench { HeightM = 1f };
            b.AddEngine(0f);
            var second = b.AddEngine(0.5f);
            b.Ignite(JetKN);
            b.Run(2f);
            Assert.Equal(1, b.BurningSpots, "les deux jets alimentent le même foyer");
            second.flameout = true;
            b.NextSample();
            b.NextSample();
            second.flameout = false;
            b.Run(1f);
            Expect(b, "PulseStart", 1, "un seul jet a manqué deux fois");
            Expect(b, "FeedStop", 0, "l'autre moteur tourne toujours");
            LaunchPadBench.SetThrust(second, 0f);
            b.Run(1f);
            LaunchPadBench.SetThrust(second, JetKN);
            b.Run(1f);
            Expect(b, "PulseStart", 2, "vrai rallumage du deuxième moteur");
        }

        [Test]
        public static void AnEarlyPartialGapDoesNotCancelTheFirstBlast()
        {
            var b = new LaunchPadBench { HeightM = 1f };
            b.AddEngine(0f);
            var second = b.AddEngine(0.5f);
            b.Ignite(JetKN);
            b.NextSample();
            second.flameout = true;
            b.NextSample();
            second.flameout = false;
            b.Run(1f);
            Expect(b, "PulseStart", 1, "un jet a manqué pendant la confirmation de l'allumage");
        }

        [Test]
        public static void HoldingSteamAddsNoScorchDose()
        {
            LaunchPadBench b = Rocket(1f);
            var scorch = new ScorchManager();
            var marks = new ScorchMark[1];
            scorch.Clear();
            b.Ignite(RocketKN);
            b.Run(1f);
            scorch.Update(b.Tracker, b.Body, 0.1f);
            Assert.Equal(1, scorch.BuildOutput(marks, b.Body), "trace du jet initial");
            float strength = marks[0].Strength01;
            float age = marks[0].AgeS;
            b.Shutdown();
            for (int i = 0; i < 2; i++)
            {
                b.NextSample();
                Assert.Equal(1, b.BurningSpots, "vapeur maintenue");
                scorch.Update(b.Tracker, b.Body, 0.04f);
                Assert.Equal(1, scorch.BuildOutput(marks, b.Body), "trace encore présente");
                Assert.Near(strength, marks[0].Strength01, 0, "aucune dose sans impact");
                Assert.True(marks[0].AgeS > age, "la trace refroidit");
                age = marks[0].AgeS;
            }
            b.Ignite(RocketKN);
            b.NextSample();
            scorch.Update(b.Tracker, b.Body, 0.04f);
            Assert.Equal(1, scorch.BuildOutput(marks, b.Body), "trace après le retour du jet");
            Assert.True(marks[0].Strength01 > strength, "la trace chauffe de nouveau");
            scorch.Clear();
        }

        [Test]
        public static void SwitchingEnginesAtConstantThrustGivesOneNewBlast()
        {
            var b = new LaunchPadBench { HeightM = 1f };
            var first = b.AddEngine(-6f);
            var second = b.AddEngine(6f);
            LaunchPadBench.SetThrust(first, JetKN);
            b.Run(2f);
            LaunchPadBench.SetThrust(first, 0f);
            LaunchPadBench.SetThrust(second, JetKN);
            b.Run(1f);
            Expect(b, "PulseStart", 2, "un moteur s'arrête quand son voisin s'allume");
        }

        [Test]
        public static void AnUnrelatedCutoffDoesNotMaskAnIgnition()
        {
            var b = new LaunchPadBench { HeightM = 1f };
            b.AddEngine(0f);
            var booster = b.AddEngine(0.5f);
            var other = b.AddEngine(12f, new Vessel());
            b.Ignite(JetKN);
            LaunchPadBench.SetThrust(booster, 0f);
            b.Run(2f);
            Expect(b, "PulseStart", 2, "deux vaisseaux");
            LaunchPadBench.SetThrust(other, 0f);
            LaunchPadBench.SetThrust(booster, JetKN);
            b.Run(1f);
            Expect(b, "PulseStart", 3, "allumage pendant l'arrêt de l'autre vaisseau");
        }

        [Test]
        public static void OnlyARealShutdownStopsTheSteam()
        {
            LaunchPadBench b = Rocket(5f);
            b.FailSample(50, SampleFault.RaysEmpty);
            b.Ignite(RocketKN);
            b.Run(3f);
            Expect(b, "FeedStop", 0, "moteur allumé");

            b.Shutdown();
            b.Run(0.25f);
            Expect(b, "FeedStop", 1, "0,25 s après l'arrêt du moteur");
            int puffs = b.PuffCount;
            for (int i = 0; i < 10; i++)
            {
                b.Run(0.5f);
                Assert.True(b.PuffCount <= puffs, "aucune bouffée ne naît après l'arrêt : " + puffs + " puis " + b.PuffCount);
            }
            Assert.True(b.SteamAtMouth(0) < 0.05f && b.SteamAtMouth(1) < 0.05f, "la bouche se vide après l'arrêt : " + b.SteamAtMouth(0));
        }

        [Test]
        public static void EachIgnitionGivesExactlyOneBlast()
        {
            LaunchPadBench b = Rocket(0.05f);
            for (int ignition = 1; ignition <= 3; ignition++)
            {
                FailTheLoggedSamples(b, SampleFault.RaysEmpty);
                b.Ignite(RocketKN);
                b.Run(2f);
                Expect(b, "PulseStart", ignition, "allumage n° " + ignition);
                b.Shutdown();
                b.Run(1f);
            }
        }

        [Test]
        public static void LightingMoreEnginesGivesTheirBlast()
        {
            // Un deuxième moteur dans le même foyer, puis un troisième assez loin pour former le sien.
            var b = new LaunchPadBench { HeightM = 1f };
            var first = b.AddEngine(0f);
            var second = b.AddEngine(0.5f);
            var third = b.AddEngine(6f);
            LaunchPadBench.SetThrust(first, 300f);
            b.Run(2f);
            Expect(b, "PulseStart", 1, "premier moteur");
            LaunchPadBench.SetThrust(second, 300f);
            b.Run(2f);
            Expect(b, "PulseStart", 2, "deuxième moteur, même foyer");
            LaunchPadBench.SetThrust(third, 300f);
            b.Run(2f);
            Expect(b, "PulseStart", 3, "troisième moteur, foyer voisin");
        }

        [Test]
        public static void ASlowThrottleRampGivesNoBlast()
        {
            var b = new LaunchPadBench { HeightM = 1f };
            var engine = b.AddEngine(0f);
            b.Run(4f, t => LaunchPadBench.SetThrust(engine, 10f + 140f * t));
            Expect(b, "PulseStart", 0, "montée de 10 à 570 kN en 4 s");
            Expect(b, "FeedStart", 1, "montée de 10 à 570 kN en 4 s");
        }

        // --- Rayon central vide au-dessus du pas : il ne reste que le niveau de la mer, 72 m sous la table ---

        /// <summary>Un tir de 4 s : vitesse de sortie, vapeur aux deux bouches et hauteur de l'impact à chaque image.</summary>
        private static List<float[]> Film(float thrustKN, float heightM, bool landing, params int[] emptySamples)
        {
            var b = new LaunchPadBench { HeightM = heightM };
            if (landing) b.Rocket.situation = Vessel.Situations.FLYING;
            b.AddEngine(0f);
            foreach (int sample in emptySamples) b.FailSample(sample, SampleFault.RaysEmpty);
            b.Ignite(thrustKN);
            var film = new List<float[]>();
            for (int frame = 0; frame < 240; frame++)
            {
                b.Frame();
                ClusterState spot = b.BurningSpot;
                film.Add(spot == null ? new float[4] : new[] { b.ExitSpeed, b.SteamAtMouth(0), b.SteamAtMouth(1), spot.WorldImpact.y });
            }
            return film;
        }

        private static void ExpectSameFilm(List<float[]> expected, List<float[]> film, string when)
        {
            for (int frame = 0; frame < film.Count; frame++)
            {
                string at = when + ", image " + frame;
                Assert.Near(expected[frame][0], film[frame][0], 0.1, at + " : vitesse de sortie (m/s)");
                Assert.Near(expected[frame][1], film[frame][1], 0.01, at + " : vapeur à la bouche 0");
                Assert.Near(expected[frame][2], film[frame][2], 0.01, at + " : vapeur à la bouche 1");
                Assert.Near(expected[frame][3], film[frame][3], 0.1, at + " : hauteur de l'impact (m)");
            }
        }

        private static void CheckEmptyRays(float thrustKN, bool landing)
        {
            foreach (float heightM in new[] { 0.7f, 20f })
            {
                string when = thrustKN + " kN à " + heightM + " m, sondage vide ";
                List<float[]> expected = Film(thrustKN, heightM, landing);
                ExpectSameFilm(expected, Film(thrustKN, heightM, landing, 4, 7, 75), when + "trois fois, séparément");
                ExpectSameFilm(expected, Film(thrustKN, heightM, landing, 75, 76), when + "deux fois de suite");
            }
        }

        [Test]
        public static void AnEmptyRayDoesNotSendASmallRocketToTheSea() { CheckEmptyRays(RocketKN, false); }

        [Test]
        public static void AnEmptyRayDoesNotSendAHeavyRocketToTheSea()
        {
            // À partir de 1,4 MN, la zone du foyer dépasse 72 m : il acceptait l'impact sur la mer et y descendait.
            CheckEmptyRays(1400f, false);
            CheckEmptyRays(2500f, false);
            CheckEmptyRays(8000f, false);
        }

        [Test]
        public static void AnEmptyRayDoesNotSendALandingRocketToTheSea() { CheckEmptyRays(2500f, true); }

        [Test]
        public static void OneEmptyRayAmongTwoEnginesKeepsTheSameSteam()
        {
            foreach (float thrustKN in new[] { 285f, 700f, 2500f })
                for (int lost = 0; lost < 2; lost++)
                {
                    var b = new LaunchPadBench { HeightM = 5f, LostEngine = lost };
                    b.AddEngine(-0.6f);
                    b.AddEngine(0.6f);
                    b.FailSample(75, SampleFault.OneJetEmpty);
                    b.Ignite(thrustKN);
                    while (b.SamplesSinceIgnition <= 75) b.Frame();
                    string when = "2 × " + thrustKN + " kN, moteur " + lost + " sans rayon";
                    Assert.Equal(1, b.BurningSpots, when + " : nombre de foyers");
                    b.Run(1f);
                    Expect(b, "PulseStart", 1, when);
                    Expect(b, "FeedStart", 1, when);
                    Expect(b, "FeedStop", 0, when);
                }
        }

        [Test]
        public static void AnEmptyRayAtIgnitionOnlyDelaysTheSteam()
        {
            foreach (float thrustKN in new[] { RocketKN, 2500f })
            {
                LaunchPadBench b = Rocket(0.7f);
                b.FailSample(0, SampleFault.RaysEmpty);
                b.Ignite(thrustKN);
                b.NextSample();
                b.NextSample();
                Assert.Equal((int)SurfaceKind.LaunchPad, (int)b.BurningSpot.Surface, thrustKN + " kN : surface du foyer");
                b.Run(1f);
                Expect(b, "PulseStart", 1, thrustKN + " kN, premier sondage vide");
                Expect(b, "FeedStart", 1, thrustKN + " kN, premier sondage vide");
            }
        }

        [Test]
        public static void ARocketThatReallyLeavesForTheSeaIsFollowed()
        {
            foreach (float thrustKN in new[] { RocketKN, 2500f })
            {
                LaunchPadBench b = Rocket(5f);
                for (int sample = 75; sample < 100; sample++) b.FailSample(sample, SampleFault.SceneryGone);
                b.Ignite(thrustKN);
                while (b.SamplesSinceIgnition <= 76) b.Frame();
                Assert.Near(5, b.BurningSpot.StandoffM, 0.1, thrustKN + " kN : deux sondages au-dessus de la mer, le foyer attend");
                b.NextSample();
                Assert.Near(77, b.BurningSpot.StandoffM, 0.1, thrustKN + " kN : au troisième, le jet souffle sur la mer");
            }
        }

        // --- Foyers voisins ---

        [Test]
        public static void SpotsThatMergeOrSplitGiveNoBlast()
        {
            LaunchPadBench b = TwinJet(1f);
            b.Ignite(JetKN);
            b.Run(1.5f);
            Expect(b, "PulseStart", 2, "allumage des deux moteurs");
            for (int k = 0; k < 2; k++)
            {
                b.Run(1.5f, t => b.HeightM = 1f + 14f * Math.Min(t, 1f));
                Assert.Equal(1, b.BurningSpots, "à 15 m, un seul foyer");
                Expect(b, "PulseStart", 2, "foyers réunis");
                b.Run(1.5f, t => b.HeightM = 15f - 14f * Math.Min(t, 1f));
                Assert.Equal(2, b.BurningSpots, "à 1 m, deux foyers");
                Expect(b, "PulseStart", 2, "foyers séparés");
            }
        }

        [Test]
        public static void ASeparateIgnitionDuringAMergeGivesOneBlast()
        {
            var b = new LaunchPadBench { HeightM = 1f };
            b.AddEngine(-1.5f);
            b.AddEngine(1.5f);
            var booster = b.AddEngine(12f);
            b.Ignite(JetKN);
            LaunchPadBench.SetThrust(booster, 0f);
            b.Run(2f);
            Expect(b, "PulseStart", 2, "deux foyers");
            b.HeightM = 12f;
            LaunchPadBench.SetThrust(booster, JetKN);
            b.Run(1f);
            Assert.Equal(2, b.BurningSpots, "un foyer réuni et un nouveau");
            Expect(b, "PulseStart", 3, "seul le nouveau moteur s'allume");
            PadEvent ignition = b.Events.FindLast(e => e.Names.Contains("PulseStart"));
            Assert.Near(JetKN / 1000f, ignition.ThrustMN, 0.001, "déflagration au nouveau foyer");
        }

        [Test]
        public static void DustAwayFromThePadStillStopsImmediately()
        {
            LaunchPadBench b = Rocket(1f);
            b.OffsetX = 100f;
            b.Ignite(RocketKN);
            b.Run(1f);
            Assert.Equal(1, b.BurningSpots, "souffle sur le terrain");
            b.Shutdown();
            b.NextSample();
            Assert.Equal(0, b.BurningSpots, "arrêt dès le premier sondage hors du pas");
        }

        [Test]
        public static void ABurningSpotKeepsItsJetNextToOneThatJustStopped()
        {
            foreach (float shiftM in new[] { -3f, -2f, -1f, 1f, 2f, 3f })
            {
                LaunchPadBench b = TwinJet(1f);
                b.Ignite(JetKN);
                b.Run(1.5f);
                b.HeightM = 12f;
                b.Run(0.75f);
                Assert.Equal(1, b.BurningSpots, "à 12 m, un seul foyer");
                int burning = b.BurningSpotId, stops = b.Count("FeedStop");
                b.OffsetX = shiftM;
                b.Run(0.6f);
                Assert.Equal(burning, b.BurningSpotId, "la fusée glisse de " + shiftM + " m : le même foyer garde le jet [" + b.Story() + "]");
                Expect(b, "FeedStop", stops, "la fusée glisse de " + shiftM + " m");
            }
        }

        // --- Feu du pas, de jour ---

        [Test]
        public static void TheFireFadesSmoothlyWhenTheRocketSlidesOffThePad()
        {
            LaunchPadBench b = Rocket(1f);
            b.Ignite(RocketKN);
            b.Run(1f);
            Assert.Near(-0.55, b.Drawn.Seen(0, "_GENight"), 0.001, "sur le pas : feu au cœur de la vapeur");
            float last = -0.55f, step = 0f;
            for (int frame = 0; frame < 300; frame++)
            {
                b.OffsetX = Math.Min(frame * 0.5f, 100f);
                b.Frame();
                float now = b.Drawn.Seen(0, "_GENight");
                step = Math.Max(step, Math.Abs(now - last));
                last = now;
            }
            Assert.Near(0, last, 0.001, "sur l'herbe : lumière du jour, comme avant");
            Assert.True(step < 0.08f, "la lueur saute de " + step.ToString("F3") + " en une image");
        }

        // --- Régularité ---

        /// <summary>
        /// Avant, une bouffée entière apparaissait d'un coup à chaque bouche toutes les 0,2 à 0,5 s : de 30 à 50 % de la vue
        /// autour de la bouche changeait en une image.
        /// </summary>
        private const float LargestStep = 0.10f, LargestSwing = 0.20f;

        [Test]
        public static void SteamFlowsEvenlyInAHover()
        {
            // Hauteur, vitesse de sortie du journal, vapeur moyenne à la bouche dans la version 1.1.0.
            CheckHover(5f, 35f, 0.503f);
            CheckHover(28.6f, 21f, 0.553f);
            CheckHover(37.5f, 16f, 0.567f);
        }

        private static void CheckHover(float heightM, float speedMs, float usualSteam)
        {
            LaunchPadBench b = Rocket(heightM);
            b.Ignite(RocketKN);
            b.Run(5f);
            Assert.Near(speedMs, b.ExitSpeed, 0.5, "vitesse de sortie à " + heightM + " m");
            for (int mouth = 0; mouth < 2; mouth++)
            {
                float last = b.SteamAtMouth(mouth), step = 0f, least = last, most = last, sum = 0f;
                int frames = 0;
                for (; frames < 300; frames++)
                {
                    b.Frame();
                    float now = b.SteamAtMouth(mouth);
                    step = Math.Max(step, Math.Abs(now - last));
                    least = Math.Min(least, now);
                    most = Math.Max(most, now);
                    sum += now;
                    last = now;
                }
                string where = speedMs + " m/s, bouche " + mouth;
                Assert.True(step <= LargestStep, where + " : la vapeur saute de " + step.ToString("F3") + " en une image");
                Assert.True(most - least <= LargestSwing, where + " : la vapeur varie de " + least.ToString("F3") + " à " + most.ToString("F3"));
                Assert.Near(usualSteam, sum / frames, 0.05, where + " : même quantité de vapeur qu'avant");
            }
        }

        [Test]
        public static void SteamFlowsEvenlyDuringTheClimb()
        {
            // Montée de la fusée des journaux : de 35 m/s au sol à 6,7 m/s, vitesse à laquelle l'alimentation s'arrête.
            LaunchPadBench b = Rocket(0.05f);
            b.Ignite(RocketKN);
            float[] last = null;
            float step = 0f, stepTime = 0f, time = 0f, speed = 0f;
            while (b.Count("FeedStop") == 0 && time < 15f)
            {
                speed = b.ExitSpeed;
                b.HeightM = 0.05f + 0.9f * time * time;
                b.Frame();
                time += LaunchPadBench.FrameS;
                if (time < 1.5f) continue; // la déflagration de l'allumage
                float[] now = { b.SteamAtMouth(0), b.SteamAtMouth(1) };
                for (int mouth = 0; last != null && mouth < 2; mouth++)
                {
                    float change = Math.Abs(now[mouth] - last[mouth]);
                    if (change > step) { step = change; stepTime = time; }
                }
                last = now;
            }
            Assert.Near(6.7, speed, 0.7, "vitesse de sortie quand l'alimentation s'arrête");
            Assert.True(step <= LargestStep, "la vapeur saute de " + step.ToString("F3") + " en une image, " + stepTime.ToString("F2") + " s après l'allumage");
            Expect(b, "PulseStart", 1, "montée");
            Expect(b, "FeedStart", 1, "montée");
        }
    }
}
