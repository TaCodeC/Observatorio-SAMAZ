using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The observatory's missions as written in Resources/Missions/MisionesObservatorio_es.json:
/// chapters of missions played in order. Each mission is one of the activities of the app, so the
/// route teaches them one by one: finding, zooming, reading and listening, tracing and the
/// Mexica and Maya skies.
/// </summary>
[Serializable]
public sealed class MissionCatalog
{
    public int schemaVersion;
    public string language;
    public string finalMessage;
    public MissionChapter[] chapters;

    public IReadOnlyList<MissionChapter> Chapters => chapters ?? Array.Empty<MissionChapter>();
}

[Serializable]
public sealed class MissionChapter
{
    public string id;
    public string title;
    public MissionEntry[] missions;

    public IReadOnlyList<MissionEntry> Missions => missions ?? Array.Empty<MissionEntry>();
}

[Serializable]
public sealed class MissionEntry
{
    public string id;
    /// <summary>star, constellation, figure, trace, zoom, learn or culture.</summary>
    public string kind;
    public string title;
    public string instruction;
    public string success;
    /// <summary>HIP number for star and zoom missions; 0 means any star.</summary>
    public int hip;
    /// <summary>IAU code, a cultural figure (Mex-…, Maya-…), an info entry, or * for any.</summary>
    public string code;
    /// <summary>Panel tab a learn mission asks for (que-es, mexica, maya, mexico-hoy).</summary>
    public string tab;
    /// <summary>moderna, mexica or maya, for culture missions.</summary>
    public string culture;
}

public static class MissionCatalogLoader
{
    public const string ResourcePath = "Missions/MisionesObservatorio_es";

    /// <summary>Narration clip spoken when a mission starts (its title and instruction).</summary>
    public static string StartClipId(string missionId)
    {
        return $"mision_{missionId}";
    }

    /// <summary>Narration clip spoken when a mission is accomplished.</summary>
    public static string SuccessClipId(string missionId)
    {
        return $"mision_{missionId}_logro";
    }

    public const string FinalClipId = "misiones_completas";

    public static bool TryLoad(out MissionCatalog catalog, out string error)
    {
        catalog = null;
        TextAsset asset = Resources.Load<TextAsset>(ResourcePath);
        if (asset == null)
        {
            error = $"No se encontró Resources/{ResourcePath}.json.";
            return false;
        }

        try
        {
            catalog = JsonUtility.FromJson<MissionCatalog>(asset.text);
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }

        if (catalog == null || catalog.Chapters.Count == 0)
        {
            error = "El catálogo de misiones está vacío.";
            catalog = null;
            return false;
        }

        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (MissionChapter chapter in catalog.Chapters)
        {
            foreach (MissionEntry mission in chapter.Missions)
            {
                if (string.IsNullOrWhiteSpace(mission.id) || !ids.Add(mission.id))
                {
                    error = $"Misión sin identificador o repetida: '{mission.id}'.";
                    catalog = null;
                    return false;
                }

                if (!TryParseKind(mission.kind, out _))
                {
                    error = $"La misión '{mission.id}' tiene un tipo desconocido: '{mission.kind}'.";
                    catalog = null;
                    return false;
                }
            }
        }

        error = null;
        return true;
    }

    public static bool TryParseKind(string kind, out CelestialMissionTargetKind targetKind)
    {
        switch ((kind ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "star":
                targetKind = CelestialMissionTargetKind.Star;
                return true;
            case "constellation":
                targetKind = CelestialMissionTargetKind.Constellation;
                return true;
            case "figure":
                targetKind = CelestialMissionTargetKind.Figure;
                return true;
            case "trace":
                targetKind = CelestialMissionTargetKind.Trace;
                return true;
            case "zoom":
                targetKind = CelestialMissionTargetKind.Zoom;
                return true;
            case "learn":
                targetKind = CelestialMissionTargetKind.Learn;
                return true;
            case "culture":
                targetKind = CelestialMissionTargetKind.Culture;
                return true;
            default:
                targetKind = CelestialMissionTargetKind.Star;
                return false;
        }
    }

    public static bool TryParseCulture(string culture, out SkyCulture skyCulture)
    {
        switch ((culture ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "mexica":
                skyCulture = SkyCulture.Mexica;
                return true;
            case "maya":
                skyCulture = SkyCulture.Maya;
                return true;
            case "moderna":
            case "moderno":
                skyCulture = SkyCulture.Moderna;
                return true;
            default:
                skyCulture = SkyCulture.Moderna;
                return false;
        }
    }
}
