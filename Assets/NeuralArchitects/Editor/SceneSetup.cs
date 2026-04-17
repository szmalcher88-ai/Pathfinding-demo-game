// SceneSetup.cs - Editor utility
// Creates the full Neural Architects scene hierarchy with one menu click.
// Tools > Neural Architects > Setup Tower of Babel Scene

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NeuralArchitects.Editor
{
    /// <summary>
    /// Editor script that builds the entire Tower of Babel scene hierarchy,
    /// creates missing ScriptableObject assets, and wires all Inspector references.
    /// </summary>
    public static class SceneSetup
    {
        // ===== PATHS =====

        private const string RootAssetPath = "Assets/NeuralArchitects";
        private const string ConfigPath = "Assets/NeuralArchitects/Config";
        private const string ScenePath = "Assets/Scenes/TowerOfBabel.unity";
        private const string MaterialPath = "Assets/NeuralArchitects/Materials";

        // ===== MENU =====

        [MenuItem("Tools/Neural Architects/Setup Tower of Babel Scene")]
        public static void SetupScene()
        {
            if (!EditorUtility.DisplayDialog(
                "Setup Tower of Babel Scene",
                "This will create a new scene with the full Neural Architects hierarchy.\n\n" +
                "It will also create any missing ScriptableObject assets and default materials.\n\n" +
                "Proceed?",
                "Setup", "Cancel"))
            {
                return;
            }

            // Create new scene
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // Ensure asset directories exist
            EnsureDirectory(ConfigPath);
            EnsureDirectory(MaterialPath);

            // ===== CREATE / LOAD SCRIPTABLE OBJECTS =====

            GridConfig gridConfig = LoadOrCreateAsset<GridConfig>(
                ConfigPath + "/GridConfig.asset", "NeuralArchitects/Grid Config");
            SetGridConfigDefaults(gridConfig);

            AgentConfig agentConfig = LoadOrCreateAsset<AgentConfig>(
                RootAssetPath + "/AgentConfig.asset", "NeuralArchitects/Agent Config");

            BuildingConfig buildingConfig = LoadOrCreateAsset<BuildingConfig>(
                RootAssetPath + "/BuildingConfig.asset", "NeuralArchitects/Building Config");

            VisualizationConfig vizConfig = LoadOrCreateAsset<VisualizationConfig>(
                RootAssetPath + "/VisualizationConfig.asset", "NeuralArchitects/Visualization Config");

            ExperienceMapConfig expMapConfig = LoadOrCreateAsset<ExperienceMapConfig>(
                ConfigPath + "/ExperienceMapConfig.asset", "NeuralArchitects/Experience Map Config");

            LinUCBConfig linucbConfig = LoadOrCreateAsset<LinUCBConfig>(
                ConfigPath + "/LinUCBConfig.asset", "NeuralArchitects/LinUCB Config");

            MetaArchitectConfig metaArchConfig = LoadOrCreateAsset<MetaArchitectConfig>(
                ConfigPath + "/MetaArchitectConfig.asset", "NeuralArchitects/MetaArchitect Config");

            ObstacleConfig obstacleConfig = LoadOrCreateAsset<ObstacleConfig>(
                ConfigPath + "/ObstacleConfig.asset", "NeuralArchitects/Obstacle Config");

            SimulationConfig simConfig = LoadOrCreateAsset<SimulationConfig>(
                RootAssetPath + "/SimulationConfig.asset", "NeuralArchitects/Simulation Config");

            // Wire sub-configs into SimulationConfig
            simConfig.GridConfig = gridConfig;
            simConfig.AgentConfig = agentConfig;
            simConfig.BuildingConfig = buildingConfig;
            simConfig.VisualizationConfig = vizConfig;
            simConfig.ExperienceMapConfig = expMapConfig;
            simConfig.LinUCBConfig = linucbConfig;
            simConfig.MetaArchitectConfig = metaArchConfig;
            simConfig.ObstacleConfig = obstacleConfig;
            EditorUtility.SetDirty(simConfig);

            // ===== CREATE MATERIALS =====

            Material blockMat = LoadOrCreateMaterial(MaterialPath + "/BlockMaterial.mat",
                new Color(0.6f, 0.6f, 0.7f));
            Material agentMat = LoadOrCreateMaterial(MaterialPath + "/AgentMaterial.mat",
                new Color(0.3f, 0.7f, 1.0f));
            Material rampMat = LoadOrCreateMaterial(MaterialPath + "/RampMaterial.mat",
                new Color(1.0f, 0.6f, 0.2f));

            // Phase 5: Material polish — metallic, smoothness, emission
            ConfigureMaterialProperties(blockMat, 0.4f, 0.7f, Color.black);
            ConfigureMaterialProperties(agentMat, 0.2f, 0.5f, Color.black);
            agentMat.EnableKeyword("_EMISSION");
            ConfigureMaterialProperties(rampMat, 0.15f, 0.3f, new Color(0.4f, 0.24f, 0.05f));
            rampMat.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(blockMat);
            EditorUtility.SetDirty(agentMat);
            EditorUtility.SetDirty(rampMat);

            // Wire meshes and materials into VisualizationConfig
            vizConfig.BlockMesh = GetPrimitiveMesh(PrimitiveType.Cube);
            vizConfig.BlockMaterial = blockMat;
            vizConfig.AgentMesh = GetPrimitiveMesh(PrimitiveType.Capsule);
            vizConfig.AgentMaterial = agentMat;
            vizConfig.RampMaterial = rampMat;
            vizConfig.EnablePlacementVFX = true;
            EditorUtility.SetDirty(vizConfig);

            // Align BuildingConfig center to GridConfig center
            buildingConfig.TowerCenterX = gridConfig.Width / 2;
            buildingConfig.TowerCenterY = gridConfig.Height / 2;
            EditorUtility.SetDirty(buildingConfig);

            // ===== REMOVE DEFAULT CAMERA (we'll make our own) =====

            Camera defaultCam = Camera.main;
            if (defaultCam != null)
            {
                Object.DestroyImmediate(defaultCam.gameObject);
            }

            // ===== CREATE GAME OBJECTS =====

            // --- [Simulation] root ---
            GameObject simulationGO = CreateGO("Simulation");

            SimulationManager simManager = simulationGO.AddComponent<SimulationManager>();
            simManager.Config = simConfig;

            // --- [Main Camera] ---
            GameObject cameraGO = CreateGO("Main Camera");
            Camera cam = cameraGO.AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.12f, 0.12f, 0.15f);
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 500f;
            cameraGO.AddComponent<AudioListener>();

            CameraController camController = cameraGO.AddComponent<CameraController>();
            camController.VizConfig = vizConfig;
            camController.Mode = CameraMode.Orbital;

            // Position camera looking at grid center
            float gridWorldSize = gridConfig.Width * vizConfig.CellSize;
            cameraGO.transform.position = new Vector3(
                gridWorldSize * 0.5f,
                vizConfig.DefaultCameraDistance * 0.7f,
                gridWorldSize * 0.5f - vizConfig.DefaultCameraDistance * 0.7f);
            cameraGO.transform.LookAt(new Vector3(gridWorldSize * 0.5f, 0f, gridWorldSize * 0.5f));

            // --- [Grid Renderer] ---
            GameObject gridRendererGO = CreateGO("Grid Renderer");

            GridRenderer gridRenderer = gridRendererGO.AddComponent<GridRenderer>();
            gridRenderer.VizConfig = vizConfig;
            gridRenderer.DisplayLayer = 0;
            gridRenderer.ShowGridLines = true;
            gridRenderer.ShowCellTypes = true;
            gridRenderer.CellOverlayAlpha = 0.3f;

            // --- [UI Overlay] ---
            GameObject uiOverlayGO = CreateGO("UI Overlay");

            UIOverlay uiOverlay = uiOverlayGO.AddComponent<UIOverlay>();
            uiOverlay.ShowOverlay = true;
            uiOverlay.FontSize = 14;

            // --- [Debug Overlays] ---
            GameObject debugGO = CreateGO("Debug Overlays");

#if UNITY_EDITOR
            ExperienceMapGizmos expGizmos = debugGO.AddComponent<ExperienceMapGizmos>();
            expGizmos.CellSize = vizConfig.CellSize;
            expGizmos.ShowHeatmap = false; // Off by default, toggle in Inspector
#endif

            LinUCBDebugUI linucbDebugUI = debugGO.AddComponent<LinUCBDebugUI>();
            linucbDebugUI.ShowOverlay = false; // Off by default
            linucbDebugUI.OffsetX = 420f; // Right side to avoid overlapping UIOverlay

            // --- [Tests] ---
            GameObject testsGO = CreateGO("Tests");

            testsGO.AddComponent<GridTests>();
            testsGO.AddComponent<LinUCBTests>();
            testsGO.AddComponent<ExperienceMapTests>();
            testsGO.AddComponent<AgentTests>();
            testsGO.AddComponent<BuildingTests>();

            // --- [Block Placement VFX] ---
            GameObject vfxGO = CreateGO("Block Placement VFX");
            BlockPlacementVFX placementVFX = vfxGO.AddComponent<BlockPlacementVFX>();

            // --- [Match Manager] (Sprint 1: Game Layer) ---
            GameObject matchGO = CreateGO("Match Manager");
            MatchManager matchManager = matchGO.AddComponent<MatchManager>();

            // --- [Chaos Manager] (Sprint 1: Game Layer) ---
            GameObject chaosGO = CreateGO("Chaos Manager");
            ChaosManager chaosManager = chaosGO.AddComponent<ChaosManager>();

            // --- [Game HUD] (Sprint 1: Game Layer) ---
            GameObject gameHudGO = CreateGO("Game HUD");
            GameHUD gameHUD = gameHudGO.AddComponent<GameHUD>();

            // --- [Ghost Block Pool] (Sprint 2B-3: Earthquake VFX) ---
            GameObject ghostPoolGO = CreateGO("Ghost Block Pool");
            GhostBlockPool ghostBlockPool = ghostPoolGO.AddComponent<GhostBlockPool>();

            // --- [Camera Shake] (Sprint 2B-3: Earthquake VFX) ---
            // Added to the camera GameObject alongside CameraController
            CameraShake cameraShake = cameraGO.AddComponent<CameraShake>();

            // --- [Earthquake Particles] (Sprint 2B-4: Visual Polish) ---
            GameObject eqParticlesGO = CreateGO("Earthquake Particles");
            EarthquakeParticles earthquakeParticles = eqParticlesGO.AddComponent<EarthquakeParticles>();

            // --- [AI Core Visualizer] (Sci-Fi Reactor) ---
            GameObject aiCoreGO = CreateGO("AI Core Visualizer");
            MetaArchitectVisualizer metaViz = aiCoreGO.AddComponent<MetaArchitectVisualizer>();

            // === REACTOR CORE (2-layer: outer transparent shell + inner bright emissive) ===

            // Outer core shell — transparent, subtle emission
            GameObject coreOuterGO = CreateReactorCoreShell(aiCoreGO, "Reactor Core Outer");
            MeshRenderer coreOuterRenderer = coreOuterGO.GetComponent<MeshRenderer>();

            // Inner core — smaller, bright emissive
            GameObject coreInnerGO = CreateReactorCoreInner(aiCoreGO, "Reactor Core Inner");
            MeshRenderer coreInnerRenderer = coreInnerGO.GetComponent<MeshRenderer>();

            // === AURA BILLBOARD QUAD ===
            GameObject auraGO = CreateAuraBillboard(aiCoreGO, "Core Aura");
            MeshRenderer auraRenderer = auraGO.GetComponent<MeshRenderer>();

            // === DECISION PULSE RING ===
            GameObject pulseRingGO = CreatePulseRing(aiCoreGO, "Pulse Ring");
            MeshRenderer pulseRingRenderer = pulseRingGO.GetComponent<MeshRenderer>();

            // Sci-fi strategy sphere colors
            Color cyanColor = new Color(0f, 0.8f, 1f);       // #00CCFF
            Color crimsonColor = new Color(0.9f, 0.1f, 0.2f); // #E61A33
            Color limeTealColor = new Color(0.2f, 1f, 0.6f);  // #33FF99

            Color[] orbColors = { cyanColor, crimsonColor, limeTealColor };
            string[] orbNames = { "Sphere_Balanced", "Sphere_Aggressive", "Sphere_Efficient" };
            float[] orbPhases = { 0f, 2.094f, 4.189f }; // 0°, 120°, 240°

            StrategySphereController[] sphereControllers = new StrategySphereController[3];

            for (int i = 0; i < 3; i++)
            {
                // === STRATEGY ORB (2-layer: outer transparent + inner bright) ===

                // Outer shell — transparent, subtle emission
                GameObject orbOuterGO = CreateEnergyOrbShell(aiCoreGO, orbNames[i], orbColors[i], 0.8f);
                StrategySphereController sphereCtrl = orbOuterGO.AddComponent<StrategySphereController>();
                sphereCtrl.Initialize(orbColors[i], orbPhases[i]);

                // Inner emissive sphere — smaller, brighter
                GameObject orbInnerGO = CreateEnergyOrbInner(orbOuterGO, orbNames[i] + "_Inner", orbColors[i], 0.5f);
                sphereCtrl.InnerRenderer = orbInnerGO.GetComponent<MeshRenderer>();

                sphereControllers[i] = sphereCtrl;
            }

            // Wire visualizer references
            metaViz.CoreRenderer = coreOuterRenderer;
            metaViz.CoreInnerRenderer = coreInnerRenderer;
            metaViz.AuraTransform = auraGO.transform;
            metaViz.AuraRenderer = auraRenderer;
            metaViz.PulseRingTransform = pulseRingGO.transform;
            metaViz.PulseRingRenderer = pulseRingRenderer;
            metaViz.Spheres = sphereControllers;

            // ===== WIRE SIMULATION MANAGER REFERENCES =====

            simManager.CameraController = camController;
            simManager.GridRenderer = gridRenderer;
            simManager.UIOverlay = uiOverlay;
            simManager.BlockPlacementVFX = placementVFX;
            simManager.MatchManager = matchManager;
            simManager.ChaosManager = chaosManager;
            simManager.GameHUD = gameHUD;
            simManager.GhostBlockPool = ghostBlockPool;
            simManager.CameraShake = cameraShake;
            simManager.EarthquakeParticles = earthquakeParticles;
            simManager.MetaArchitectVisualizer = metaViz;

            // ===== DIRECTIONAL LIGHT =====

            GameObject lightGO = CreateGO("Directional Light");
            Light light = lightGO.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1.0f, 0.96f, 0.88f);
            light.intensity = 1.0f;
            lightGO.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            // ===== SAVE =====

            EditorUtility.SetDirty(simManager);
            EditorUtility.SetDirty(camController);
            EditorUtility.SetDirty(gridRenderer);
            EditorUtility.SetDirty(uiOverlay);
            EditorUtility.SetDirty(linucbDebugUI);
            EditorUtility.SetDirty(matchManager);
            EditorUtility.SetDirty(chaosManager);
            EditorUtility.SetDirty(gameHUD);
            EditorUtility.SetDirty(ghostBlockPool);
            EditorUtility.SetDirty(cameraShake);
            EditorUtility.SetDirty(earthquakeParticles);
            EditorUtility.SetDirty(metaViz);

            // Save scene
            EnsureDirectory("Assets/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);

            // Save all modified assets
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("Tower of Babel scene setup complete! Scene saved to " + ScenePath);
            Debug.Log("Scene hierarchy:");
            Debug.Log("  Simulation          — SimulationManager (Config → SimulationConfig)");
            Debug.Log("  Main Camera         — Camera + CameraController");
            Debug.Log("  Grid Renderer       — GridRenderer (Gizmos overlay)");
            Debug.Log("  UI Overlay          — UIOverlay (OnGUI HUD)");
            Debug.Log("  Debug Overlays      — ExperienceMapGizmos + LinUCBDebugUI");
            Debug.Log("  Block Placement VFX — BlockPlacementVFX (particle pool)");
            Debug.Log("  Match Manager       — MatchManager (timer + win/loss)");
            Debug.Log("  Chaos Manager       — ChaosManager (player input + block destruction)");
            Debug.Log("  Game HUD            — GameHUD (timer + entropy display)");
            Debug.Log("  Ghost Block Pool    — GhostBlockPool (earthquake falling block VFX)");
            Debug.Log("  Main Camera         + CameraShake (earthquake screen shake)");
            Debug.Log("  Earthquake Particles— EarthquakeParticles (dust ring + debris fragments)");
            Debug.Log("  AI Core Visualizer  — Sci-Fi Reactor (2-layer core + aura + pulse ring + 3×2-layer orbs)");
            Debug.Log("  Directional Light   — Light");
            Debug.Log("  Tests               — GridTests + LinUCBTests + ExperienceMapTests + AgentTests + BuildingTests");
            Debug.Log("");
            Debug.Log("Press Play to start the simulation.");

            Selection.activeGameObject = simulationGO;
        }

        // ===== HELPERS =====

        private static GameObject CreateGO(string name)
        {
            GameObject go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);
            return go;
        }

        private static T LoadOrCreateAsset<T>(string path, string menuName) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
            {
                return asset;
            }

            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            Debug.Log("Created ScriptableObject: " + path);
            return asset;
        }

        private static Material LoadOrCreateMaterial(string path, Color defaultColor)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;

            // Use URP Lit if available, fall back to Standard
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Standard");

            mat = new Material(shader);
            mat.color = defaultColor;
            mat.enableInstancing = true;

            AssetDatabase.CreateAsset(mat, path);
            Debug.Log("Created Material: " + path);
            return mat;
        }

        private static Mesh GetPrimitiveMesh(PrimitiveType type)
        {
            // Create temporary primitive, grab its mesh, destroy the object
            GameObject temp = GameObject.CreatePrimitive(type);
            Mesh mesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(temp);
            return mesh;
        }

        private static void ConfigureMaterialProperties(Material mat, float metallic, float smoothness, Color emissionColor)
        {
            mat.SetFloat("_Metallic", metallic);

            // Standard shader uses _Glossiness, URP uses _Smoothness
            if (mat.HasProperty("_Glossiness"))
                mat.SetFloat("_Glossiness", smoothness);
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", smoothness);

            if (emissionColor != Color.black)
            {
                mat.SetColor("_EmissionColor", emissionColor);
                mat.EnableKeyword("_EMISSION");
            }
        }

        private static void SetGridConfigDefaults(GridConfig config)
        {
            // Only set defaults if freshly created (Width==0 means uninitialized)
            if (config.Width != 0) return;

            config.Width = 64;
            config.Height = 64;
            config.LayerCount = 12;
            config.MasterSeed = 42;
            config.ObstacleDensity = 0.25f;
            config.RampDensity = 0.03f;
            config.PathBudgetPerFrame = 15;
            config.MaxNodesPerPath = 3000;
            config.HeuristicWeight = 1.2f;
            config.LayerTransitionPenalty = 10f;
            config.MetricsRingBufferSize = 300;
            EditorUtility.SetDirty(config);
        }

        // ===== SCI-FI REACTOR HELPERS (Sprint 5+6) =====

        /// <summary>
        /// Create outer core shell — transparent sphere with subtle white-gold emission.
        /// </summary>
        private static GameObject CreateReactorCoreShell(GameObject parent, string name)
        {
            GameObject go = CreatePrimitiveSphere(parent, name, 0.7f);
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            Material mat = CreateSciFiMaterial(transparent: true);

            // Semi-transparent dark base
            Color darkBase = new Color(0.05f, 0.05f, 0.06f, 0.3f);
            SetMaterialBaseColor(mat, darkBase);

            // Subtle white-gold emission
            Color coreEmission = new Color(1f, 0.95f, 0.7f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", coreEmission * 2f);

            mat.SetFloat("_Metallic", 0.9f);
            SetSmoothness(mat, 0.95f);

            renderer.sharedMaterial = mat;
            return go;
        }

        /// <summary>
        /// Create inner core — smaller bright emissive sphere.
        /// </summary>
        private static GameObject CreateReactorCoreInner(GameObject parent, string name)
        {
            GameObject go = CreatePrimitiveSphere(parent, name, 0.35f);
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            Material mat = CreateSciFiMaterial(transparent: false);

            Color brightBase = new Color(1f, 0.95f, 0.7f, 1f);
            SetMaterialBaseColor(mat, brightBase);

            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", brightBase * 3f);

            mat.SetFloat("_Metallic", 0.5f);
            SetSmoothness(mat, 0.8f);

            renderer.sharedMaterial = mat;
            return go;
        }

        /// <summary>
        /// Create aura billboard quad with procedural gradient texture.
        /// </summary>
        private static GameObject CreateAuraBillboard(GameObject parent, string name)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            go.transform.SetParent(parent.transform, false);
            go.transform.localScale = new Vector3(6f, 6f, 1f);
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);

            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.DestroyImmediate(collider);

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();

            // Create transparent unlit material for aura
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Unlit/Transparent");
            if (shader == null)
                shader = Shader.Find("Unlit/Color");

            Material mat = new Material(shader);

            // Set transparent + additive blending
            if (mat.HasProperty("_Surface"))
                mat.SetFloat("_Surface", 1f); // Transparent
            if (mat.HasProperty("_Blend"))
                mat.SetFloat("_Blend", 1f); // Additive
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            mat.SetInt("_ZWrite", 0);
            mat.renderQueue = 3000; // Transparent queue

            // Generate procedural gradient texture
            Color auraColor = new Color(1f, 0.95f, 0.7f);
            Texture2D auraTex = MetaArchitectVisualizer.GenerateAuraTexture(64, auraColor);
            mat.mainTexture = auraTex;
            if (mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", auraTex);

            Color baseColor = new Color(auraColor.r, auraColor.g, auraColor.b, 0.08f);
            SetMaterialBaseColor(mat, baseColor);

            renderer.sharedMaterial = mat;
            return go;
        }

        /// <summary>
        /// Create decision pulse ring — flattened cylinder, starts inactive.
        /// </summary>
        private static GameObject CreatePulseRing(GameObject parent, string name)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent.transform, false);
            go.transform.localScale = Vector3.zero; // Starts at zero, expanded by code
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);

            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.DestroyImmediate(collider);

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            Material mat = CreateSciFiMaterial(transparent: true);

            Color pulseBase = new Color(1f, 0.95f, 0.7f, 0f);
            SetMaterialBaseColor(mat, pulseBase);

            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", Color.black);

            mat.SetFloat("_Metallic", 0.3f);
            SetSmoothness(mat, 0.5f);

            renderer.sharedMaterial = mat;
            go.SetActive(false); // Starts inactive
            return go;
        }

        /// <summary>
        /// Create outer strategy orb shell — transparent sphere with subtle emission.
        /// </summary>
        private static GameObject CreateEnergyOrbShell(GameObject parent, string name,
            Color orbColor, float scale)
        {
            GameObject go = CreatePrimitiveSphere(parent, name, scale);
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            Material mat = CreateSciFiMaterial(transparent: true);

            // Semi-transparent dark tinted base
            Color darkBase = new Color(orbColor.r * 0.1f, orbColor.g * 0.1f, orbColor.b * 0.1f, 0.25f);
            SetMaterialBaseColor(mat, darkBase);

            // Subtle emission
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", orbColor * 0.5f);

            mat.SetFloat("_Metallic", 0.8f);
            SetSmoothness(mat, 0.9f);

            renderer.sharedMaterial = mat;
            return go;
        }

        /// <summary>
        /// Create inner strategy orb — smaller, bright emissive sphere (child of outer shell).
        /// </summary>
        private static GameObject CreateEnergyOrbInner(GameObject parent, string name,
            Color orbColor, float scale)
        {
            GameObject go = CreatePrimitiveSphere(parent, name, scale);
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            Material mat = CreateSciFiMaterial(transparent: false);

            // Bright base color
            Color brightBase = new Color(orbColor.r * 0.8f, orbColor.g * 0.8f, orbColor.b * 0.8f, 1f);
            SetMaterialBaseColor(mat, brightBase);

            // Strong emission
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", orbColor * 2f);

            mat.SetFloat("_Metallic", 0.5f);
            SetSmoothness(mat, 0.8f);

            renderer.sharedMaterial = mat;
            return go;
        }

        // ===== MATERIAL FACTORY HELPERS =====

        /// <summary>
        /// Create a URP-compatible sci-fi material (emissive, instanced).
        /// </summary>
        private static Material CreateSciFiMaterial(bool transparent = false)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Standard");

            Material mat = new Material(shader);
            mat.enableInstancing = true;

            if (transparent)
            {
                // Transparent surface
                if (mat.HasProperty("_Surface"))
                    mat.SetFloat("_Surface", 1f);

                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.renderQueue = 3000;
            }
            else
            {
                // Opaque surface
                if (mat.HasProperty("_Surface"))
                    mat.SetFloat("_Surface", 0f);
            }

            return mat;
        }

        /// <summary>
        /// Helper: create a primitive sphere, remove collider, register undo.
        /// </summary>
        private static GameObject CreatePrimitiveSphere(GameObject parent, string name, float scale)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent.transform, false);
            go.transform.localScale = new Vector3(scale, scale, scale);
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);

            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.DestroyImmediate(collider);

            return go;
        }

        /// <summary>
        /// Set base color on both URP (_BaseColor) and Built-in (color).
        /// </summary>
        private static void SetMaterialBaseColor(Material mat, Color color)
        {
            mat.color = color;
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", color);
        }

        /// <summary>
        /// Set smoothness on both URP (_Smoothness) and Built-in (_Glossiness).
        /// </summary>
        private static void SetSmoothness(Material mat, float value)
        {
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", value);
            if (mat.HasProperty("_Glossiness"))
                mat.SetFloat("_Glossiness", value);
        }

        private static void EnsureDirectory(string path)
        {
            if (!AssetDatabase.IsValidFolder(path))
            {
                string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
                string folder = System.IO.Path.GetFileName(path);
                AssetDatabase.CreateFolder(parent, folder);
            }
        }

        // ===== VALIDATE SCENE =====

        [MenuItem("Tools/Neural Architects/Validate Scene References")]
        public static void ValidateScene()
        {
            SimulationManager sim = Object.FindFirstObjectByType<SimulationManager>();
            if (sim == null)
            {
                Debug.LogError("VALIDATE: No SimulationManager found in scene!");
                return;
            }

            int issues = 0;

            if (sim.Config == null) { Debug.LogError("VALIDATE: SimulationManager.Config is null"); issues++; }
            else
            {
                if (sim.Config.GridConfig == null) { Debug.LogError("VALIDATE: SimulationConfig.GridConfig is null"); issues++; }
                if (sim.Config.AgentConfig == null) { Debug.LogError("VALIDATE: SimulationConfig.AgentConfig is null"); issues++; }
                if (sim.Config.BuildingConfig == null) { Debug.LogError("VALIDATE: SimulationConfig.BuildingConfig is null"); issues++; }
                if (sim.Config.VisualizationConfig == null) { Debug.LogError("VALIDATE: SimulationConfig.VisualizationConfig is null"); issues++; }
                if (sim.Config.ExperienceMapConfig == null) { Debug.LogWarning("VALIDATE: SimulationConfig.ExperienceMapConfig is null (Phase 2 disabled)"); }
                if (sim.Config.LinUCBConfig == null) { Debug.LogWarning("VALIDATE: SimulationConfig.LinUCBConfig is null (LinUCB disabled)"); }
                if (sim.Config.MetaArchitectConfig == null) { Debug.LogWarning("VALIDATE: SimulationConfig.MetaArchitectConfig is null (MetaArchitect disabled)"); }

                if (sim.Config.VisualizationConfig != null)
                {
                    if (sim.Config.VisualizationConfig.BlockMesh == null) { Debug.LogError("VALIDATE: VisualizationConfig.BlockMesh is null"); issues++; }
                    if (sim.Config.VisualizationConfig.BlockMaterial == null) { Debug.LogError("VALIDATE: VisualizationConfig.BlockMaterial is null"); issues++; }
                    if (sim.Config.VisualizationConfig.AgentMesh == null) { Debug.LogError("VALIDATE: VisualizationConfig.AgentMesh is null"); issues++; }
                    if (sim.Config.VisualizationConfig.AgentMaterial == null) { Debug.LogError("VALIDATE: VisualizationConfig.AgentMaterial is null"); issues++; }
                }
            }

            if (sim.CameraController == null) { Debug.LogError("VALIDATE: SimulationManager.CameraController is null"); issues++; }
            if (sim.GridRenderer == null) { Debug.LogError("VALIDATE: SimulationManager.GridRenderer is null"); issues++; }
            if (sim.UIOverlay == null) { Debug.LogError("VALIDATE: SimulationManager.UIOverlay is null"); issues++; }

            // Game systems (optional — warn only, game mode disabled if null)
            if (sim.MatchManager == null) { Debug.LogWarning("VALIDATE: SimulationManager.MatchManager is null (game mode disabled)"); }
            if (sim.ChaosManager == null) { Debug.LogWarning("VALIDATE: SimulationManager.ChaosManager is null (no player destruction)"); }
            if (sim.GameHUD == null) { Debug.LogWarning("VALIDATE: SimulationManager.GameHUD is null (no game UI)"); }
            if (sim.GhostBlockPool == null) { Debug.LogWarning("VALIDATE: SimulationManager.GhostBlockPool is null (no earthquake ghost block VFX)"); }
            if (sim.CameraShake == null) { Debug.LogWarning("VALIDATE: SimulationManager.CameraShake is null (no earthquake camera shake)"); }
            if (sim.EarthquakeParticles == null) { Debug.LogWarning("VALIDATE: SimulationManager.EarthquakeParticles is null (no earthquake dust/fragment particles)"); }
            if (sim.MetaArchitectVisualizer == null) { Debug.LogWarning("VALIDATE: SimulationManager.MetaArchitectVisualizer is null (no AI brain visualization)"); }

            if (issues == 0)
                Debug.Log("VALIDATE: All scene references OK!");
            else
                Debug.LogError("VALIDATE: " + issues + " issue(s) found. Fix them before pressing Play.");
        }
    }
}
#endif
