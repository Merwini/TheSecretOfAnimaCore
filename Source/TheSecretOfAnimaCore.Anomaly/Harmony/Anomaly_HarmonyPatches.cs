using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace tsoa.core;

[StaticConstructorOnStartup]
public class Anomaly_HarmonyPatches
{
    static Anomaly_HarmonyPatches()
    {
        Harmony harmonyAnomaly = new Harmony("tsoa.core.anomaly");

        harmonyAnomaly.PatchAll(Assembly.GetExecutingAssembly());;
    }
}