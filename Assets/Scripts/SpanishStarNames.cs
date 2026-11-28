using System.Collections.Generic;

/// <summary>
/// The Spanish names of the bright stars whose catalogue (IAU) name differs in Spanish, so the
/// star card, the mission guide and the mission texts call a star the same thing: «Busca a Sirio»
/// and a card that says «Sirio», not «Sirius». Names that Spanish keeps as they are (Betelgeuse,
/// Rigel, Vega, Polaris…) are not listed.
/// </summary>
public static class SpanishStarNames
{
    private static readonly Dictionary<string, string> Names = new Dictionary<string, string>
    {
        { "Sirius", "Sirio" },
        { "Canopus", "Canopo" },
        { "Arcturus", "Arturo" },
        { "Procyon", "Proción" },
        { "Aldebaran", "Aldebarán" },
        { "Pollux", "Pólux" },
        { "Castor", "Cástor" },
        { "Spica", "Espiga" },
        { "Regulus", "Régulo" },
        { "Alcyone", "Alcíone" },
        { "Taygeta", "Taígeta" },
        { "Merope", "Mérope" },
        { "Phecda", "Fecda" },
        { "Alphard", "Alfard" },
    };

    /// <summary>The Spanish name of <paramref name="name"/>, or the name itself.</summary>
    public static string Translate(string name)
    {
        return name != null && Names.TryGetValue(name, out string spanish) ? spanish : name;
    }
}
