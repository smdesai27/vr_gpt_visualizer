/*
 * SemanticVisualizer.cs — Block 2 Deliverable (2/19)
 * ====================================================
 * Reads viz_data.json from StreamingAssets and renders GPT-2's semantic space
 * as color-coded spheres in VR. The "bat" token appears at every layer,
 * connected by a line showing its trajectory through meaning-space.
 *
 * Setup:
 *   1. Place viz_data.json in Assets/StreamingAssets/
 *   2. Create an empty GameObject, attach this script.
 *   3. Assign the prefabs in the Inspector (or it will auto-create primitives).
 *   4. Build for Meta Quest 3 with Passthrough enabled.
 *   5. Validation: prefer Assets/Scenes/SampleScene, Play mode, Game tab Scale 1x.
 *
 * Dependencies: TextMeshPro (import via Package Manager)
 */

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using TMPro;
using UnityEngine.SceneManagement;

public class SemanticVisualizer : MonoBehaviour
{
    public enum FitMode
    {
        StrictRaw,
        RobustReadable
    }

    public enum CenterMode
    {
        Median,
        Mean,
        BoundingBox
    }

    public enum LineOutlierMode
    {
        Keep,
        Fade,
        Skip
    }

    [Header("Data")]
    [Tooltip("Filename in StreamingAssets")]
    public string jsonFilename = "viz_data.json";

    [Header("Sizing")]
    [Tooltip("Radius of anchor word spheres")]
    public float anchorRadius = 0.08f;

    [Tooltip("Radius of context token spheres")]
    public float contextRadius = 0.05f;

    [Tooltip("Radius of target trajectory spheres")]
    public float targetRadius = 0.06f;

    [Header("Cluster Colors")]
    public Color animalsColor = new Color(0.2f, 0.8f, 0.4f, 1f);   // Green
    public Color sportsColor  = new Color(0.9f, 0.3f, 0.2f, 1f);   // Red
    public Color toolsColor   = new Color(0.3f, 0.5f, 0.9f, 1f);   // Blue
    public Color contextColor = new Color(0.6f, 0.6f, 0.6f, 0.7f); // Gray
    public Color targetColor  = new Color(1f, 0.85f, 0.1f, 1f);    // Gold

    [Header("Trajectory Line")]
    public float lineWidth = 0.015f;
    public Color lineStartColor = new Color(0.9f, 0.3f, 0.2f, 1f);  // Red (Sports end)
    public Color lineEndColor   = new Color(0.2f, 0.8f, 0.4f, 1f);  // Green (Animals end)

    [Header("Labels")]
    public float labelFontSize = 0.4f;
    public float labelOffset = 0.12f; // Distance above sphere
    public bool useEmojiClusterLabels = false;

    [Header("Placement")]
    [Tooltip("Offset from the camera's initial forward position (meters)")]
    public Vector3 sceneOffset = new Vector3(0f, 0f, 2f);

    [Header("Spatial Layout")]
    [Tooltip("Legacy toggle. If false, behavior is StrictRaw regardless of fit mode.")]
    public bool autoFitToView = true;

    [Tooltip("Controls whether data is plotted in raw coordinates or robustly fitted for readability.")]
    public FitMode fitMode = FitMode.RobustReadable;

    [Tooltip("Include context token points in robust-fit center/scale calculation.")]
    public bool includeContextInFit = false;

    [Range(50f, 100f)]
    [Tooltip("Percentile radius used as robust fit reference (P90 by default).")]
    public float fitPercentile = 90f;

    [Tooltip("How to compute cloud center in robust-fit mode.")]
    public CenterMode centerMode = CenterMode.Median;

    [Tooltip("Approximate world-space radius (meters) of the fitted cloud.")]
    public float fitRadius = 1.4f;

    [Tooltip("Used when sceneOffset is zero so content still appears in front of the user.")]
    public float fallbackForwardDistance = 3.0f;

    [Header("View Framing")]
    [Tooltip("Frame all points (anchors + context + trajectory) so the full visualization stays in view.")]
    public bool frameAllPoints = true;

    [Tooltip("Automatically increase camera-forward offset to keep the full visualization in frame.")]
    public bool autoAdjustDistanceToFit = true;

    [Range(1.0f, 2.0f)]
    [Tooltip("Extra spacing multiplier used by framing distance and all-points fitting.")]
    public float framingPadding = 1.15f;

    [Header("Trajectory Outlier Handling")]
    public LineOutlierMode lineOutlierMode = LineOutlierMode.Fade;

    [Min(1f)]
    [Tooltip("A segment is treated as an outlier when length > medianLength * multiplier.")]
    public float outlierSegmentMultiplier = 3.0f;

    [Range(0.05f, 1.0f)]
    public float outlierFadeAlpha = 0.2f;

    [Range(0.05f, 1.0f)]
    public float outlierFadeWidthMultiplier = 0.35f;

    // ─── Internal ──────────────────────────────────────────────────────

    private VizData data;
    private Transform vizRoot;
    private Vector3 dataCenter = Vector3.zero;
    private float dataScale = 1f;
    private int fitReferencePointCount = 0;
    private float fitReferenceRadius = 0f;
    private int trajectoryOutlierSegmentCount = 0;
    private float trajectoryMedianSegmentLength = 0f;
    private float trajectoryOutlierThreshold = 0f;
    private int trajectoryRenderedSegments = 0;
    private Material sharedTrajectoryMaterial;
    private Vector3 renderOffset = Vector3.zero;
    private float renderedRadius = 0f;

    // ─── JSON Data Classes ─────────────────────────────────────────────

    [Serializable]
    public class VizData
    {
        public Metadata metadata;
        public List<AnchorPoint> anchors;
        public List<ContextToken> context_tokens;
        public List<TrajectoryPoint> target_trajectory;
    }

    [Serializable]
    public class Metadata
    {
        public string sentence;
        public string target_token;
        public int num_layers;
        public float spatial_scale;
    }

    [Serializable]
    public class AnchorPoint
    {
        public string word;
        public string cluster;
        public float x, y, z;
    }

    [Serializable]
    public class ContextToken
    {
        public string token;
        public float x, y, z;
    }

    [Serializable]
    public class TrajectoryPoint
    {
        public string token;
        public int layer;
        public float x, y, z;
    }

    // ─── Lifecycle ─────────────────────────────────────────────────────

    void Start()
    {
        string source = SemanticVisualizerBootstrap.WasAutoCreatedThisScene
            ? "bootstrap-created"
            : "scene-authored";
        Debug.Log(
            $"SemanticVisualizer startup: scene='{SceneManager.GetActiveScene().name}', source={source}.");
        Debug.LogWarning(
            "For accurate framing while debugging, use Play mode with Game tab Scale set to 1x.");

        StartCoroutine(LoadAndVisualize());
    }

    IEnumerator LoadAndVisualize()
    {
        // Load JSON
        string path = Path.Combine(Application.streamingAssetsPath, jsonFilename);
        string json;

        // On Android (Quest), StreamingAssets requires UnityWebRequest
        if (path.Contains("://") || path.Contains(":///"))
        {
            var request = UnityEngine.Networking.UnityWebRequest.Get(path);
            yield return request.SendWebRequest();

            if (request.result != UnityEngine.Networking.UnityWebRequest.Result.Success)
            {
                Debug.LogError($"Failed to load {path}: {request.error}");
                yield break;
            }
            json = request.downloadHandler.text;
        }
        else
        {
            if (!File.Exists(path))
            {
                Debug.LogError($"viz_data.json not found at {path}");
                yield break;
            }
            json = File.ReadAllText(path);
        }

        data = JsonUtility.FromJson<VizData>(json);
        if (data == null)
        {
            Debug.LogError("Failed to parse viz_data.json into VizData.");
            yield break;
        }

        if (data.anchors == null) data.anchors = new List<AnchorPoint>();
        if (data.context_tokens == null) data.context_tokens = new List<ContextToken>();
        if (data.target_trajectory == null) data.target_trajectory = new List<TrajectoryPoint>();

        Debug.Log($"Loaded viz_data: {data.anchors.Count} anchors, " +
                  $"{data.context_tokens.Count} context tokens, " +
                  $"{data.target_trajectory.Count} trajectory points");

        BuildVisualization();
    }

    // ─── Build the Scene ───────────────────────────────────────────────

    void BuildVisualization()
    {
        ComputeAutoFitTransform();

        Transform viewer = GetViewerTransform();
        if (viewer == null)
        {
            Debug.LogError("SemanticVisualizer could not find a camera to anchor visualization.");
            return;
        }

        Vector3 resolvedOffset = sceneOffset.sqrMagnitude < 0.0001f
            ? new Vector3(0f, 0f, fallbackForwardDistance)
            : sceneOffset;

        if (autoAdjustDistanceToFit)
        {
            float requiredDistance = ComputeRequiredCameraDistance(GetViewerCamera(viewer), renderedRadius);
            resolvedOffset.z = Mathf.Max(resolvedOffset.z, requiredDistance);
        }

        // Create root object, positioned in front of the user
        vizRoot = new GameObject("SemanticSpace").transform;
        vizRoot.position = viewer.position + viewer.TransformDirection(resolvedOffset);

        // 1. Spawn anchor word spheres
        foreach (var anchor in data.anchors)
        {
            Color c = GetClusterColor(anchor.cluster);
            Vector3 pos = MapPoint(anchor.x, anchor.y, anchor.z);
            SpawnSphere(pos, anchor.word, c, anchorRadius, vizRoot);
        }

        // 2. Spawn context token spheres
        foreach (var ctx in data.context_tokens)
        {
            Vector3 pos = MapPoint(ctx.x, ctx.y, ctx.z);
            SpawnSphere(pos, ctx.token, contextColor, contextRadius, vizRoot);
        }

        // 3. Spawn target trajectory spheres + line
        List<Vector3> trajectoryPositions = new List<Vector3>();
        for (int i = 0; i < data.target_trajectory.Count; i++)
        {
            var tp = data.target_trajectory[i];
            Vector3 pos = MapPoint(tp.x, tp.y, tp.z);
            trajectoryPositions.Add(vizRoot.TransformPoint(pos));

            // Lerp color from lineStartColor to lineEndColor across layers
            float t = data.target_trajectory.Count > 1
                ? (float)i / (data.target_trajectory.Count - 1)
                : 0f;
            Color sphereColor = Color.Lerp(lineStartColor, lineEndColor, t);

            string label = (i == 0) ? $"\"{tp.token}\" (Layer {tp.layer})"
                         : (i == data.target_trajectory.Count - 1) ? $"\"{tp.token}\" (Layer {tp.layer})"
                         : $"L{tp.layer}";

            SpawnSphere(pos, label, sphereColor, targetRadius, vizRoot);
        }

        // Draw trajectory line
        DrawTrajectoryLine(trajectoryPositions);

        // 4. Add cluster labels (large floating text at cluster centers)
        SpawnClusterLabel(GetClusterLabel("Animals"), ComputeClusterCenter("Animals"), animalsColor);
        SpawnClusterLabel(GetClusterLabel("Sports"), ComputeClusterCenter("Sports"), sportsColor);
        SpawnClusterLabel(GetClusterLabel("Tools"), ComputeClusterCenter("Tools"), toolsColor);

        // 5. Add sentence display
        SpawnSentenceLabel();

        Debug.Log(
            $"SemanticVisualizer fit summary: mode={GetEffectiveFitMode()}, frameAllPoints={frameAllPoints}, " +
            $"centerMode={centerMode}, fitPoints={fitReferencePointCount}, includeContextInFit={includeContextInFit}, " +
            $"fitPercentile={fitPercentile:F1}, referenceRadius={fitReferenceRadius:F3}, " +
            $"scale={dataScale:F4}, center={dataCenter}, renderOffset={renderOffset}, " +
            $"renderedRadius={renderedRadius:F3}, distanceOffsetZ={resolvedOffset.z:F3}");
        Debug.Log("Visualization built successfully.");
    }

    // ─── Sphere Factory ────────────────────────────────────────────────

    GameObject SpawnSphere(Vector3 localPos, string label, Color color, float radius, Transform parent)
    {
        // Create sphere
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = $"Node_{label}";
        sphere.transform.SetParent(parent);
        sphere.transform.localPosition = localPos;
        sphere.transform.localScale = Vector3.one * radius * 2f;

        // Material
        Renderer rend = sphere.GetComponent<Renderer>();
        Shader surfaceShader = Shader.Find("Universal Render Pipeline/Lit");
        if (surfaceShader == null)
            surfaceShader = Shader.Find("Standard");

        Material mat = new Material(surfaceShader);
        mat.color = color;
        // Make slightly emissive so they're visible against real-world background
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", color * 0.3f);
        rend.material = mat;

        // Remove collider (not needed for visualization)
        Destroy(sphere.GetComponent<Collider>());

        // Add floating label
        AddLabel(sphere.transform, label, color);

        return sphere;
    }

    void AddLabel(Transform target, string text, Color color)
    {
        GameObject labelObj = new GameObject($"Label_{text}");
        labelObj.transform.SetParent(target);
        labelObj.transform.localPosition = Vector3.up * (labelOffset / target.localScale.y);

        TextMeshPro tmp = labelObj.AddComponent<TextMeshPro>();
        tmp.text = text;
        tmp.fontSize = labelFontSize;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.enableAutoSizing = false;
        tmp.rectTransform.sizeDelta = new Vector2(1f, 0.3f);

        // Billboard: always face camera
        labelObj.AddComponent<BillboardLabel>();
    }

    // ─── Trajectory Line ───────────────────────────────────────────────

    void DrawTrajectoryLine(List<Vector3> positions)
    {
        if (positions == null || positions.Count < 2)
        {
            Debug.LogWarning("Not enough trajectory points to draw a line.");
            return;
        }

        List<float> segmentLengths = new List<float>(positions.Count - 1);
        for (int i = 0; i < positions.Count - 1; i++)
            segmentLengths.Add(Vector3.Distance(positions[i], positions[i + 1]));

        bool[] outlierSegments = DetectOutlierSegments(
            segmentLengths,
            out trajectoryMedianSegmentLength,
            out trajectoryOutlierThreshold,
            out trajectoryOutlierSegmentCount);

        trajectoryRenderedSegments = 0;
        int segmentCount = positions.Count - 1;

        for (int i = 0; i < segmentCount; i++)
        {
            bool isOutlier = outlierSegments[i];
            if (lineOutlierMode == LineOutlierMode.Skip && isOutlier)
                continue;

            float alpha = 1f;
            float widthMult = 1f;
            if (lineOutlierMode == LineOutlierMode.Fade && isOutlier)
            {
                alpha = outlierFadeAlpha;
                widthMult = outlierFadeWidthMultiplier;
            }

            float t0 = (float)i / segmentCount;
            float t1 = (float)(i + 1) / segmentCount;

            Color c0 = EvaluateTrajectoryColor(t0);
            Color c1 = EvaluateTrajectoryColor(t1);
            c0.a *= alpha;
            c1.a *= alpha;

            CreateTrajectorySegment(
                i,
                positions[i],
                positions[i + 1],
                c0,
                c1,
                lineWidth * widthMult);

            trajectoryRenderedSegments++;
        }

        Debug.Log(
            $"Trajectory summary: segments={segmentCount}, rendered={trajectoryRenderedSegments}, " +
            $"outliers={trajectoryOutlierSegmentCount}, mode={lineOutlierMode}, " +
            $"medianLen={trajectoryMedianSegmentLength:F3}, threshold={trajectoryOutlierThreshold:F3}");
    }

    void CreateTrajectorySegment(int index, Vector3 start, Vector3 end, Color startColor, Color endColor, float width)
    {
        GameObject lineObj = new GameObject($"TrajectorySegment_{index:D2}");
        lineObj.transform.SetParent(vizRoot);

        LineRenderer segment = lineObj.AddComponent<LineRenderer>();
        segment.positionCount = 2;
        segment.SetPosition(0, start);
        segment.SetPosition(1, end);
        segment.startWidth = width;
        segment.endWidth = width;
        segment.startColor = startColor;
        segment.endColor = endColor;
        segment.numCapVertices = 4;
        segment.material = GetTrajectoryMaterial();
    }

    Material GetTrajectoryMaterial()
    {
        if (sharedTrajectoryMaterial != null)
            return sharedTrajectoryMaterial;

        Shader lineShader = Shader.Find("Universal Render Pipeline/Unlit");
        if (lineShader == null)
            lineShader = Shader.Find("Unlit/Color");
        if (lineShader == null)
            lineShader = Shader.Find("Sprites/Default");

        sharedTrajectoryMaterial = new Material(lineShader);
        sharedTrajectoryMaterial.color = Color.white;
        return sharedTrajectoryMaterial;
    }

    bool[] DetectOutlierSegments(
        List<float> segmentLengths,
        out float medianLength,
        out float outlierThreshold,
        out int outlierCount)
    {
        int n = segmentLengths != null ? segmentLengths.Count : 0;
        bool[] isOutlier = new bool[n];
        outlierCount = 0;
        medianLength = 0f;
        outlierThreshold = float.PositiveInfinity;

        if (n == 0)
            return isOutlier;

        medianLength = ComputeMedian(segmentLengths);
        if (medianLength <= 0.0001f)
            return isOutlier;

        outlierThreshold = medianLength * Mathf.Max(1f, outlierSegmentMultiplier);
        for (int i = 0; i < n; i++)
        {
            if (segmentLengths[i] > outlierThreshold)
            {
                isOutlier[i] = true;
                outlierCount++;
            }
        }

        return isOutlier;
    }

    Color EvaluateTrajectoryColor(float t)
    {
        t = Mathf.Clamp01(t);
        if (t <= 0.5f)
            return Color.Lerp(lineStartColor, targetColor, t * 2f);

        return Color.Lerp(targetColor, lineEndColor, (t - 0.5f) * 2f);
    }

    // ─── Cluster Labels ────────────────────────────────────────────────

    Vector3 ComputeClusterCenter(string clusterName)
    {
        Vector3 sum = Vector3.zero;
        int count = 0;
        foreach (var a in data.anchors)
        {
            if (a.cluster == clusterName)
            {
                sum += MapPoint(a.x, a.y, a.z);
                count++;
            }
        }
        return (count > 0) ? sum / count + Vector3.up * 0.3f : Vector3.zero;
    }

    void SpawnClusterLabel(string text, Vector3 localPos, Color color)
    {
        GameObject labelObj = new GameObject($"ClusterLabel_{text}");
        labelObj.transform.SetParent(vizRoot);
        labelObj.transform.localPosition = localPos;

        TextMeshPro tmp = labelObj.AddComponent<TextMeshPro>();
        tmp.text = text;
        tmp.fontSize = 0.8f;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontStyle = FontStyles.Bold;
        tmp.rectTransform.sizeDelta = new Vector2(2f, 0.5f);

        labelObj.AddComponent<BillboardLabel>();
    }

    void SpawnSentenceLabel()
    {
        // Show the sentence floating above the scene
        Vector3 pos = Vector3.up * 2.0f;
        GameObject labelObj = new GameObject("SentenceLabel");
        labelObj.transform.SetParent(vizRoot);
        labelObj.transform.localPosition = pos;

        TextMeshPro tmp = labelObj.AddComponent<TextMeshPro>();
        tmp.text = $"\"{data.metadata.sentence}\"";
        tmp.fontSize = 1.0f;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontStyle = FontStyles.Italic;
        tmp.rectTransform.sizeDelta = new Vector2(4f, 0.5f);

        labelObj.AddComponent<BillboardLabel>();
    }

    // ─── Helpers ───────────────────────────────────────────────────────

    void ComputeAutoFitTransform()
    {
        dataCenter = Vector3.zero;
        dataScale = 1f;
        fitReferencePointCount = 0;
        fitReferenceRadius = 0f;
        renderOffset = Vector3.zero;
        renderedRadius = 0f;

        if (GetEffectiveFitMode() == FitMode.StrictRaw)
        {
            ComputeRenderGeometryStats();
            return;
        }

        List<Vector3> referencePoints = frameAllPoints
            ? BuildAllRawPoints()
            : BuildFitReferencePoints();
        fitReferencePointCount = referencePoints.Count;
        if (referencePoints.Count == 0)
        {
            Debug.LogWarning("No points available for robust fit. Falling back to raw coordinates.");
            ComputeRenderGeometryStats();
            return;
        }

        CenterMode effectiveCenterMode = frameAllPoints ? CenterMode.BoundingBox : centerMode;
        dataCenter = ComputeReferenceCenter(referencePoints, effectiveCenterMode);

        List<float> distances = new List<float>(referencePoints.Count);
        for (int i = 0; i < referencePoints.Count; i++)
            distances.Add(Vector3.Distance(referencePoints[i], dataCenter));

        if (frameAllPoints)
        {
            fitReferenceRadius = ComputePercentile(distances, 100f) * Mathf.Max(1f, framingPadding);
        }
        else
        {
            fitReferenceRadius = ComputePercentile(
                distances,
                Mathf.Clamp(fitPercentile, 50f, 100f));
        }

        if (fitReferenceRadius <= 0.0001f)
            fitReferenceRadius = ComputePercentile(distances, 100f);

        if (fitReferenceRadius > 0.0001f)
            dataScale = fitRadius / fitReferenceRadius;

        ComputeRenderGeometryStats();
    }

    List<Vector3> BuildFitReferencePoints()
    {
        List<Vector3> points = new List<Vector3>();

        foreach (var a in data.anchors)
            points.Add(new Vector3(a.x, a.y, a.z));

        foreach (var t in data.target_trajectory)
            points.Add(new Vector3(t.x, t.y, t.z));

        if (includeContextInFit)
        {
            foreach (var c in data.context_tokens)
                points.Add(new Vector3(c.x, c.y, c.z));
        }

        return points;
    }

    List<Vector3> BuildAllRawPoints()
    {
        List<Vector3> points = new List<Vector3>();

        foreach (var a in data.anchors)
            points.Add(new Vector3(a.x, a.y, a.z));

        foreach (var c in data.context_tokens)
            points.Add(new Vector3(c.x, c.y, c.z));

        foreach (var t in data.target_trajectory)
            points.Add(new Vector3(t.x, t.y, t.z));

        return points;
    }

    Vector3 ComputeReferenceCenter(List<Vector3> points, CenterMode mode)
    {
        if (points == null || points.Count == 0)
            return Vector3.zero;

        if (mode == CenterMode.BoundingBox)
        {
            Vector3 min = points[0];
            Vector3 max = points[0];
            for (int i = 1; i < points.Count; i++)
            {
                min = Vector3.Min(min, points[i]);
                max = Vector3.Max(max, points[i]);
            }

            return (min + max) * 0.5f;
        }

        List<float> xs = new List<float>(points.Count);
        List<float> ys = new List<float>(points.Count);
        List<float> zs = new List<float>(points.Count);
        for (int i = 0; i < points.Count; i++)
        {
            xs.Add(points[i].x);
            ys.Add(points[i].y);
            zs.Add(points[i].z);
        }

        if (mode == CenterMode.Mean)
            return new Vector3(ComputeMean(xs), ComputeMean(ys), ComputeMean(zs));

        return new Vector3(ComputeMedian(xs), ComputeMedian(ys), ComputeMedian(zs));
    }

    Vector3 MapPoint(float x, float y, float z)
    {
        return MapPointNoRenderOffset(x, y, z) - renderOffset;
    }

    Vector3 MapPointNoRenderOffset(float x, float y, float z)
    {
        Vector3 p = new Vector3(x, y, z);
        if (GetEffectiveFitMode() == FitMode.StrictRaw)
            return p;

        return (p - dataCenter) * dataScale;
    }

    FitMode GetEffectiveFitMode()
    {
        if (!autoFitToView)
            return FitMode.StrictRaw;

        return fitMode;
    }

    float ComputeMean(List<float> values)
    {
        if (values == null || values.Count == 0)
            return 0f;

        float sum = 0f;
        for (int i = 0; i < values.Count; i++)
            sum += values[i];

        return sum / values.Count;
    }

    float ComputeMedian(List<float> values)
    {
        if (values == null || values.Count == 0)
            return 0f;

        List<float> sorted = new List<float>(values);
        sorted.Sort();
        int mid = sorted.Count / 2;

        if ((sorted.Count % 2) == 0)
            return (sorted[mid - 1] + sorted[mid]) * 0.5f;

        return sorted[mid];
    }

    float ComputePercentile(List<float> values, float percentile)
    {
        if (values == null || values.Count == 0)
            return 0f;

        List<float> sorted = new List<float>(values);
        sorted.Sort();

        float p = Mathf.Clamp(percentile, 0f, 100f) / 100f;
        float index = p * (sorted.Count - 1);
        int lo = Mathf.FloorToInt(index);
        int hi = Mathf.CeilToInt(index);

        if (lo == hi)
            return sorted[lo];

        float t = index - lo;
        return Mathf.Lerp(sorted[lo], sorted[hi], t);
    }

    void ComputeRenderGeometryStats()
    {
        List<Vector3> mapped = new List<Vector3>();

        foreach (var a in data.anchors)
            mapped.Add(MapPointNoRenderOffset(a.x, a.y, a.z));

        foreach (var c in data.context_tokens)
            mapped.Add(MapPointNoRenderOffset(c.x, c.y, c.z));

        foreach (var t in data.target_trajectory)
            mapped.Add(MapPointNoRenderOffset(t.x, t.y, t.z));

        if (mapped.Count == 0)
        {
            renderOffset = Vector3.zero;
            renderedRadius = 0f;
            return;
        }

        Vector3 min = mapped[0];
        Vector3 max = mapped[0];
        for (int i = 1; i < mapped.Count; i++)
        {
            min = Vector3.Min(min, mapped[i]);
            max = Vector3.Max(max, mapped[i]);
        }

        // Center the rendered cloud around root for easier framing.
        renderOffset = (min + max) * 0.5f;

        renderedRadius = 0f;
        for (int i = 0; i < mapped.Count; i++)
            renderedRadius = Mathf.Max(renderedRadius, Vector3.Distance(mapped[i], renderOffset));
    }

    string GetClusterLabel(string cluster)
    {
        if (!useEmojiClusterLabels)
            return cluster;

        return cluster switch
        {
            "Animals" => "\U0001F985 Animals",
            "Sports" => "\u26BE Sports",
            "Tools" => "\U0001F527 Tools",
            _ => cluster
        };
    }

    Camera GetViewerCamera(Transform viewer)
    {
        if (viewer == null)
            return null;

        Camera cam = viewer.GetComponent<Camera>();
        if (cam != null)
            return cam;

        if (Camera.main != null)
            return Camera.main;

        return FindObjectOfType<Camera>();
    }

    float ComputeRequiredCameraDistance(Camera cam, float radius)
    {
        if (radius <= 0.0001f)
            return fallbackForwardDistance;
        if (cam == null)
            return Mathf.Max(fallbackForwardDistance, radius * 2.0f);

        float verticalHalfFovRad = Mathf.Deg2Rad * cam.fieldOfView * 0.5f;
        float horizontalHalfFovRad = Mathf.Atan(Mathf.Tan(verticalHalfFovRad) * cam.aspect);

        float verticalDistance = radius / Mathf.Max(0.0001f, Mathf.Tan(verticalHalfFovRad));
        float horizontalDistance = radius / Mathf.Max(0.0001f, Mathf.Tan(horizontalHalfFovRad));

        float required = Mathf.Max(verticalDistance, horizontalDistance) * Mathf.Max(1f, framingPadding);
        return Mathf.Max(fallbackForwardDistance, required);
    }

    Transform GetViewerTransform()
    {
        Camera cam = Camera.main;
        if (cam != null)
            return cam.transform;

        cam = FindObjectOfType<Camera>();
        if (cam != null)
        {
            Debug.LogWarning("No MainCamera found. Falling back to first available camera.");
            return cam.transform;
        }

        Debug.LogWarning("No camera found. Falling back to SemanticVisualizer transform.");
        return transform;
    }

    Color GetClusterColor(string cluster)
    {
        return cluster switch
        {
            "Animals" => animalsColor,
            "Sports"  => sportsColor,
            "Tools"   => toolsColor,
            _         => contextColor
        };
    }
}

// ─── Billboard Component ───────────────────────────────────────────────────
// Makes text labels always face the camera (essential for VR readability)

public class BillboardLabel : MonoBehaviour
{
    private Transform cam;

    void Start()
    {
        TryResolveCamera();
    }

    void LateUpdate()
    {
        if (cam == null)
            TryResolveCamera();

        if (cam == null)
            return;

        transform.LookAt(cam);
        transform.Rotate(0, 180, 0); // Flip so text isn't mirrored
    }

    void TryResolveCamera()
    {
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            cam = mainCam.transform;
            return;
        }

        Camera fallbackCam = FindObjectOfType<Camera>();
        if (fallbackCam != null)
            cam = fallbackCam.transform;
    }
}
