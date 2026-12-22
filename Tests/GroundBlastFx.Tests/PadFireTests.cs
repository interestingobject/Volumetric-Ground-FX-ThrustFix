using GroundBlastFx.Contracts;
using GroundBlastFx.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using QualityLevel = GroundBlastFx.Contracts.QualityLevel;

namespace GroundBlastFx.Tests
{
    /// <summary>
    /// Lueur du feu dans la vapeur d'un pas de tir : au cœur de la vapeur le jour, inchangée la nuit, inchangée partout
    /// ailleurs. Ces tests lisent l'obscurité (_GENight) que reçoivent la passe du volume et celle de la composition.
    /// </summary>
    public static class PadFireTests
    {
        private const int Volume = 0, Composite = 1;     // passes de GroundVolume.shader
        private const int GroundGroup = 1, WaterGroup = 2;
        private const float Day = 1f, Dusk = 0.25f, Night = 0f;

        private sealed class Picture
        {
            public readonly CommandBuffer Ground = new CommandBuffer(), Water = new CommandBuffer();
            public FlameLightParams SceneLight;
        }

        private static ImpingementCluster Spot(SurfaceKind surface, float flame)
        {
            return new ImpingementCluster
            {
                Id = 1 + (int)surface, Surface = surface, Medium = MediumKind.Atmosphere, EnginesActive = true,
                TimeSinceIgnitionS = 2f, TotalThrustN = 570000f, ExhaustVelocityMs = 2750f, WallJetVelocityMs = 60f,
                NozzleCenterWorld = Vector3.up * 5f, StandoffM = 5f, SurfaceNormalWorld = Vector3.up, CloudUpWorld = Vector3.up,
                CloudNorthWorld = Vector3.forward, PlumeAxisWorld = Vector3.down, ImpingementRadiusM = 2f,
                CloudFrontRadiusM = 30f, MaxCloudRadiusM = 72f, AmbientPressurePa = 101325f, AmbientDensityKgM3 = 1.2f,
                GravityMs2 = 9.81f, Source01 = 1f, Intensity01 = 1f, Visibility01 = 1f, SteamFraction01 = 0.9f,
                FlameLightColor = new Color(1f, 0.62f, 0.3f), FlameLightIntensity = flame,
            };
        }

        /// <summary>Une image comme dans VolumetricRenderer : le sol et l'eau dans deux tampons de commandes.</summary>
        private static Picture Draw(float sunlight, params ImpingementCluster[] spots)
        {
            var camera = new Camera();
            camera.transform.position = new Vector3(60f, 15f, 0f);
            RenderCore.Log = line => { };
            RenderCore.Ground = null;
            var settings = new RendererSettings { Quality = QualityLevel.Ultra };
            var core = new RenderCore(new AssetBundle());
            core.Configure(settings);
            var sun = new Color(sunlight, sunlight, sunlight);
            RenderEnvironment env = RenderEnvironment.FromSun(Vector3.up, sun, Vector3.up, 1f, Color.white, 2f, 1f / 60f);
            core.Prepare(camera, spots, spots.Length, new ScorchMark[1], 0, settings, ref env);
            var picture = new Picture { SceneLight = core.Lights[0] };
            core.Record(picture.Ground, 640, 360, 2, GroundGroup);
            core.Record(picture.Water, 640, 360, 2, WaterGroup);
            return picture;
        }

        private static float Darkness(CommandBuffer commands, int pass)
        {
            return commands.Seen(pass, "_GENight");
        }

        [Test]
        public static void ByDayThePadFireStaysInsideTheSteam()
        {
            Picture p = Draw(Day, Spot(SurfaceKind.LaunchPad, 0.75f));
            Assert.Near(-0.55, Darkness(p.Ground, Volume), 1e-4, "lueur resserrée dans la vapeur");
            Assert.Near(0, Darkness(p.Ground, Composite), 0, "ombre du nuage et traces au sol : plein jour, comme avant");
            Assert.Near(0.75 * 0.8 * 0.12 * 0.85, p.SceneLight.Intensity, 1e-4, "lumière sur le décor, comme avant");
        }

        [Test]
        public static void AtNightThePadFireIsUnchanged()
        {
            Picture p = Draw(Night, Spot(SurfaceKind.LaunchPad, 0.75f));
            Assert.Near(1, Darkness(p.Ground, Volume), 0, "vapeur");
            Assert.Near(1, Darkness(p.Ground, Composite), 0, "sol");
            Assert.Near(0.75 * 0.8 * 0.85, p.SceneLight.Intensity, 1e-4, "lumière sur le décor");
        }

        [Test]
        public static void TheFireSpreadsSteadilyAsNightFalls()
        {
            float last = -0.56f;
            for (float sunlight = 0.5f; sunlight >= 0f; sunlight -= 0.02f)
            {
                Picture p = Draw(sunlight, Spot(SurfaceKind.LaunchPad, 0.75f));
                float volume = Darkness(p.Ground, Volume), scene = Darkness(p.Ground, Composite);
                Assert.True(volume >= last && volume <= scene, "soleil " + sunlight.ToString("F2") + " : " + last + " puis " + volume + ", scène " + scene);
                last = volume;
            }
            Assert.Near(1, last, 1e-4, "nuit");
        }

        [Test]
        public static void OtherSurfacesAreUnchanged()
        {
            foreach (SurfaceKind surface in new[] { SurfaceKind.Unknown, SurfaceKind.Terrain, SurfaceKind.Structure, SurfaceKind.VesselDeck, SurfaceKind.Water })
                foreach (float sunlight in new[] { Day, Dusk, Night })
                {
                    Picture p = Draw(sunlight, Spot(surface, 0.75f));
                    CommandBuffer drawn = surface == SurfaceKind.Water ? p.Water : p.Ground;
                    Assert.Near(Darkness(drawn, Composite), Darkness(drawn, Volume), 0, surface + ", soleil " + sunlight);
                }
        }

        [Test]
        public static void APadFireLeavesOtherCloudsAlone()
        {
            // L'eau a sa propre passe. Un nuage de poussière sans moteur ne compte pas ; un autre moteur compte selon sa flamme.
            Picture p = Draw(Day, Spot(SurfaceKind.LaunchPad, 0.75f), Spot(SurfaceKind.Water, 0.75f));
            Assert.Near(-0.55, Darkness(p.Ground, Volume), 1e-4, "pas de tir à côté de l'eau");
            Assert.Near(0, Darkness(p.Water, Volume), 0, "eau à côté d'un pas de tir");
            p = Draw(Day, Spot(SurfaceKind.LaunchPad, 0.75f), Spot(SurfaceKind.Terrain, 0f));
            Assert.Near(-0.55, Darkness(p.Ground, Volume), 1e-4, "poussière qui retombe");
            p = Draw(Day, Spot(SurfaceKind.LaunchPad, 0.2f), Spot(SurfaceKind.Terrain, 0.6f));
            Assert.Near(-0.55 / 4, Darkness(p.Ground, Volume), 1e-4, "feu du pas trois fois plus faible que l'autre");
            p = Draw(Day, Spot(SurfaceKind.LaunchPad, 0f), Spot(SurfaceKind.Terrain, 0.6f));
            Assert.Near(0, Darkness(p.Ground, Volume), 0, "feu du pas éteint");
        }
    }
}
