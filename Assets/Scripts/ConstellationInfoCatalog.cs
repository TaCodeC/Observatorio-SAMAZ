using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tabs of the constellation panel, in display order. The ids are the <c>tab</c> values of
/// <c>Resources/Constellations/ConstellationInfo_es.json</c>.
/// </summary>
public static class ConstellationInfoTabs
{
    public const string WhatIs = "que-es";
    /// <summary>The Greek story of the figure, as the old Greek and Roman books tell it.</summary>
    public const string Greek = "griega";
    public const string Mexica = "mexica";
    public const string Maya = "maya";
    public const string MexicoToday = "mexico-hoy";

    public static readonly string[] Ordered = { WhatIs, Greek, Mexica, Maya, MexicoToday };

    public static string DisplayName(string tab)
    {
        switch (tab)
        {
            case Greek:
                return "Griegos";
            case Mexica:
                return "Mexicas";
            case Maya:
                return "Mayas";
            case MexicoToday:
                return "México hoy";
            default:
                return "Qué es";
        }
    }
}

/// <summary>
/// Kid-level texts for the 88 IAU constellations, the Mesoamerican figures, the Milky Way and
/// the Sun. Sections with <c>hasData = false</c> or empty text are hidden, so drafts can stay
/// in the file until a specialist approves them.
/// </summary>
[Serializable]
public sealed class ConstellationInfoCatalog
{
    public int schemaVersion;
    public string language;
    public string reviewStatus;
    public ConstellationInfoEntry[] entries;

    private Dictionary<string, ConstellationInfoEntry> entriesById;

    public IReadOnlyList<ConstellationInfoEntry> Entries => entries ?? Array.Empty<ConstellationInfoEntry>();

    public bool TryGetEntry(string id, out ConstellationInfoEntry entry)
    {
        entry = null;
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        EnsureIndex();
        return entriesById.TryGetValue(id.Trim(), out entry);
    }

    /// <summary>The Spanish name for an IAU code or figure id; the id itself when unknown.</summary>
    public string DisplayNameFor(string id)
    {
        return TryGetEntry(id, out ConstellationInfoEntry entry) && !string.IsNullOrWhiteSpace(entry.name)
            ? entry.name
            : id;
    }

    internal void Validate()
    {
        if (schemaVersion != 1)
        {
            throw new InvalidOperationException($"Versión no compatible de los textos de constelaciones: {schemaVersion}.");
        }

        if (entries == null || entries.Length == 0)
        {
            throw new InvalidOperationException("Los textos de constelaciones no contienen entradas.");
        }

        EnsureIndex();
        foreach (ConstellationInfoEntry entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry.name))
            {
                throw new InvalidOperationException($"La entrada {entry.id} no tiene nombre.");
            }

            if (entry.IsCulturalFigure && !TryGetEntry(entry.hostCode, out _))
            {
                throw new InvalidOperationException($"La figura {entry.id} apunta a una constelación inexistente: {entry.hostCode}.");
            }
        }
    }

    private void EnsureIndex()
    {
        if (entriesById != null)
        {
            return;
        }

        entriesById = new Dictionary<string, ConstellationInfoEntry>(StringComparer.OrdinalIgnoreCase);
        if (entries == null)
        {
            return;
        }

        foreach (ConstellationInfoEntry entry in entries)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.id))
            {
                throw new InvalidOperationException("Hay una entrada de constelación sin id.");
            }

            if (entriesById.ContainsKey(entry.id))
            {
                throw new InvalidOperationException($"Los textos repiten el id {entry.id}.");
            }

            entriesById.Add(entry.id, entry);
        }
    }
}

[Serializable]
public sealed class ConstellationInfoEntry
{
    public string id;
    /// <summary>constellation, culturalFigure, milkyWay or sun.</summary>
    public string kind;
    public string iauCode;
    /// <summary>For a cultural figure: the IAU constellation whose tabs it shows.</summary>
    public string hostCode;
    public string culture;
    public string name;
    public string subtitle;
    public string meaning;
    public ConstellationInfoSection[] sections;

    public bool IsConstellation => kind == "constellation";
    public bool IsCulturalFigure => kind == "culturalFigure";

    public bool TryGetSection(string tab, out ConstellationInfoSection section)
    {
        section = null;
        if (sections == null)
        {
            return false;
        }

        foreach (ConstellationInfoSection candidate in sections)
        {
            if (candidate != null && candidate.HasContent && string.Equals(candidate.tab, tab, StringComparison.OrdinalIgnoreCase))
            {
                section = candidate;
                return true;
            }
        }

        return false;
    }
}

[Serializable]
public sealed class ConstellationInfoSection
{
    public string tab;
    public bool hasData;
    public string title;
    public string text;
    /// <summary>establecida, probable or debatida; empty for plain astronomy.</summary>
    public string certainty;
    public string[] sources;

    public bool HasContent => hasData && !string.IsNullOrWhiteSpace(text);

    public string CertaintyDisplayText
    {
        get
        {
            switch (certainty)
            {
                case "establecida":
                    return "Lo registran las fuentes históricas.";
                case "probable":
                    return "Interpretación probable de los especialistas.";
                case "debatida":
                    return "Los especialistas todavía lo discuten.";
                default:
                    return string.Empty;
            }
        }
    }
}

public static class ConstellationInfoCatalogLoader
{
    public const string ResourcePath = "Constellations/ConstellationInfo_es";

    private static ConstellationInfoCatalog cachedCatalog;

    /// <summary>Clip name under Resources/Narration for a tab of an entry.</summary>
    public static string NarrationId(string entryId, string tab)
    {
        return $"{entryId}_{tab}";
    }

    public static ConstellationInfoCatalog Load()
    {
        if (cachedCatalog != null)
        {
            return cachedCatalog;
        }

        TextAsset asset = Resources.Load<TextAsset>(ResourcePath);
        if (asset == null)
        {
            throw new InvalidOperationException($"No se encontró Resources/{ResourcePath}.json con los textos de constelaciones.");
        }

        ConstellationInfoCatalog loaded = JsonUtility.FromJson<ConstellationInfoCatalog>(asset.text);
        if (loaded == null)
        {
            throw new InvalidOperationException("No se pudieron leer los textos de constelaciones.");
        }

        loaded.Validate();
        cachedCatalog = loaded;
        return cachedCatalog;
    }

    public static bool TryLoad(out ConstellationInfoCatalog catalog, out string error)
    {
        try
        {
            catalog = Load();
            error = null;
            return true;
        }
        catch (Exception exception)
        {
            catalog = null;
            error = exception.Message;
            return false;
        }
    }
}
