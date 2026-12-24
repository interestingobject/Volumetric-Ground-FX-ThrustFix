using System;
using System.Collections.Generic;
using System.Globalization;
using GroundBlastFx.Contracts;
using GroundBlastFx.Core;
using GroundBlastFx.Model;
using GroundBlastFx.Rendering;
using GroundBlastFx.Surface;
using UnityEngine;
using QualityLevel = GroundBlastFx.Contracts.QualityLevel;

namespace GroundBlastFx.Tests
{
    /// <summary>
    /// Panne d'un seul sondage pendant le tir, à chaque étape où il peut revenir vide : moteur lu comme éteint, lot de
    /// rayons vide, décor absent de la scène physique, vaisseau figé, rayons vides sous un seul moteur (LostEngine).
    /// </summary>
    internal enum SampleFault { EngineOut, RaysEmpty, SceneryGone, VesselPacked, OneJetEmpty }

    /// <summary>Une ligne « Vapeur du pad » du journal du mod.</summary>
    internal sealed class PadEvent
    {
        public int Spot;
        public string Names;
        public float ThrustMN;
    }

    /// <summary>
    /// Banc « pas de tir » hors du jeu : une fusée simulée au-dessus d'un pas à deux bouches (mesures du pas niveau 2 du
    /// KSC) et la vraie chaîne du mod, de la lecture des moteurs aux bouffées envoyées au GPU, dans l'ordre de
    /// GroundBlastFxAddon : sondage dans Update, foyers et rendu dans LateUpdate.
    /// </summary>
    internal sealed class LaunchPadBench
    {
        public const float FrameS = 1f / 60f;
        private const float DeckRadiusM = 15f, GroundDropM = 4.4f;
        private const int SceneryMask = 1 << 15;

        public readonly Vessel Rocket = new Vessel();
        public readonly CelestialBody Body = new CelestialBody();
        public readonly ClusterTracker Tracker = new ClusterTracker();
        public readonly List<PadEvent> Events = new List<PadEvent>();
        /// <summary>Hauteur (m) des tuyères au-dessus de la table du pas, et décalage horizontal de la fusée.</summary>
        public float HeightM = 0.7f, OffsetX = 0f;
        public Vector3 CameraPosition { set { _camera.transform.position = value; } }
        /// <summary>Numéro du moteur touché par SampleFault.OneJetEmpty.</summary>
        public int LostEngine = 0;
        /// <summary>Sondages faits depuis l'allumage.</summary>
        public int SamplesSinceIgnition { get; private set; }

        private readonly List<ModuleEngines> _engines = new List<ModuleEngines>();
        private readonly List<Vector3> _nozzles = new List<Vector3>();
        private readonly Dictionary<int, SampleFault> _faults = new Dictionary<int, SampleFault>();

        public readonly EngineSampler Sampler = new EngineSampler();
        public readonly SurfaceProbe Probe = new SurfaceProbe();
        public readonly ImpactAggregator Aggregator = new ImpactAggregator();
        public readonly JetBuffer Jets = new JetBuffer();
        public readonly JetHit[] Hits = new JetHit[64];
        /// <summary>Commandes de dessin de la dernière image (tout sauf l'eau).</summary>
        public readonly UnityEngine.Rendering.CommandBuffer Drawn = new UnityEngine.Rendering.CommandBuffer();
        /// <summary>Appelé juste après EndTick, comme le journal des sondages vides dans GroundBlastFxAddon.</summary>
        public Action AfterTick = null;

        private readonly SurfaceClassifier _classifier = new SurfaceClassifier();
        private readonly ImpingementCluster[] _clusters = new ImpingementCluster[ClusterTracker.MaxClusters];
        private int _drawnClouds;
        private readonly ScorchMark[] _marks = new ScorchMark[1];
        private readonly RendererSettings _settings = new RendererSettings { Quality = QualityLevel.Ultra };
        private readonly AssetBundle _bundle = new AssetBundle();
        private readonly Camera _camera = new Camera();
        private readonly RenderCore _core;
        private float _sampleTimer;
        private static bool _sceneryGone;

        public LaunchPadBench()
        {
            Time.time = 0f;
            Physics.Scene = Raycast;
            RaycastCommand.ComesBackEmpty = null;
            _sceneryGone = false;
            FlightGlobals.VesselsLoaded.Clear();
            FlightGlobals.VesselsLoaded.Add(Rocket);
            GeLog.Lines.Clear();
            _camera.transform.position = new Vector3(60f, 15f, 0f);

            var pad = new LaunchPadRegistry.Pad { OutletCount = 2 };
            AddOutlet(pad, 0, 10.9f, 1f);
            AddOutlet(pad, 1, -12.1f, -1f);
            _classifier.Pads.Only = pad;
            Tracker.Pads = _classifier.Pads;
            Sampler.Pads = _classifier.Pads;
            Probe.Init();

            RenderCore.Log = ReadLog;
            RenderCore.Ground = new BenchGround();
            _core = new RenderCore(_bundle);
            _core.Configure(_settings);
        }

        private static void AddOutlet(LaunchPadRegistry.Pad pad, int i, float north, float direction)
        {
            pad.Outlets[i] = new Transform { position = new Vector3(0f, -0.1f, north) };
            pad.OutletDir[i] = new Vector3(0f, 0f, direction);
            pad.GroundDropM[i] = GroundDropM;
            pad.GroundEdgeM[i] = 5f;
        }

        /// <summary>Ajoute un moteur éteint, à x mètres à l'est et z mètres au nord de l'axe de la fusée.</summary>
        public ModuleEngines AddEngine(float x, Vessel vessel = null, float z = 0f)
        {
            if (vessel == null) vessel = Rocket;
            if (!FlightGlobals.VesselsLoaded.Contains(vessel)) FlightGlobals.VesselsLoaded.Add(vessel);
            var part = new Part { partInfo = new AvailablePart { name = "moteur" }, vessel = vessel };
            var engine = new ModuleEngines();
            engine.thrustTransforms.Add(new Transform { forward = Vector3.down });
            part.Modules.Add(engine);
            vessel.parts.Add(part);
            _engines.Add(engine);
            _nozzles.Add(new Vector3(x, 0f, z));
            return engine;
        }

        public static void SetThrust(ModuleEngines engine, float thrustKN)
        {
            engine.EngineIgnited = thrustKN > 0f;
            engine.finalThrust = thrustKN;
        }

        /// <summary>Allume tous les moteurs juste avant un sondage : l'âge 0 est celui du premier sondage du tir.</summary>
        public void Ignite(float thrustKN)
        {
            foreach (ModuleEngines engine in _engines) SetThrust(engine, thrustKN);
            SamplesSinceIgnition = 0;
        }

        public void Shutdown()
        {
            foreach (ModuleEngines engine in _engines) SetThrust(engine, 0f);
        }

        /// <summary>Rend vide le sondage n° <paramref name="sample"/> du tir (0 = celui de l'allumage).</summary>
        public void FailSample(int sample, SampleFault fault) { _faults[sample] = fault; }

        public void Run(float seconds, Action<float> beforeFrame = null)
        {
            int frames = (int)Math.Round(seconds / FrameS);
            for (int i = 0; i < frames; i++)
            {
                beforeFrame?.Invoke(i * FrameS);
                Frame();
            }
        }

        public void NextSample()
        {
            int before = SamplesSinceIgnition;
            while (SamplesSinceIgnition == before) Frame();
        }

        /// <summary>Une image du jeu.</summary>
        public void Frame()
        {
            Time.time += FrameS;
            Rocket.transform.position = new Vector3(OffsetX, HeightM, 0f);
            for (int i = 0; i < _engines.Count; i++)
                _engines[i].thrustTransforms[0].position = Rocket.transform.position + _nozzles[i];

            // Update : moteurs puis rayons, à 25 Hz.
            float interval = 1f / Config.GeConfig.Physics.SampleRateHz;
            _sampleTimer += FrameS;
            bool sampled = _sampleTimer >= interval;
            bool fails = false;
            SampleFault fault = default;
            if (sampled)
            {
                _sampleTimer = Math.Min(_sampleTimer - interval, interval);
                fails = _faults.TryGetValue(SamplesSinceIgnition, out fault);
                if (fails) SetFault(fault, true);
                Jets.Clear();
                Sampler.Collect(Jets);
                Probe.Schedule(Jets, 8);
            }

            // LateUpdate : foyers puis rendu, à chaque image.
            if (sampled)
            {
                Probe.Complete(Jets, Hits, _classifier, Body);
                Aggregator.Process(Jets, Hits, Body);
                Tracker.BeginTick();
                for (int i = 0; i < Aggregator.GroupCount; i++) Tracker.ApplyGroup(ref Aggregator.Groups[i], Body);
                Tracker.EndTick();
                AfterTick?.Invoke();
                if (fails) SetFault(fault, false);
                SamplesSinceIgnition++;
            }
            Tracker.Advance(FrameS);
            int count = Tracker.BuildOutput(_clusters, _camera.transform.position, _settings, FrameS);
            RenderEnvironment env = RenderEnvironment.FromSun(Vector3.up, Color.white, Vector3.up, 1f, Color.white, Time.time, FrameS);
            _drawnClouds = _core.Prepare(_camera, _clusters, count, _marks, 0, _settings, ref env);
            _core.Record(Drawn, 640, 360, 2, 1);
        }

        private void SetFault(SampleFault fault, bool on)
        {
            switch (fault)
            {
                case SampleFault.EngineOut: foreach (ModuleEngines engine in _engines) engine.flameout = on; break;
                case SampleFault.RaysEmpty: RaycastCommand.ComesBackEmpty = on ? from => true : null; break;
                case SampleFault.OneJetEmpty:
                    Vector3 lost = _engines[LostEngine].thrustTransforms[0].position;
                    RaycastCommand.ComesBackEmpty = on ? from => (from - lost).magnitude < 0.01f : null;
                    break;
                case SampleFault.SceneryGone: _sceneryGone = on; break;
                case SampleFault.VesselPacked: Rocket.packed = on; break;
            }
        }

        // --- Scène : table du pas à 0 m, terrain 4,4 m plus bas autour ---

        private static bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, int mask, out RaycastHit hit)
        {
            hit = default;
            if (_sceneryGone || (mask & SceneryMask) == 0) return false;
            if (HitPlane(origin, direction, 0f, maxDistance, out hit) && Vector3.ProjectOnPlane(hit.point, Vector3.up).magnitude <= DeckRadiusM) return true;
            return HitPlane(origin, direction, -GroundDropM, maxDistance, out hit);
        }

        private static readonly Collider Deck = new Collider { name = "table du banc" };

        private static bool HitPlane(Vector3 origin, Vector3 direction, float level, float maxDistance, out RaycastHit hit)
        {
            hit = default;
            if (direction.y >= -1e-4f || origin.y < level) return false;
            float distance = (level - origin.y) / direction.y;
            if (distance > maxDistance) return false;
            hit.collider = Deck;
            hit.distance = distance;
            hit.point = origin + direction * distance;
            hit.normal = Vector3.up;
            return true;
        }

        private sealed class BenchGround : RenderCore.IGroundSampler
        {
            public void Cast(Vector3[] origins, int count, Vector3 down, float maxDist, float[] outDist)
            {
                for (int i = 0; i < count; i++)
                    outDist[i] = Raycast(origins[i], down, maxDist, SceneryMask, out RaycastHit hit) ? hit.distance : -1f;
            }
        }

        // --- Lecture des résultats ---

        private void ReadLog(string line)
        {
            if (!line.StartsWith("Vapeur du pad : foyer ", StringComparison.Ordinal)) return;
            Events.Add(new PadEvent
            {
                Spot = int.Parse(Between(line, "foyer ", ", événements="), CultureInfo.InvariantCulture),
                Names = Between(line, "événements=", ", t="),
                ThrustMN = float.Parse(Between(line, "poussée=", "MN"), CultureInfo.InvariantCulture),
            });
        }

        private static string Between(string text, string before, string after)
        {
            int start = text.IndexOf(before, StringComparison.Ordinal) + before.Length;
            return text.Substring(start, text.IndexOf(after, start, StringComparison.Ordinal) - start);
        }

        public int Count(string name)
        {
            int n = 0;
            foreach (PadEvent e in Events) if (e.Names.Contains(name)) n++;
            return n;
        }

        /// <summary>Suite des événements, pour les messages d'échec : « 1:PulseStart 1:PulseEnd … ».</summary>
        public string Story()
        {
            var parts = new List<string>();
            foreach (PadEvent e in Events) parts.Add(e.Spot + ":" + e.Names.Replace(", ", "+"));
            return parts.Count == 0 ? "(aucun événement)" : string.Join(" ", parts);
        }

        /// <summary>Foyers dont le moteur brûle.</summary>
        public int BurningSpots
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Tracker.Capacity; i++) if (Tracker[i].InUse && Tracker[i].EnginesActive) n++;
                return n;
            }
        }

        /// <summary>Premier foyer dont le moteur brûle ; null s'il n'y en a pas.</summary>
        public ClusterState BurningSpot
        {
            get
            {
                for (int i = 0; i < Tracker.Capacity; i++) if (Tracker[i].InUse && Tracker[i].EnginesActive) return Tracker[i];
                return null;
            }
        }

        /// <summary>Numéro du premier foyer dont le moteur brûle ; 0 s'il n'y en a pas.</summary>
        public int BurningSpotId => BurningSpot == null ? 0 : BurningSpot.Id;

        /// <summary>Bouffées visibles envoyées au GPU, tous foyers réunis.</summary>
        public int PuffCount
        {
            get
            {
                var puffs = (Vector4[])_bundle.Compute.Buffers["_GEPuffs"].Data;
                int n = 0;
                for (int i = 0; i < puffs.Length; i += 2) if (puffs[i].w > 0f) n++;
                return n;
            }
        }

        /// <summary>Nuages dessinés à la dernière image.</summary>
        public List<ImpingementCluster> DrawnClouds()
        {
            var clouds = new List<ImpingementCluster>();
            for (int i = 0; i < _drawnClouds; i++) clouds.Add(_clusters[i]);
            return clouds;
        }

        /// <summary>Position dans la scène de chaque bouffée envoyée au GPU ; null pour un emplacement vide.</summary>
        public Vector3?[] PuffPositions()
        {
            var puffs = (Vector4[])_bundle.Compute.Buffers["_GEPuffs"].Data;
            var positions = new Vector3?[puffs.Length / 2];
            for (int i = 0; i < positions.Length; i++)
            {
                Vector4 q = puffs[2 * i];
                if (q.w <= 0f) continue;
                int slot = i / PadPuffs.Capacity;
                Vector3 up = _bundle.Compute.Vectors["_GEGridU"][slot], north = _bundle.Compute.Vectors["_GEGridN"][slot];
                positions[i] = (Vector3)_bundle.Compute.Vectors["_GEGridO"][slot] + Vector3.Cross(up, north) * q.x + up * q.y + north * q.z;
            }
            return positions;
        }

        /// <summary>Vitesse de sortie des bouches (m/s) du premier emplacement de rendu ; 0 tant qu'il n'y a pas de foyer.</summary>
        public float ExitSpeed => _bundle.Compute.Vectors.TryGetValue("_GEFlowX", out Vector4[] flow) ? flow[0].y : 0f;

        /// <summary>
        /// Part de la vue de côté couverte par la vapeur autour d'une bouche (de 8 m derrière à 14 m devant, 12 m de haut),
        /// avec la formule de mélange de VolumeField.compute appliquée aux bouffées envoyées au GPU.
        /// </summary>
        public float SteamAtMouth(int mouth)
        {
            var puffs = (Vector4[])_bundle.Compute.Buffers["_GEPuffs"].Data;
            Vector4 o = _bundle.Compute.Vectors["_GEOutlets"][mouth];
            float outward = mouth == 0 ? 1f : -1f, sum = 0f;
            int points = 0;
            for (float along = -8f; along <= 14f; along += 1f)
                for (float height = -4f; height <= 8f; height += 1f)
                {
                    sum += Coverage(puffs, new Vector3(o.x, o.z + height, o.y + outward * along));
                    points++;
                }
            return sum / points;
        }

        private static float Coverage(Vector4[] puffs, Vector3 p)
        {
            float density = 0f;
            for (int i = 0; i < PadPuffs.Capacity; i++)
            {
                Vector4 q = puffs[2 * i], look = puffs[2 * i + 1];
                if (q.w <= 0f) continue;
                Vector3 r = p - (Vector3)q;
                r.y *= r.y < 0f ? 0.5f : 1f / Mathf.Max(look.y, 1f);
                float u = r.magnitude / q.w;
                density = Mathf.Max(density, look.x * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 1f, u))));
            }
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.7f, density)); // GroundVolume.shader, vapeur à 0,9
        }
    }
}
