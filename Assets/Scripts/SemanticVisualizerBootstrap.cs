using UnityEngine;
using UnityEngine.SceneManagement;

public static class SemanticVisualizerBootstrap
{
    public static bool WasAutoCreatedThisScene { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureVisualizerExists()
    {
        WasAutoCreatedThisScene = false;

        // Only auto-create when a scene has no SemanticVisualizer at all.
        int existingVisualizerCount = Object.FindObjectsOfType<SemanticVisualizer>(true).Length;
        if (existingVisualizerCount > 0)
        {
            Debug.Log(
                $"SemanticVisualizer bootstrap: using scene-authored instance(s) in " +
                $"scene '{SceneManager.GetActiveScene().name}' (count={existingVisualizerCount}).");
            return;
        }

        GameObject bootstrap = new GameObject("Visualizer");
        bootstrap.AddComponent<SemanticVisualizer>();
        WasAutoCreatedThisScene = true;
        Debug.Log(
            $"SemanticVisualizer bootstrap: auto-created in scene " +
            $"'{SceneManager.GetActiveScene().name}'.");
    }
}
