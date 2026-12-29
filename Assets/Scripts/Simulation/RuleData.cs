using UnityEngine;
using System;
using System.Linq;

namespace Siltline
{
    // Everything the rules read besides their own code. Two players need the same of it, so the network version
    // covers what is listed here (RulesVersion), and nothing else can be loaded.
    static class RuleData
    {
        internal static readonly string[] Texts=Land.All.Select(land=>Vale.SurveyPath(land.Id))
            .SelectMany(map=>new[]{ map,map+"Heights" }).Concat(new[]{ "Field/Architecture","Field/Masonry" }).ToArray();
        internal static readonly string[] Models=VehicleLibrary.Field.Select(vehicle=>vehicle.Model)
            .Concat(((Faction[])Enum.GetValues(typeof(Faction))).Select(Emplacement.Tube)).Append("Command").Distinct().ToArray();

        internal static TextAsset Text(string path) => Resources.Load<TextAsset>(Listed(Texts,path));

        // The rules take places and names from a model's own parts, never its surfaces.
        internal static GameObject Model(string name) => Resources.Load<GameObject>("Field/Models/"+Listed(Models,name));

        // Round away importer noise before a point enters the simulation.
        internal static Vector3 Place(Transform part)
        {
            var at=part.localPosition;
            return new Vector3(Mathf.Round(at.x*10000),Mathf.Round(at.y*10000),Mathf.Round(at.z*10000))*.0001f;
        }

        static string Listed(string[] known,string name) =>
            Array.IndexOf(known,name)>=0 ? name : throw new InvalidOperationException("RuleData doesn't list "+name);
    }
}
