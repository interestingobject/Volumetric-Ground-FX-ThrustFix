using System.Collections.Generic;
using GroundBlastFx.Core;

namespace GroundBlastFx.Tests
{
    /// <summary>Journal des sondages vides : il nomme la bonne étape, se tait sur un vrai arrêt et reste borné.</summary>
    public static class EmptySampleLogTests
    {
        private static LaunchPadBench Logged()
        {
            var b = new LaunchPadBench { HeightM = 0.7f };
            var log = new EmptySampleLog();
            b.AfterTick = () => log.Step(b.Tracker, b.Sampler, b.Probe, b.Aggregator, b.Jets, b.Hits);
            return b;
        }

        private static List<string> Lines()
        {
            return GeLog.Lines.FindAll(line => line.StartsWith("Sondage vide : ", System.StringComparison.Ordinal));
        }

        private static void ExpectLine(float thrustKN, SampleFault fault, params string[] parts)
        {
            LaunchPadBench b = Logged();
            b.AddEngine(0f);
            b.FailSample(30, fault);
            b.Ignite(thrustKN);
            b.Run(3f);
            List<string> lines = Lines();
            Assert.Equal(1, lines.Count, fault + " : une seule ligne");
            foreach (string part in parts) Assert.True(lines[0].Contains(part), fault + " : « " + part + " » attendu dans « " + lines[0] + " »");
        }

        [Test]
        public static void NamesTheStepThatFailed()
        {
            const string kept = "sondages manqués=1, ", steam = "Vapeur maintenue.";
            ExpectLine(570f, SampleFault.EngineOut, kept, "étape=moteurs (actif=True, allumé=True, flameout=True", steam);
            ExpectLine(570f, SampleFault.VesselPacked, kept, "étape=vaisseau (chargé=True, figé=True)", steam);
            // Lot de rayons vide : le même rayon relancé retrouve la table. Une grosse poussée sonde plus loin que la mer.
            ExpectLine(97f, SampleFault.RaysEmpty, kept, "étape=rayon (trouvé=rien", "même rayon relancé=« table du banc » à 0.70 m", "dernier sol à 0.70 m", steam);
            ExpectLine(570f, SampleFault.RaysEmpty, kept, "étape=rayon (trouvé=Water à 72.70 m", "même rayon relancé=« table du banc » à 0.70 m", steam);
            ExpectLine(2500f, SampleFault.RaysEmpty, kept, "étape=rayon (trouvé=Water à 72.70 m", "même rayon relancé=« table du banc » à 0.70 m", steam);
            // Décor absent de la scène : le rayon relancé ne trouve rien non plus.
            ExpectLine(97f, SampleFault.SceneryGone, kept, "étape=rayon (trouvé=rien", "même rayon relancé=rien", steam);
        }

        [Test]
        public static void ALongGapSaysThatTheSteamWasCut()
        {
            LaunchPadBench b = Logged();
            b.AddEngine(0f);
            for (int sample = 30; sample < 34; sample++) b.FailSample(sample, SampleFault.RaysEmpty);
            b.Ignite(97f);
            b.Run(3f);
            List<string> lines = Lines();
            Assert.Equal(1, lines.Count, "une ligne pour les quatre sondages");
            Assert.True(lines[0].Contains("sondages manqués=4, ") && lines[0].Contains("Vapeur coupée puis reprise."), lines[0]);
        }

        [Test]
        public static void ShutdownsAndMergingSpotsWriteNothing()
        {
            LaunchPadBench b = Logged();
            b.AddEngine(-1.5f);
            b.AddEngine(1.5f);
            b.HeightM = 1f;
            b.Ignite(97f);
            b.Run(1f);
            b.Run(0.7f, t => b.HeightM = 1f + 20f * t);
            Assert.Equal(1, b.BurningSpots, "taches réunies");
            b.Run(0.7f, t => b.HeightM = 15f - 20f * t);
            Assert.Equal(2, b.BurningSpots, "taches séparées dans la seconde");
            Assert.True(Lines().Count == 0, "taches réunies puis séparées : " + string.Join(" | ", Lines()));
            b.Shutdown();
            b.Run(3f);
            b.Ignite(97f);
            b.Run(1f);
            Assert.Equal(0, Lines().Count, "arrêt puis rallumage trois secondes plus tard");
        }

        [Test]
        public static void StopsAtTwelveLinesPerScene()
        {
            LaunchPadBench b = Logged();
            b.AddEngine(0f);
            for (int sample = 10; sample < 100; sample += 3) b.FailSample(sample, SampleFault.RaysEmpty);
            b.Ignite(97f);
            b.Run(5f);
            List<string> lines = Lines();
            Assert.Equal(12, lines.Count, "trente sondages vides");
            Assert.True(lines[11].Contains("limite de 12 lignes atteinte"), lines[11]);
        }
    }
}
