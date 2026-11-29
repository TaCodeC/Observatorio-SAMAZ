using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Samaz.Observatory.Astronomy.Tests
{
    /// <summary>
    /// Contract tests for the children's constellation texts, the Mexica and Maya figures and the
    /// Milky Way background. The JSON files are read with local mirrors of their schema; scene
    /// components are checked by name because the game scripts live in Assembly-CSharp.
    /// </summary>
    public sealed class SkyCultureContentTests
    {
        private const string InfoResource = "Constellations/ConstellationInfo_es";
        private const string ModernLinesResource = "Constellations/ModernConstellationLines";
        private static readonly string[] CultureLineResources =
        {
            "Constellations/Cultures/MexicaConstellationLines",
            "Constellations/Cultures/MayaConstellationLines"
        };

        private static readonly string[] Tabs = { "que-es", "griega", "mexica", "maya", "mexico-hoy" };
        private static readonly string[] Certainties = { "establecida", "probable", "debatida" };

        [Serializable]
        public sealed class InfoDocument
        {
            public int schemaVersion;
            public InfoEntry[] entries;
        }

        [Serializable]
        public sealed class InfoEntry
        {
            public string id;
            public string kind;
            public string iauCode;
            public string hostCode;
            public string culture;
            public string name;
            public string meaning;
            public InfoSection[] sections;
        }

        [Serializable]
        public sealed class InfoSection
        {
            public string tab;
            public bool hasData;
            public string title;
            public string text;
            public string certainty;
            public string[] sources;
        }

        [Serializable]
        public sealed class LineDocument
        {
            public int schemaVersion;
            public LineFigure[] figures;
        }

        [Serializable]
        public sealed class LineFigure
        {
            public string code;
            public string displayName;
            public LinePath[] polylines;
            public LineRing[] rings;
        }

        [Serializable]
        public sealed class LineRing
        {
            public int[] hipIds;
            public float radiusDegrees;
        }

        [Serializable]
        public sealed class LinePath
        {
            public int[] hipIds;
        }

        [Test]
        public void EveryModernConstellationHasASpanishNameAndMeaning()
        {
            Dictionary<string, InfoEntry> entries = LoadInfo().entries.ToDictionary(entry => entry.id);
            foreach (LineFigure figure in LoadLines(ModernLinesResource).figures)
            {
                Assert.That(entries.TryGetValue(figure.code, out InfoEntry entry), Is.True, $"Falta el texto de {figure.code}.");
                Assert.That(entry.kind, Is.EqualTo("constellation"));
                Assert.That(entry.iauCode, Is.EqualTo(figure.code));
                Assert.That(entry.name, Is.Not.Null.And.Not.Empty, $"{figure.code} necesita nombre en español.");
                Assert.That(entry.meaning, Is.Not.Null.And.Not.Empty, $"{figure.code} necesita su significado.");
            }
        }

        [Test]
        public void CulturalSectionsDeclareCertaintyAndSources()
        {
            foreach (InfoEntry entry in LoadInfo().entries)
            {
                HashSet<string> seenTabs = new HashSet<string>();
                foreach (InfoSection section in entry.sections ?? Array.Empty<InfoSection>())
                {
                    Assert.That(Tabs, Does.Contain(section.tab), $"Pestaña desconocida en {entry.id}: {section.tab}.");
                    Assert.That(seenTabs.Add(section.tab), Is.True, $"{entry.id} repite la pestaña {section.tab}.");
                    if (!string.IsNullOrEmpty(section.certainty))
                    {
                        Assert.That(Certainties, Does.Contain(section.certainty), $"Certeza desconocida en {entry.id}/{section.tab}.");
                    }

                    if (section.hasData && (section.tab == "mexica" || section.tab == "maya"))
                    {
                        Assert.That(section.certainty, Is.Not.Null.And.Not.Empty, $"{entry.id}/{section.tab} debe decir qué tan seguro es.");
                        Assert.That(section.sources, Is.Not.Null.And.Not.Empty, $"{entry.id}/{section.tab} debe citar sus fuentes.");
                    }

                    // The Greek stories and today's Mexican astronomy are told from cited sources too.
                    if (section.hasData && (section.tab == "griega" || section.tab == "mexico-hoy"))
                    {
                        Assert.That(section.sources, Is.Not.Null.And.Not.Empty, $"{entry.id}/{section.tab} debe citar sus fuentes.");
                        Assert.That(section.text.Length, Is.InRange(80, 560), $"{entry.id}/{section.tab}: texto corto para la tarjeta.");
                    }
                }
            }
        }

        [Test]
        public void TheActsConstellationsTellTheirGreekStory()
        {
            Dictionary<string, InfoEntry> entries = LoadInfo().entries.ToDictionary(entry => entry.id);
            string[] greek = { "Ori", "CMa", "CMi", "Lep", "Tau", "Gem", "Aur", "Cas", "Cep", "And", "Per", "Peg", "Cet", "Lyr", "Cyg", "Aql", "Her", "Sco", "UMa", "UMi", "Dra", "Boo", "Leo", "CrB" };
            foreach (string code in greek)
            {
                Assert.That(entries[code].sections.Any(section => section.tab == "griega" && section.hasData), Is.True, $"{code} necesita su historia griega.");
            }
        }

        [Test]
        public void EveryCulturalFigureHasItsTextAndLiesOnRealStarsOfItsHost()
        {
            Dictionary<string, InfoEntry> entries = LoadInfo().entries.ToDictionary(entry => entry.id);
            HashSet<string> modernCodes = new HashSet<string>(LoadLines(ModernLinesResource).figures.Select(figure => figure.code));
            Dictionary<int, string> hostByHip = new Dictionary<int, string>();

            foreach (string resource in CultureLineResources)
            {
                LineDocument lines = LoadLines(resource);
                Assert.That(lines.schemaVersion, Is.EqualTo(1));
                Assert.That(lines.figures, Is.Not.Empty);
                foreach (LineFigure figure in lines.figures)
                {
                    Assert.That(entries.TryGetValue(figure.code, out InfoEntry entry), Is.True, $"Falta el texto de la figura {figure.code}.");
                    Assert.That(entry.kind, Is.EqualTo("culturalFigure"));
                    Assert.That(modernCodes, Does.Contain(entry.hostCode), $"{figure.code} debe apuntar a una constelación de la UAI.");
                    Assert.That(entries[entry.hostCode].sections.Any(section => section.tab == entry.culture && section.hasData),
                        Is.True, $"{entry.hostCode} debe tener la pestaña {entry.culture} que abre {figure.code}.");

                    LinePath[] paths = figure.polylines ?? Array.Empty<LinePath>();
                    LineRing[] rings = figure.rings ?? Array.Empty<LineRing>();
                    Assert.That(paths.Length + rings.Length, Is.GreaterThan(0), $"{figure.code} no dibuja nada.");
                    foreach (LinePath path in paths)
                    {
                        Assert.That(path.hipIds.Length, Is.GreaterThanOrEqualTo(2), $"Polilínea inválida en {figure.code}.");
                        foreach (int hip in path.hipIds)
                        {
                            hostByHip[hip] = entry.hostCode;
                        }
                    }

                    foreach (LineRing ring in rings)
                    {
                        Assert.That(ring.hipIds, Is.Not.Empty, $"Anillo sin estrellas en {figure.code}.");
                        Assert.That(ring.radiusDegrees, Is.InRange(0.1f, 10f), $"Radio fuera de rango en {figure.code}.");
                        foreach (int hip in ring.hipIds)
                        {
                            hostByHip[hip] = entry.hostCode;
                        }
                    }
                }
            }

            AssertStarsBelongToHosts(hostByHip);
        }

        [Test]
        public void NarrationClipNamesAreFileSafe()
        {
            Regex safe = new Regex("^[A-Za-z0-9-]+$");
            foreach (InfoEntry entry in LoadInfo().entries)
            {
                Assert.That(safe.IsMatch(entry.id), Is.True, $"El id {entry.id} no sirve como nombre de archivo de narración.");
            }
        }

        [Test]
        public void MilkyWayMapImportsAsLinearDataThatWrapsInRightAscension()
        {
            const string path = "Assets/Resources/Sky/MilkyWayGaiaDR2.png";
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            Assert.That(importer, Is.Not.Null, "Falta el mapa de la Vía Láctea.");
            Assert.That(importer.sRGBTexture, Is.False, "El mapa guarda datos codificados, no color sRGB.");
            Assert.That(importer.wrapModeU, Is.EqualTo(TextureWrapMode.Repeat));
            Assert.That(importer.wrapModeV, Is.EqualTo(TextureWrapMode.Clamp));
            Assert.That(importer.maxTextureSize, Is.GreaterThanOrEqualTo(4096));

            Texture2D texture = Resources.Load<Texture2D>("Sky/MilkyWayGaiaDR2");
            Assert.That(texture, Is.Not.Null);
            Assert.That(texture.width, Is.EqualTo(2 * texture.height), "Un mapa de cielo completo es 2:1.");

            Shader background = Resources.Load<Shader>("Shaders/SkyBackgroundURP");
            Shader stars = Resources.Load<Shader>("Shaders/StarBillboardURP");
            Assert.That(background, Is.Not.Null);
            Assert.That(background.isSupported, Is.True);
            Assert.That(stars, Is.Not.Null);
            Assert.That(stars.isSupported, Is.True);
        }

        [Test]
        public void TestSceneWiresTheSkyCulturesAndTheConstellationPanel()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/test.unity");

            GameObject vault = GameObject.Find("Celestial Vault Prototype");
            Assert.That(vault, Is.Not.Null);
            AssertHasComponent(vault, "SkyBackgroundRenderer");
            AssertHasComponent(vault, "SkyCultureController");

            Camera camera = Camera.main;
            Assert.That(camera, Is.Not.Null, "TEST debe tener una cámara principal.");
            AssertHasComponent(camera.gameObject, "ConstellationInfoPanel");
            AssertHasComponent(camera.gameObject, "ConstellationNarrator");
        }

        private static void AssertHasComponent(GameObject gameObject, string typeName)
        {
            Type type = Type.GetType($"{typeName}, Assembly-CSharp");
            Assert.That(type, Is.Not.Null, $"Debe existir {typeName} en Assembly-CSharp.");
            Assert.That(gameObject.GetComponent(type), Is.Not.Null, $"{gameObject.name} debe tener {typeName}.");
        }

        private static void AssertStarsBelongToHosts(Dictionary<int, string> hostByHip)
        {
            Type rendererType = Type.GetType("StellarVaultRenderer, Assembly-CSharp");
            Assert.That(rendererType, Is.Not.Null);
            GameObject gameObject = new GameObject("Sky Culture HYG Test");
            try
            {
                Component renderer = gameObject.AddComponent(rendererType);
                MethodInfo resolver = rendererType.GetMethod("TryGetStarByHipId", BindingFlags.Public | BindingFlags.Instance);
                Assert.That(resolver, Is.Not.Null);
                foreach (KeyValuePair<int, string> pair in hostByHip)
                {
                    object[] arguments = { pair.Key, null };
                    Assert.That((bool)resolver.Invoke(renderer, arguments), Is.True, $"El HIP {pair.Key} debe existir en HYG.");
                    object star = arguments[1];
                    string constellation = (string)star.GetType().GetField("Constellation").GetValue(star);
                    Assert.That(constellation?.Trim(), Is.EqualTo(pair.Value).IgnoreCase,
                        $"El HIP {pair.Key} debe estar en {pair.Value}, la constelación que muestra el panel.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        private static InfoDocument LoadInfo()
        {
            InfoDocument document = JsonUtility.FromJson<InfoDocument>(LoadText(InfoResource));
            Assert.That(document.schemaVersion, Is.EqualTo(1));
            Assert.That(document.entries, Is.Not.Empty);
            return document;
        }

        private static LineDocument LoadLines(string resource)
        {
            return JsonUtility.FromJson<LineDocument>(LoadText(resource));
        }

        private static string LoadText(string resource)
        {
            TextAsset asset = Resources.Load<TextAsset>(resource);
            Assert.That(asset, Is.Not.Null, $"Falta Resources/{resource}.json.");
            return asset.text;
        }
    }
}
