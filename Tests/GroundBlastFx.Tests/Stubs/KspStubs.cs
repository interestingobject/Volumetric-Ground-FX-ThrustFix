// Doubles des seules API KSP et des seuls services du mod dont le banc « pas de tir » a besoin.
// Monde plat : x = est, y = altitude au-dessus de la table du pas, z = nord ; la mer est 72 m plus bas (comme au KSC).
// Ce fichier ne fait jamais partie du mod livré.
using System;
using System.Collections.Generic;
using GroundBlastFx.Config;
using GroundBlastFx.Contracts;
using GroundBlastFx.Model;
using GroundBlastFx.Surface;
using UnityEngine;

public struct Vector3d
{
    public double x, y, z;
    public double sqrMagnitude => x * x + y * y + z * z;
    public Vector3d normalized => ((Vector3)this).normalized;
    public Vector3d(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
    public static implicit operator Vector3d(Vector3 v) => new Vector3d(v.x, v.y, v.z);
    public static implicit operator Vector3(Vector3d v) => new Vector3((float)v.x, (float)v.y, (float)v.z);
}

public sealed class CelestialBody
{
    public const double PadAltitudeM = 72.0;

    public string bodyName = "Kerbin";
    public bool atmosphere = true, ocean = true;
    public double Radius = 600000.0;
    public double gravParameter = 9.81 * 600000.0 * 600000.0;
    public Vector3d position = new Vector3d(0.0, -600000.0 - PadAltitudeM, 0.0);

    // Latitude et longitude en mètres : le monde du banc est plat, seules les différences comptent.
    public void GetLatLonAlt(Vector3 world, out double lat, out double lon, out double alt)
    {
        lat = world.z * 1e-5; lon = world.x * 1e-5; alt = world.y + PadAltitudeM;
    }
    public double GetPressure(double altitude) => 101.325 * Math.Exp(-altitude / 5600.0);
    public double GetTemperature(double altitude) => 290.0;
    public double GetDensity(double pressureKpa, double temperature) => pressureKpa * 1000.0 / (287.0 * temperature);
}

public sealed class Vessel
{
    public enum Situations { PRELAUNCH, LANDED, FLYING }
    public string vesselName = "Fusée du banc", landedAt = "LaunchPad";
    public bool loaded = true, packed, Landed, Splashed;
    public Situations situation = Situations.PRELAUNCH;
    public double altitude = CelestialBody.PadAltitudeM, staticPressurekPa = 100.0;
    public readonly List<Part> parts = new List<Part>();
    public Part rootPart;
    public Transform transform = new Transform();
}

public sealed class AvailablePart { public string name; }

public sealed class Part : Component
{
    public AvailablePart partInfo;
    public Vessel vessel;
    public readonly List<PartModule> Modules = new List<PartModule>();
    public List<T> FindModelComponents<T>() => new List<T>();
}

public class PartModule : Component { }
public sealed class Propellant { public string name; }
public sealed class FloatCurve { public float Evaluate(float x) => 280f; }

public sealed class ModuleEngines : PartModule
{
    public bool isEnabled = true, EngineIgnited, flameout;
    public float finalThrust, currentThrottle = 1f, realIsp = 280f;
    public FloatCurve atmosphereCurve = new FloatCurve();
    public List<Transform> thrustTransforms = new List<Transform>();
    public List<float> thrustTransformMultipliers;
    public List<Propellant> propellants = new List<Propellant>();
}

public static class PhysicsGlobals { public const double KpaToAtmospheres = 1.0 / 101.325; }
public static class Planetarium { public static double GetUniversalTime() => Time.time; }

// La persistance des traces n'est pas utilisée par le banc.
public sealed class ConfigNode
{
    public void RemoveNodes(string name) => throw new NotSupportedException();
    public void RemoveValues(string name) => throw new NotSupportedException();
    public ConfigNode AddNode(string name) => throw new NotSupportedException();
    public void AddValue(string name, object value) => throw new NotSupportedException();
    public ConfigNode[] GetNodes(string name) => throw new NotSupportedException();
    public string GetValue(string name) => throw new NotSupportedException();
}
public static class ScienceUtil { public static string GetExperimentBiome(CelestialBody body, double lat, double lon) => "KSC"; }

public static class FlightGlobals
{
    public static readonly List<Vessel> VesselsLoaded = new List<Vessel>();
    public static double getAltitudeAtPos(Vector3d point, CelestialBody body) => point.y + CelestialBody.PadAltitudeM;
    public static Part GetPartUpwardsCached(GameObject go) => null;
}

namespace GroundBlastFx.Config
{
    public static class GeSettings
    {
        public static readonly RendererSettings Renderer = new RendererSettings();
        public static bool PersistentMarks => false;
    }

    public sealed class SurfaceParams
    {
        public float Erodibility = 0.5f, ThresholdVelocityMs = 60f, SteamFraction = 0.1f;
        public bool HasColors;
        public Color DustA, DustB;
    }

    public sealed class BiomeParams
    {
        public bool HasA, HasB;
        public Color DustA, DustB;
        public float Erodibility = -1f, ThresholdVelocityMs = -1f, SteamFraction = -1f;
    }

    public sealed class BodyParams
    {
        public Color DustA, DustB;
        public float ErodibilityScale = 1f, ThresholdScale = 1f;
        public readonly Dictionary<string, BiomeParams> Biomes = new Dictionary<string, BiomeParams>();
    }

    public sealed class PropellantLight
    {
        public string Match = "";
        public Color Color = new Color(1f, 0.7f, 0.4f, 1f);
        public float Intensity = 0.8f, SteamBonus, Soot = 0.6f;
    }

    public sealed class LaunchSiteParams { public bool Deluge = true; }

    /// <summary>Valeurs livrées de Configs/Physics.cfg et Configs/Surfaces.cfg.</summary>
    public static class GeConfig
    {
        public static readonly PhysicsParams Physics = new PhysicsParams();
        public static readonly List<PropellantLight> Propellants = new List<PropellantLight>();
        public static readonly PropellantLight DefaultPropellant = new PropellantLight();
        public static readonly Dictionary<string, float> EngineExitDiameter = new Dictionary<string, float> { { "moteur", 0.86f } };
        public static readonly List<string> PadPatterns = new List<string> { "launchpad" };
        private static readonly BodyParams Kerbin = new BodyParams();
        private static readonly SurfaceParams Pad = new SurfaceParams { Erodibility = 0.15f, ThresholdVelocityMs = 120f, SteamFraction = 0.9f, HasColors = true };
        private static readonly SurfaceParams Other = new SurfaceParams();

        public static SurfaceParams Surface(SurfaceKind kind) => kind == SurfaceKind.LaunchPad ? Pad : Other;
        public static BodyParams Body(string name) => Kerbin;
        public static LaunchSiteParams FindLaunchSite(string text) => null;
        public static float TrenchHeading(string siteKey, LaunchSiteParams site) => -1f;
    }
}

namespace GroundBlastFx.Core
{
    public static class GeLog
    {
        public static readonly List<string> Lines = new List<string>();
        public static void Info(string message) { Lines.Add(message); }
        public static void Warn(string message) { Lines.Add(message); }
        public static void FileOnly(string message) { }
    }

    public static class WindField { public static Vector3 At(CelestialBody body, Vector3 point) => Vector3.zero; }

    internal static class NozzleGeometry { public static float EstimateDiameter(List<Renderer> renderers, Transform axis) => 1.25f; }

    public static class SurfaceFrame
    {
        public static Vector3d ToBody(CelestialBody body, Vector3 worldDir) => worldDir;
        public static Vector3 FromBody(CelestialBody body, Vector3d bodyDir) => bodyDir;
        public static Vector3 WorldPosition(CelestialBody body, double lat, double lon, double alt)
        {
            return new Vector3((float)(lon * 1e5), (float)(alt - CelestialBody.PadAltitudeM), (float)(lat * 1e5));
        }
        public static void Basis(CelestialBody body, Vector3 point, out Vector3 up, out Vector3 north, out Vector3 east)
        {
            up = Vector3.up; north = Vector3.forward; east = Vector3.right;
        }
        public static Vector3 HeadingDirection(CelestialBody body, Vector3 point, float headingDeg) => Vector3.forward;
    }
}

namespace GroundBlastFx.Surface
{
    public sealed class LaunchPadRegistry
    {
        public sealed class Pad
        {
            public UnityEngine.Object Fx = new UnityEngine.Object();
            public Collider Deck = new Collider();
            public float RadiusM = 30f;
            public readonly Transform[] Outlets = new Transform[2];
            public int OutletCount;
            public readonly float[] GroundDropM = new float[2];
            public readonly float[] GroundEdgeM = new float[2];
            public readonly Vector3[] OutletDir = new Vector3[2];
        }

        public Pad Only;
        public int Count => Only != null ? 1 : 0;

        public Pad Nearest(Vector3 point, float range, out float distance)
        {
            distance = Only != null ? Vector3.ProjectOnPlane(point, Vector3.up).magnitude : float.MaxValue;
            return distance <= range ? Only : null;
        }

        public bool IsOnPad(Vector3 point, out bool known)
        {
            known = Nearest(point, 2000f, out float d) != null;
            return known && d <= Only.RadiusM;
        }

        public bool IsAbovePad(Vector3 point, float maxHeightM) => false;
    }

    public sealed class SurfaceClassifier
    {
        public readonly LaunchPadRegistry Pads = new LaunchPadRegistry();
        public SurfaceKind ClassifyScenery(Collider c, out string siteKey) { siteKey = "LaunchPad"; return SurfaceKind.LaunchPad; }
    }
}
