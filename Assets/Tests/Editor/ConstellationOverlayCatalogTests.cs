using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Samaz.Observatory.Astronomy.Tests
{
    /// <summary>
    /// Contract tests for the offline Stellarium Modern stick-figure catalogue. They intentionally
    /// use reflection because the main game scripts live in Assembly-CSharp while these editor
    /// tests are in the astronomy assembly definition.
    /// </summary>
    public sealed class ConstellationOverlayCatalogTests
    {
        private const int ExpectedFigureCount = 88;
        private const int ExpectedPolylineCount = 219;
        private const int ExpectedSegmentCount = 695;
        private const int ExpectedUniqueHipCount = 710;
        // Puppis, Vela and Serpens have no illustration of their own (drawn inside Car and Oph).
        private const int ExpectedArtFigureCount = 85;
        private const int ExpectedUniqueAnchorHipCount = 255;
        private const int ExpectedArtGridResolution = 8;
        private const float MaximumAnchorErrorDegrees = 0.01f;
        private const float MaximumProjectionUvError = 0.001f;
        private const int ClearanceTestTextureSize = 256;
        private const float ClearanceTestRadiusDegrees = 0.8f;

        [Test]
        public void RuntimeCatalogMatchesPinnedModernDataAndEveryHipResolvesInHyg()
        {
            object catalog = LoadRuntimeCatalog();

            Assert.That(GetRequiredIntMember(catalog, "FigureCount"), Is.EqualTo(ExpectedFigureCount));
            Assert.That(GetRequiredIntMember(catalog, "PolylineCount"), Is.EqualTo(ExpectedPolylineCount));
            Assert.That(GetRequiredIntMember(catalog, "SegmentCount"), Is.EqualTo(ExpectedSegmentCount));

            List<object> figures = ToObjectList(GetRequiredMember(catalog, "Figures"), "Figures");
            Assert.That(figures.Count, Is.EqualTo(ExpectedFigureCount));

            int polylineCount = 0;
            int segmentCount = 0;
            HashSet<int> uniqueHipIds = new HashSet<int>();

            for (int figureIndex = 0; figureIndex < figures.Count; figureIndex++)
            {
                object figure = figures[figureIndex];
                string code = GetRequiredMember(figure, "Code") as string;
                Assert.That(code, Is.Not.Null.And.Not.Empty, $"La figura {figureIndex} debe tener un código IAU.");

                string displayName = GetRequiredMember(figure, "DisplayName") as string;
                Assert.That(displayName, Is.Not.Null.And.Not.Empty, $"La figura {code} debe tener nombre visible.");

                List<object> polylines = ToObjectList(
                    GetRequiredMember(figure, "Polylines"),
                    $"Polylines de {code}"
                );
                Assert.That(polylines.Count, Is.GreaterThan(0), $"La figura {code} debe tener al menos una polilínea.");

                for (int polylineIndex = 0; polylineIndex < polylines.Count; polylineIndex++)
                {
                    List<int> hipIds = ToIntList(
                        GetRequiredMember(polylines[polylineIndex], "HipIds"),
                        $"HipIds de {code}, polilínea {polylineIndex}"
                    );

                    Assert.That(
                        hipIds.Count,
                        Is.GreaterThanOrEqualTo(2),
                        $"La polilínea {polylineIndex} de {code} requiere al menos dos HIP."
                    );

                    polylineCount++;
                    segmentCount += hipIds.Count - 1;

                    for (int hipIndex = 0; hipIndex < hipIds.Count; hipIndex++)
                    {
                        int hipId = hipIds[hipIndex];
                        Assert.That(hipId, Is.GreaterThan(0), $"HIP inválido en {code}, polilínea {polylineIndex}.");
                        uniqueHipIds.Add(hipId);
                    }
                }
            }

            Assert.That(polylineCount, Is.EqualTo(ExpectedPolylineCount));
            Assert.That(segmentCount, Is.EqualTo(ExpectedSegmentCount));
            Assert.That(uniqueHipIds.Count, Is.EqualTo(ExpectedUniqueHipCount));

            AssertAllHipIdsResolveInHyg(uniqueHipIds);
        }

        [Test]
        public void TestSceneWiresConstellationOverlayToCelestialVault()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/test.unity");

            GameObject vault = GameObject.Find("Celestial Vault Prototype");
            Assert.That(vault, Is.Not.Null, "La escena TEST debe contener la bóveda celeste.");

            Type overlayType = Type.GetType("ConstellationOverlayRenderer, Assembly-CSharp");
            Assert.That(overlayType, Is.Not.Null, "Debe existir ConstellationOverlayRenderer en Assembly-CSharp.");
            Assert.That(
                vault.GetComponent(overlayType),
                Is.Not.Null,
                "TEST debe tener ConstellationOverlayRenderer en Celestial Vault Prototype."
            );

            Type artType = Type.GetType("ConstellationArtRenderer, Assembly-CSharp");
            Assert.That(artType, Is.Not.Null, "Debe existir ConstellationArtRenderer en Assembly-CSharp.");
            Assert.That(
                vault.GetComponent(artType),
                Is.Not.Null,
                "TEST debe tener ConstellationArtRenderer en Celestial Vault Prototype."
            );
        }

        [Test]
        public void OverlayBuildsOneCombinedMeshForAllResolvableSegments()
        {
            Type rendererType = Type.GetType("StellarVaultRenderer, Assembly-CSharp");
            Type overlayType = Type.GetType("ConstellationOverlayRenderer, Assembly-CSharp");
            Type overlayModeType = Type.GetType("ConstellationOverlayMode, Assembly-CSharp");
            Assert.That(rendererType, Is.Not.Null);
            Assert.That(overlayType, Is.Not.Null);
            Assert.That(overlayModeType, Is.Not.Null);
            // ConstellationLineURP remains the shader of the player's LineRenderer strokes.
            Assert.That(Resources.Load<Shader>("Shaders/ConstellationLineURP"), Is.Not.Null);
            Shader figureLineShader = Resources.Load<Shader>("Shaders/ConstellationFigureLineURP");
            Assert.That(figureLineShader, Is.Not.Null);
            Assert.That(figureLineShader.isSupported, Is.True);

            GameObject gameObject = new GameObject("Constellation Combined Mesh Test");
            object exploringMissions = null;
            try
            {
                Component renderer = gameObject.AddComponent(rendererType);
                PropertyInfo catalogReady = rendererType.GetProperty("IsCatalogReady");
                Assert.That(catalogReady, Is.Not.Null);
                Assert.That(
                    (bool)catalogReady.GetValue(renderer),
                    Is.True,
                    "La bóveda debe cargar HYG antes de construir el overlay."
                );
                Component overlay = gameObject.AddComponent(overlayType);

                MethodInfo ensureReferences = overlayType.GetMethod(
                    "EnsureReferences",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                Assert.That(ensureReferences, Is.Not.Null);
                ensureReferences.Invoke(overlay, null);

                // Every figure at once only exists in free exploration: missions hide the others.
                FieldInfo missionField = overlayType.GetField("missionController", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(missionField, Is.Not.Null);
                object missions = missionField.GetValue(overlay);
                if (missions != null)
                {
                    missions.GetType().GetMethod("SetMissionMode").Invoke(missions, new object[] { false });
                    exploringMissions = missions;
                }

                MethodInfo setMode = overlayType.GetMethod("SetVisibilityMode");
                Assert.That(setMode, Is.Not.Null);
                object allMode = Enum.Parse(overlayModeType, "All");
                setMode.Invoke(overlay, new[] { allMode });
                Assert.That(GetRequiredMember(overlay, "Mode"), Is.EqualTo(allMode));

                MethodInfo ensureCatalog = overlayType.GetMethod(
                    "EnsureCatalogLoaded",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                MethodInfo ensureRuntimeObjects = overlayType.GetMethod(
                    "EnsureRuntimeObjects",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                MethodInfo rebuildMesh = overlayType.GetMethod(
                    "RebuildMesh",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                Assert.That(ensureCatalog, Is.Not.Null);
                Assert.That(ensureRuntimeObjects, Is.Not.Null);
                Assert.That(rebuildMesh, Is.Not.Null);
                Assert.That((bool)ensureCatalog.Invoke(overlay, null), Is.True);
                Assert.That((bool)ensureRuntimeObjects.Invoke(overlay, null), Is.True);
                Assert.That(GetRequiredIntMember(overlay, "LoadedFigureCount"), Is.EqualTo(ExpectedFigureCount));

                FieldInfo vaultField = overlayType.GetField("vaultRenderer", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(vaultField, Is.Not.Null);
                Assert.That(vaultField.GetValue(overlay), Is.EqualTo(renderer));

                rebuildMesh.Invoke(overlay, new object[] { string.Empty });
                Assert.That(GetRequiredIntMember(overlay, "DrawnSegmentCount"), Is.EqualTo(ExpectedSegmentCount));
                Assert.That(GetRequiredIntMember(overlay, "MissingEndpointCount"), Is.EqualTo(0));

                FieldInfo meshField = overlayType.GetField("runtimeMesh", BindingFlags.Instance | BindingFlags.NonPublic);
                Mesh generatedMesh = meshField.GetValue(overlay) as Mesh;
                Assert.That(generatedMesh, Is.Not.Null);
                Assert.That(generatedMesh.vertexCount, Is.GreaterThan(0));
                Assert.That(generatedMesh.subMeshCount, Is.EqualTo(1));
                Assert.That(
                    generatedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0),
                    Is.True,
                    "La cinta necesita UV0 para el antialiasing y el desvanecido de extremos."
                );
                Assert.That(
                    generatedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color),
                    Is.True,
                    "La cinta necesita color de vértice para realzar la figura activa."
                );
            }
            finally
            {
                exploringMissions?.GetType().GetMethod("SetMissionMode").Invoke(exploringMissions, new object[] { true });
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void ArtCatalogMatchesPinnedModernDataAndEveryAnchorResolvesInHyg()
        {
            object artCatalog = LoadRuntimeArtCatalog();
            object lineCatalog = LoadRuntimeCatalog();
            MethodInfo tryGetLineFigure = lineCatalog.GetType().GetMethod("TryGetFigure");
            Assert.That(tryGetLineFigure, Is.Not.Null);

            Assert.That(GetRequiredIntMember(artCatalog, "FigureCount"), Is.EqualTo(ExpectedArtFigureCount));
            List<object> figures = ToObjectList(GetRequiredMember(artCatalog, "Figures"), "Figures de ilustración");
            Assert.That(figures.Count, Is.EqualTo(ExpectedArtFigureCount));

            HashSet<int> anchorHipIds = new HashSet<int>();
            for (int figureIndex = 0; figureIndex < figures.Count; figureIndex++)
            {
                object figure = figures[figureIndex];
                string code = GetRequiredMember(figure, "Code") as string;
                Assert.That(code, Is.Not.Null.And.Not.Empty, $"La ilustración {figureIndex} debe tener código.");

                object[] lookupArguments = { code, null };
                Assert.That(
                    (bool)tryGetLineFigure.Invoke(lineCatalog, lookupArguments),
                    Is.True,
                    $"La ilustración {code} debe corresponder a una figura del trazado."
                );

                int width = GetRequiredIntMember(figure, "Width");
                int height = GetRequiredIntMember(figure, "Height");
                Assert.That(width, Is.GreaterThan(0), $"Ancho inválido en {code}.");
                Assert.That(height, Is.GreaterThan(0), $"Alto inválido en {code}.");

                List<object> anchors = ToObjectList(GetRequiredMember(figure, "Anchors"), $"Anchors de {code}");
                Assert.That(anchors.Count, Is.EqualTo(3), $"La ilustración {code} requiere tres anclas.");
                for (int anchorIndex = 0; anchorIndex < anchors.Count; anchorIndex++)
                {
                    object anchor = anchors[anchorIndex];
                    int x = GetRequiredIntMember(anchor, "X");
                    int y = GetRequiredIntMember(anchor, "Y");
                    int hipId = GetRequiredIntMember(anchor, "HipId");
                    Assert.That(x, Is.InRange(0, width), $"Ancla fuera de la imagen en {code}.");
                    Assert.That(y, Is.InRange(0, height), $"Ancla fuera de la imagen en {code}.");
                    Assert.That(hipId, Is.GreaterThan(0), $"HIP ancla inválido en {code}.");
                    anchorHipIds.Add(hipId);
                }

                string textureName = GetRequiredMember(figure, "TextureName") as string;
                Assert.That(
                    Resources.Load<Texture2D>("Constellations/Art/" + textureName),
                    Is.Not.Null,
                    $"Falta la textura Resources/Constellations/Art/{textureName} de {code}."
                );
            }

            Assert.That(anchorHipIds.Count, Is.EqualTo(ExpectedUniqueAnchorHipCount));
            AssertAllHipIdsResolveInHyg(anchorHipIds);
        }

        [Test]
        public void ArtRendererPinsEveryIllustrationAnchorToItsStar()
        {
            Type rendererType = Type.GetType("StellarVaultRenderer, Assembly-CSharp");
            Type overlayType = Type.GetType("ConstellationOverlayRenderer, Assembly-CSharp");
            Type overlayModeType = Type.GetType("ConstellationOverlayMode, Assembly-CSharp");
            Type artType = Type.GetType("ConstellationArtRenderer, Assembly-CSharp");
            Assert.That(rendererType, Is.Not.Null);
            Assert.That(overlayType, Is.Not.Null);
            Assert.That(overlayModeType, Is.Not.Null);
            Assert.That(artType, Is.Not.Null, "Debe existir ConstellationArtRenderer en Assembly-CSharp.");

            Shader artShader = Resources.Load<Shader>("Shaders/ConstellationArtURP");
            Assert.That(artShader, Is.Not.Null);
            Assert.That(artShader.isSupported, Is.True);

            const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            GameObject gameObject = new GameObject("Constellation Art Placement Test");
            Component art = null;
            try
            {
                Component renderer = gameObject.AddComponent(rendererType);
                Assert.That((bool)rendererType.GetProperty("IsCatalogReady").GetValue(renderer), Is.True);
                Component overlay = gameObject.AddComponent(overlayType);
                overlayType.GetMethod("SetVisibilityMode").Invoke(overlay, new[] { Enum.Parse(overlayModeType, "All") });

                art = gameObject.AddComponent(artType);
                // Illustrations start hidden (they are a tracing reward); the "Dibujos" toggle shows them.
                artType.GetMethod("SetArtEnabled").Invoke(art, new object[] { true });
                artType.GetMethod("EnsureReferences", PrivateInstance).Invoke(art, null);
                Assert.That((bool)artType.GetMethod("EnsureCatalogLoaded", PrivateInstance).Invoke(art, null), Is.True);
                Assert.That((bool)artType.GetMethod("EnsureRuntimeObjects", PrivateInstance).Invoke(art, null), Is.True);
                artType.GetMethod("RebuildMeshes", PrivateInstance).Invoke(art, null);

                Assert.That(GetRequiredIntMember(art, "LoadedFigureCount"), Is.EqualTo(ExpectedArtFigureCount));
                Assert.That(GetRequiredIntMember(art, "DrawnFigureCount"), Is.EqualTo(ExpectedArtFigureCount));
                Assert.That(GetRequiredIntMember(art, "MissingAnchorFigureCount"), Is.EqualTo(0));
                Assert.That(GetRequiredIntMember(art, "MissingTextureCount"), Is.EqualTo(0));

                object artCatalog = LoadRuntimeArtCatalog();
                MethodInfo tryGetArtFigure = artCatalog.GetType().GetMethod("TryGetFigure");
                MethodInfo tryGetStar = FindHipResolver(rendererType);
                float vaultRadius = (float)rendererType.GetProperty("VaultRadius").GetValue(renderer);

                List<object> slots = ToObjectList(artType.GetField("allSlots", PrivateInstance).GetValue(art), "allSlots");
                Assert.That(slots.Count, Is.EqualTo(ExpectedArtFigureCount));
                Dictionary<string, Vector4> skySpans = new Dictionary<string, Vector4>(StringComparer.OrdinalIgnoreCase);
                for (int slotIndex = 0; slotIndex < slots.Count; slotIndex++)
                {
                    object slot = slots[slotIndex];
                    string code = slot.GetType().GetField("Code").GetValue(slot) as string;
                    Mesh mesh = slot.GetType().GetField("Mesh").GetValue(slot) as Mesh;
                    Assert.That(mesh, Is.Not.Null, $"La ilustración {code} debe tener malla.");

                    object[] lookupArguments = { code, null };
                    Assert.That((bool)tryGetArtFigure.Invoke(artCatalog, lookupArguments), Is.True);
                    AssertAnchorsLandOnTheirStars(code, lookupArguments[1], mesh, renderer, tryGetStar, vaultRadius);

                    MeshRenderer slotRenderer = slot.GetType().GetField("Renderer").GetValue(slot) as MeshRenderer;
                    Assert.That(slotRenderer, Is.Not.Null);
                    Material material = slotRenderer.sharedMaterial;
                    Assert.That(material, Is.Not.Null, $"La ilustración {code} debe tener material.");
                    Assert.That(material.GetTexture("_NoiseTex"), Is.Not.Null, $"Falta la textura de ruido en {code}.");
                    Assert.That(
                        material.GetTexture("_ClearanceTex"),
                        Is.Not.Null,
                        $"Falta la máscara que aparta el dibujo de las estrellas en {code}."
                    );

                    Vector4 skySpan = material.GetVector("_SkySpanDegrees");
                    Assert.That(
                        skySpan.x > 0f && skySpan.x < 180f && skySpan.y > 0f && skySpan.y < 180f,
                        Is.True,
                        $"La nebulosa de {code} debe medirse con el tamaño de la ilustración en el cielo."
                    );
                    skySpans[code] = skySpan;
                }

                // The nebula grain is sized in degrees, so each figure must carry its own span.
                Assert.That(skySpans["Cru"].x, Is.LessThan(skySpans["UMa"].x));
                Assert.That(skySpans["Cru"].y, Is.LessThan(skySpans["UMa"].y));
            }
            finally
            {
                if (art != null)
                {
                    artType.GetMethod("DestroyRuntimeObjects", PrivateInstance)?.Invoke(art, null);
                }

                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void ArtProjectionUnprojectsEveryAnchorStarOntoItsPixel()
        {
            Type rendererType = Type.GetType("StellarVaultRenderer, Assembly-CSharp");
            Type projectionType = Type.GetType("ConstellationArtProjection, Assembly-CSharp");
            Assert.That(rendererType, Is.Not.Null);
            Assert.That(projectionType, Is.Not.Null, "Debe existir ConstellationArtProjection en Assembly-CSharp.");
            MethodInfo tryProject = projectionType.GetMethod("TryProject");
            MethodInfo tryUnproject = projectionType.GetMethod("TryUnproject");
            Assert.That(tryProject, Is.Not.Null);
            Assert.That(tryUnproject, Is.Not.Null);

            GameObject gameObject = new GameObject("Constellation Art Projection Test");
            try
            {
                Component renderer = gameObject.AddComponent(rendererType);
                Assert.That((bool)rendererType.GetProperty("IsCatalogReady").GetValue(renderer), Is.True);
                MethodInfo tryGetStar = FindHipResolver(rendererType);
                List<object> figures = ToObjectList(GetRequiredMember(LoadRuntimeArtCatalog(), "Figures"), "Figures de ilustración");
                Vector2[] probes = { new Vector2(0.2f, 0.3f), new Vector2(0.5f, 0.5f), new Vector2(0.85f, 0.7f) };

                for (int figureIndex = 0; figureIndex < figures.Count; figureIndex++)
                {
                    object figure = figures[figureIndex];
                    string code = GetRequiredMember(figure, "Code") as string;
                    object projection = CreateArtProjection(
                        figure,
                        renderer,
                        tryGetStar,
                        out Vector3[] anchorDirections,
                        out Vector2[] anchorUvs
                    );

                    for (int anchorIndex = 0; anchorIndex < anchorDirections.Length; anchorIndex++)
                    {
                        object[] unprojectArguments = { anchorDirections[anchorIndex], null };
                        Assert.That((bool)tryUnproject.Invoke(projection, unprojectArguments), Is.True);
                        Vector2 uv = (Vector2)unprojectArguments[1];
                        Assert.That(
                            Vector2.Distance(uv, anchorUvs[anchorIndex]),
                            Is.LessThan(MaximumProjectionUvError),
                            $"El ancla {anchorIndex} de {code} debe caer sobre su píxel de la ilustración."
                        );
                    }

                    for (int probeIndex = 0; probeIndex < probes.Length; probeIndex++)
                    {
                        object[] projectArguments = { probes[probeIndex], null };
                        Assert.That((bool)tryProject.Invoke(projection, projectArguments), Is.True);
                        object[] unprojectArguments = { projectArguments[1], null };
                        Assert.That((bool)tryUnproject.Invoke(projection, unprojectArguments), Is.True);
                        Assert.That(
                            Vector2.Distance((Vector2)unprojectArguments[1], probes[probeIndex]),
                            Is.LessThan(MaximumProjectionUvError),
                            $"Proyectar y desproyectar debe devolver la misma coordenada en {code}."
                        );
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void StarClearanceOpensAWindowOnEveryAnchorStar()
        {
            Type rendererType = Type.GetType("StellarVaultRenderer, Assembly-CSharp");
            Type artType = Type.GetType("ConstellationArtRenderer, Assembly-CSharp");
            Assert.That(rendererType, Is.Not.Null);
            Assert.That(artType, Is.Not.Null);
            MethodInfo bake = artType.GetMethod("BakeStarClearance", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(bake, Is.Not.Null, "ConstellationArtRenderer debe tener BakeStarClearance.");

            GameObject gameObject = new GameObject("Constellation Art Clearance Test");
            try
            {
                Component renderer = gameObject.AddComponent(rendererType);
                Assert.That((bool)rendererType.GetProperty("IsCatalogReady").GetValue(renderer), Is.True);
                MethodInfo tryGetStar = FindHipResolver(rendererType);
                List<object> figures = ToObjectList(GetRequiredMember(LoadRuntimeArtCatalog(), "Figures"), "Figures de ilustración");
                const int Size = ClearanceTestTextureSize;
                float radius = ClearanceTestRadiusDegrees * Mathf.Deg2Rad;

                for (int figureIndex = 0; figureIndex < figures.Count; figureIndex++)
                {
                    object figure = figures[figureIndex];
                    string code = GetRequiredMember(figure, "Code") as string;
                    object projection = CreateArtProjection(
                        figure,
                        renderer,
                        tryGetStar,
                        out Vector3[] anchorDirections,
                        out Vector2[] anchorUvs
                    );

                    byte[] mask = (byte[])bake.Invoke(
                        null,
                        new object[]
                        {
                            projection,
                            new List<Vector3>(anchorDirections),
                            new List<float> { radius, radius, radius },
                            Size
                        }
                    );
                    Assert.That(mask, Is.Not.Null);
                    Assert.That(mask.Length, Is.EqualTo(Size * Size));

                    // The mask rows follow UV (origin bottom-left), exactly as the shader samples it.
                    for (int anchorIndex = 0; anchorIndex < anchorUvs.Length; anchorIndex++)
                    {
                        int x = Mathf.Clamp(Mathf.FloorToInt(anchorUvs[anchorIndex].x * Size), 0, Size - 1);
                        int y = Mathf.Clamp(Mathf.FloorToInt(anchorUvs[anchorIndex].y * Size), 0, Size - 1);
                        Assert.That(
                            mask[y * Size + x],
                            Is.LessThan(128),
                            $"El dibujo de {code} debe apartarse de su estrella ancla {anchorIndex}."
                        );
                    }

                    int openTexels = 0;
                    for (int index = 0; index < mask.Length; index++)
                    {
                        if (mask[index] == 255)
                        {
                            openTexels++;
                        }
                    }

                    Assert.That(
                        openTexels,
                        Is.GreaterThan(mask.Length * 0.5f),
                        $"Fuera de las ventanas el dibujo de {code} debe quedar intacto."
                    );
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(gameObject);
            }
        }

        private static object CreateArtProjection(
            object figure,
            Component renderer,
            MethodInfo tryGetStar,
            out Vector3[] anchorDirections,
            out Vector2[] anchorUvs)
        {
            Type projectionType = Type.GetType("ConstellationArtProjection, Assembly-CSharp");
            Assert.That(projectionType, Is.Not.Null);
            MethodInfo tryCreate = projectionType.GetMethod("TryCreate", BindingFlags.Public | BindingFlags.Static);
            Assert.That(tryCreate, Is.Not.Null, "ConstellationArtProjection debe exponer TryCreate público y estático.");

            string code = GetRequiredMember(figure, "Code") as string;
            int width = GetRequiredIntMember(figure, "Width");
            int height = GetRequiredIntMember(figure, "Height");
            List<object> anchors = ToObjectList(GetRequiredMember(figure, "Anchors"), $"Anchors de {code}");
            Assert.That(anchors.Count, Is.EqualTo(3));

            anchorDirections = new Vector3[anchors.Count];
            anchorUvs = new Vector2[anchors.Count];
            for (int anchorIndex = 0; anchorIndex < anchors.Count; anchorIndex++)
            {
                object anchor = anchors[anchorIndex];
                object[] starArguments = { GetRequiredIntMember(anchor, "HipId"), null };
                Assert.That((bool)tryGetStar.Invoke(renderer, starArguments), Is.True);
                object star = starArguments[1];
                anchorDirections[anchorIndex] = (Vector3)star.GetType().GetField("Direction").GetValue(star);
                anchorUvs[anchorIndex] = new Vector2(
                    GetRequiredIntMember(anchor, "X") / (float)width,
                    1f - GetRequiredIntMember(anchor, "Y") / (float)height
                );
            }

            object[] createArguments = { figure, anchorDirections[0], anchorDirections[1], anchorDirections[2], null };
            Assert.That(
                (bool)tryCreate.Invoke(null, createArguments),
                Is.True,
                $"La colocación de la ilustración {code} debe poder construirse."
            );
            return createArguments[4];
        }

        /// <summary>
        /// The mesh stores normalised points of an affine texture-to-plane map. Intersecting three
        /// grid corners with the anchor plane recovers that map, which is then evaluated at every
        /// anchor pixel: the result must point at the anchor star, including the vertical flip.
        /// </summary>
        private static void AssertAnchorsLandOnTheirStars(
            string code,
            object figure,
            Mesh mesh,
            Component renderer,
            MethodInfo tryGetStar,
            float vaultRadius)
        {
            int resolution = ExpectedArtGridResolution;
            Vector3[] vertices = mesh.vertices;
            Assert.That(vertices.Length, Is.EqualTo((resolution + 1) * (resolution + 1)), $"Rejilla inesperada en {code}.");
            for (int index = 0; index < vertices.Length; index++)
            {
                Assert.That(
                    vertices[index].magnitude,
                    Is.InRange(vaultRadius - 1f, vaultRadius),
                    $"La ilustración {code} debe quedar sobre la bóveda, delante de las estrellas."
                );
            }

            int width = GetRequiredIntMember(figure, "Width");
            int height = GetRequiredIntMember(figure, "Height");
            List<object> anchors = ToObjectList(GetRequiredMember(figure, "Anchors"), $"Anchors de {code}");
            Vector3[] starDirections = new Vector3[anchors.Count];
            for (int anchorIndex = 0; anchorIndex < anchors.Count; anchorIndex++)
            {
                object[] starArguments = { GetRequiredIntMember(anchors[anchorIndex], "HipId"), null };
                Assert.That((bool)tryGetStar.Invoke(renderer, starArguments), Is.True);
                object star = starArguments[1];
                starDirections[anchorIndex] = (Vector3)star.GetType().GetField("Direction").GetValue(star);
            }

            Vector3 planeNormal = Vector3.Cross(starDirections[1] - starDirections[0], starDirections[2] - starDirections[0]);
            float planeOffset = Vector3.Dot(planeNormal, starDirections[0]);
            Vector3 origin = ProjectOntoPlane(vertices[0], planeNormal, planeOffset);
            Vector3 alongU = ProjectOntoPlane(vertices[resolution], planeNormal, planeOffset) - origin;
            Vector3 alongV = ProjectOntoPlane(vertices[resolution * (resolution + 1)], planeNormal, planeOffset) - origin;

            for (int anchorIndex = 0; anchorIndex < anchors.Count; anchorIndex++)
            {
                float u = GetRequiredIntMember(anchors[anchorIndex], "X") / (float)width;
                float v = 1f - GetRequiredIntMember(anchors[anchorIndex], "Y") / (float)height;
                Vector3 projected = (origin + alongU * u + alongV * v).normalized;
                float errorDegrees = Vector3.Angle(projected, starDirections[anchorIndex]);
                Assert.That(
                    errorDegrees,
                    Is.LessThan(MaximumAnchorErrorDegrees),
                    $"El ancla {anchorIndex} de {code} queda a {errorDegrees:0.0000}° de su estrella."
                );
            }
        }

        private static Vector3 ProjectOntoPlane(Vector3 vertex, Vector3 planeNormal, float planeOffset)
        {
            Vector3 direction = vertex.normalized;
            return direction * (planeOffset / Vector3.Dot(planeNormal, direction));
        }

        private static object LoadRuntimeCatalog()
        {
            Type loaderType = Type.GetType("ConstellationLineCatalogLoader, Assembly-CSharp");
            Assert.That(loaderType, Is.Not.Null, "Debe existir ConstellationLineCatalogLoader en Assembly-CSharp.");

            MethodInfo loadMethod = loaderType.GetMethod(
                "Load",
                BindingFlags.Public | BindingFlags.Static,
                null,
                Type.EmptyTypes,
                null
            );
            Assert.That(loadMethod, Is.Not.Null, "ConstellationLineCatalogLoader debe exponer Load() público y estático.");

            object catalog = loadMethod.Invoke(null, null);
            Assert.That(catalog, Is.Not.Null, "ConstellationLineCatalogLoader.Load() no debe devolver null.");
            return catalog;
        }

        private static object LoadRuntimeArtCatalog()
        {
            Type loaderType = Type.GetType("ConstellationArtCatalogLoader, Assembly-CSharp");
            Assert.That(loaderType, Is.Not.Null, "Debe existir ConstellationArtCatalogLoader en Assembly-CSharp.");

            MethodInfo loadMethod = loaderType.GetMethod(
                "Load",
                BindingFlags.Public | BindingFlags.Static,
                null,
                Type.EmptyTypes,
                null
            );
            Assert.That(loadMethod, Is.Not.Null, "ConstellationArtCatalogLoader debe exponer Load() público y estático.");

            object catalog = loadMethod.Invoke(null, null);
            Assert.That(catalog, Is.Not.Null, "ConstellationArtCatalogLoader.Load() no debe devolver null.");
            return catalog;
        }

        private static void AssertAllHipIdsResolveInHyg(IEnumerable<int> hipIds)
        {
            Type rendererType = Type.GetType("StellarVaultRenderer, Assembly-CSharp");
            Assert.That(rendererType, Is.Not.Null, "Debe existir StellarVaultRenderer en Assembly-CSharp.");

            GameObject gameObject = new GameObject("Constellation HYG Resolution Test");
            Component renderer = null;

            try
            {
                renderer = gameObject.AddComponent(rendererType);
                MethodInfo resolver = FindHipResolver(rendererType);
                Assert.That(resolver, Is.Not.Null, "StellarVaultRenderer debe exponer TryGetStarByHipId(int, out StarInfo).");

                foreach (int hipId in hipIds)
                {
                    object[] arguments = { hipId, null };
                    bool resolved = (bool)resolver.Invoke(renderer, arguments);
                    Assert.That(resolved, Is.True, $"El HIP {hipId} usado por el overlay debe existir en HYG local.");
                }
            }
            finally
            {
                if (renderer != null)
                {
                    UnityEngine.Object.DestroyImmediate(renderer.gameObject);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(gameObject);
                }
            }
        }

        private static MethodInfo FindHipResolver(Type rendererType)
        {
            MethodInfo[] methods = rendererType.GetMethods(BindingFlags.Public | BindingFlags.Instance);
            for (int index = 0; index < methods.Length; index++)
            {
                MethodInfo method = methods[index];
                ParameterInfo[] parameters = method.GetParameters();
                if (method.Name == "TryGetStarByHipId"
                    && method.ReturnType == typeof(bool)
                    && parameters.Length == 2
                    && parameters[0].ParameterType == typeof(int)
                    && parameters[1].IsOut)
                {
                    return method;
                }
            }

            return null;
        }

        private static int GetRequiredIntMember(object instance, string memberName)
        {
            object value = GetRequiredMember(instance, memberName);
            Assert.That(value, Is.TypeOf<int>(), $"{instance.GetType().Name}.{memberName} debe ser int.");
            return (int)value;
        }

        private static object GetRequiredMember(object instance, string memberName)
        {
            Assert.That(instance, Is.Not.Null, $"No se puede leer {memberName} de una instancia nula.");

            Type type = instance.GetType();
            const BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance;

            PropertyInfo property = type.GetProperty(memberName, Flags);
            if (property != null && property.GetIndexParameters().Length == 0)
            {
                return property.GetValue(instance);
            }

            FieldInfo field = type.GetField(memberName, Flags);
            if (field != null)
            {
                return field.GetValue(instance);
            }

            Assert.Fail($"{type.FullName} debe exponer el miembro público {memberName}.");
            return null;
        }

        private static List<object> ToObjectList(object value, string description)
        {
            Assert.That(value, Is.Not.Null, $"{description} no debe ser null.");
            Assert.That(value, Is.InstanceOf<IEnumerable>(), $"{description} debe ser enumerable.");

            List<object> values = new List<object>();
            foreach (object item in (IEnumerable)value)
            {
                Assert.That(item, Is.Not.Null, $"{description} no debe contener elementos null.");
                values.Add(item);
            }

            return values;
        }

        private static List<int> ToIntList(object value, string description)
        {
            Assert.That(value, Is.Not.Null, $"{description} no debe ser null.");
            Assert.That(value, Is.InstanceOf<IEnumerable>(), $"{description} debe ser enumerable.");

            List<int> values = new List<int>();
            foreach (object item in (IEnumerable)value)
            {
                Assert.That(item, Is.TypeOf<int>(), $"{description} debe contener HIP enteros.");
                values.Add((int)item);
            }

            return values;
        }
    }
}
