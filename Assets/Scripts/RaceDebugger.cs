// RaceDebugger.cs
// Diagnostic tool for Algorithm Race - attach to GameManager
using UnityEngine;

/// <summary>
/// Diagnostic tool to verify all race components are set up correctly.
/// Press D in Play mode to run diagnostics.
/// </summary>
public class RaceDebugger : MonoBehaviour
{
    [Header("Press D in Play Mode to Run Diagnostics")]
    public bool autoRunOnStart = false;

    void Start()
    {
        if (autoRunOnStart)
        {
            Invoke(nameof(RunDiagnostics), 1f);
        }

        UnityEngine.Debug.Log("RaceDebugger ready. Press D to run diagnostics.");
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.D))
        {
            UnityEngine.Debug.Log("=== RUNNING DIAGNOSTICS (D pressed) ===");
            RunDiagnostics();
        }
    }

    void RunDiagnostics()
    {
        UnityEngine.Debug.Log("=== ALGORITHM RACE DIAGNOSTICS ===");

        CheckCameras();
        CheckGrids();
        CheckAgents();
        CheckPackages();

        UnityEngine.Debug.Log("=== DIAGNOSTICS COMPLETE ===");
    }

    void CheckCameras()
    {
        UnityEngine.Debug.Log("--- CAMERAS ---");

        Camera leftCam = GameObject.Find("LeftCamera")?.GetComponent<Camera>();
        Camera rightCam = GameObject.Find("RightCamera")?.GetComponent<Camera>();

        if (leftCam != null)
        {
            UnityEngine.Debug.Log($"✓ LeftCamera found");
            UnityEngine.Debug.Log($"  Position: {leftCam.transform.position}");
            UnityEngine.Debug.Log($"  Viewport: X={leftCam.rect.x}, Y={leftCam.rect.y}, W={leftCam.rect.width}, H={leftCam.rect.height}");

            if (leftCam.rect.width != 0.5f)
                UnityEngine.Debug.LogWarning("  ⚠️ Viewport width should be 0.5!");
        }
        else
        {
            UnityEngine.Debug.LogError("✗ LeftCamera NOT FOUND!");
        }

        if (rightCam != null)
        {
            UnityEngine.Debug.Log($"✓ RightCamera found");
            UnityEngine.Debug.Log($"  Position: {rightCam.transform.position}");
            UnityEngine.Debug.Log($"  Viewport: X={rightCam.rect.x}, Y={rightCam.rect.y}, W={rightCam.rect.width}, H={rightCam.rect.height}");

            if (rightCam.rect.x != 0.5f)
                UnityEngine.Debug.LogWarning("  ⚠️ Viewport X should be 0.5!");
            if (rightCam.rect.width != 0.5f)
                UnityEngine.Debug.LogWarning("  ⚠️ Viewport width should be 0.5!");
        }
        else
        {
            UnityEngine.Debug.LogError("✗ RightCamera NOT FOUND!");
        }
    }

    void CheckGrids()
    {
        UnityEngine.Debug.Log("--- GRIDS ---");

        DynamicGridController leftGrid = GameObject.Find("LeftGridManager")?.GetComponent<DynamicGridController>();
        DynamicGridController rightGrid = GameObject.Find("RightGridManager")?.GetComponent<DynamicGridController>();

        if (leftGrid != null)
        {
            UnityEngine.Debug.Log($"✓ LeftGrid found");
            UnityEngine.Debug.Log($"  Position: {leftGrid.transform.position}");
            UnityEngine.Debug.Log($"  Size: {leftGrid.width}x{leftGrid.height}");
            UnityEngine.Debug.Log($"  Stage: {leftGrid.CurrentStage}");
            UnityEngine.Debug.Log($"  Obstacle Density: {leftGrid.GetObstacleDensity():F2}");

            if (leftGrid.Grid == null)
                UnityEngine.Debug.LogError("  ✗ Grid array is NULL!");
            else
                UnityEngine.Debug.Log($"  Grid initialized: {leftGrid.Grid.GetLength(0)}x{leftGrid.Grid.GetLength(1)}");
        }
        else
        {
            UnityEngine.Debug.LogError("✗ LeftGrid NOT FOUND!");
        }

        if (rightGrid != null)
        {
            UnityEngine.Debug.Log($"✓ RightGrid found");
            UnityEngine.Debug.Log($"  Position: {rightGrid.transform.position}");
            UnityEngine.Debug.Log($"  Size: {rightGrid.width}x{rightGrid.height}");
            UnityEngine.Debug.Log($"  Stage: {rightGrid.CurrentStage}");
            UnityEngine.Debug.Log($"  Obstacle Density: {rightGrid.GetObstacleDensity():F2}");

            if (rightGrid.Grid == null)
                UnityEngine.Debug.LogError("  ✗ Grid array is NULL!");
        }
        else
        {
            UnityEngine.Debug.LogError("✗ RightGrid NOT FOUND!");
        }

        // Compare grids
        if (leftGrid != null && rightGrid != null)
        {
            if (leftGrid.width != rightGrid.width || leftGrid.height != rightGrid.height)
            {
                UnityEngine.Debug.LogError($"  ✗ Grid sizes don't match! Left: {leftGrid.width}x{leftGrid.height}, Right: {rightGrid.width}x{rightGrid.height}");
            }
            else
            {
                UnityEngine.Debug.Log($"  ✓ Grid sizes match: {leftGrid.width}x{leftGrid.height}");
            }

            // Check if layouts are identical
            if (leftGrid.Grid != null && rightGrid.Grid != null)
            {
                int differences = 0;
                for (int x = 0; x < leftGrid.width; x++)
                {
                    for (int y = 0; y < leftGrid.height; y++)
                    {
                        if (leftGrid.Grid[x, y] != rightGrid.Grid[x, y])
                            differences++;
                    }
                }

                if (differences == 0)
                {
                    UnityEngine.Debug.Log("  ✓ Grids are IDENTICAL!");
                }
                else
                {
                    UnityEngine.Debug.LogError($"  ✗ Grids have {differences} differences! Check shared seed!");
                }
            }
        }
    }

    void CheckAgents()
    {
        UnityEngine.Debug.Log("--- AGENTS ---");

        // Classic agents
        GameObject leftTeam = GameObject.Find("LeftTeam");
        if (leftTeam != null)
        {
            ClassicPathfinder[] classicAgents = leftTeam.GetComponentsInChildren<ClassicPathfinder>();
            UnityEngine.Debug.Log($"✓ Found {classicAgents.Length} Classic agents");

            foreach (var agent in classicAgents)
            {
                UnityEngine.Debug.Log($"  {agent.gameObject.name}: Position {agent.transform.position}");

                if (agent.gridController == null)
                    UnityEngine.Debug.LogError($"    ✗ {agent.gameObject.name}: Grid Controller reference MISSING!");
                else
                    UnityEngine.Debug.Log($"    ✓ Grid Controller: {agent.gridController.gameObject.name}");
            }
        }
        else
        {
            UnityEngine.Debug.LogError("✗ LeftTeam NOT FOUND!");
        }

        // Adaptive agents
        GameObject rightTeam = GameObject.Find("RightTeam");
        if (rightTeam != null)
        {
            PathfindingRaceAdapter[] adaptiveAgents = rightTeam.GetComponentsInChildren<PathfindingRaceAdapter>();
            UnityEngine.Debug.Log($"✓ Found {adaptiveAgents.Length} Adaptive agents");

            foreach (var agent in adaptiveAgents)
            {
                UnityEngine.Debug.Log($"  {agent.gameObject.name}: Position {agent.transform.position}");

                if (agent.gridController == null)
                    UnityEngine.Debug.LogError($"    ✗ {agent.gameObject.name}: Grid Controller reference MISSING!");
                else
                    UnityEngine.Debug.Log($"    ✓ Grid Controller: {agent.gridController.gameObject.name}");
            }
        }
        else
        {
            UnityEngine.Debug.LogError("✗ RightTeam NOT FOUND!");
        }
    }

    void CheckPackages()
    {
        UnityEngine.Debug.Log("--- PACKAGES ---");

        PackageSpawner spawner = FindFirstObjectByType<PackageSpawner>();

        if (spawner != null)
        {
            UnityEngine.Debug.Log($"✓ PackageSpawner found");
            UnityEngine.Debug.Log($"  Left Grid: {(spawner.leftGrid != null ? spawner.leftGrid.gameObject.name : "MISSING!")}");
            UnityEngine.Debug.Log($"  Right Grid: {(spawner.rightGrid != null ? spawner.rightGrid.gameObject.name : "MISSING!")}");
            UnityEngine.Debug.Log($"  Package Prefab: {(spawner.packagePrefab != null ? "Set" : "MISSING!")}");
            UnityEngine.Debug.Log($"  Total Packages: {spawner.totalPackages}");
            UnityEngine.Debug.Log($"  Packages Spawned: {spawner.PackagesSpawned}");
            UnityEngine.Debug.Log($"  Left Collected: {spawner.LeftPackagesCollected}");
            UnityEngine.Debug.Log($"  Right Collected: {spawner.RightPackagesCollected}");

            // Count packages in scene
            Package[] packages = FindObjectsByType<Package>(FindObjectsSortMode.None);
            UnityEngine.Debug.Log($"  Packages in scene: {packages.Length}");
        }
        else
        {
            UnityEngine.Debug.LogError("✗ PackageSpawner NOT FOUND!");
        }
    }

    void OnGUI()
    {
        GUIStyle style = new GUIStyle();
        style.normal.textColor = Color.white;
        style.fontSize = 14;
        style.fontStyle = FontStyle.Bold;

        GUI.Label(new Rect(10, Screen.height - 30, 300, 20),
            "Press D for Diagnostics | T/Y to test agents", style);
    }
}