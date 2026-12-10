using UnityEngine;

/// <summary>
/// Phòng bẫy laser (room7): 4 tia laser đỏ rà soát người chơi.
/// - Tự tính kích thước phòng từ sàn (sannha*) và trần (trannha*) nên không cần chỉnh tay.
/// - Tường dài đối diện camera được chia thành 4 dải liền kề, mỗi dải 1 tia.
/// - Mỗi tia: 1 đầu gắn cố định trên TRẦN NHÀ, đầu còn lại bay tự do trong không gian 3D của dải (trái/phải, lên/xuống, tới/lui).
/// - Người chơi chạm tia sẽ bị trừ máu (PlayerHealth.TakeDamage).
/// </summary>
public class LaserTrapRoom : MonoBehaviour
{
    [Header("1. Số Liệu Laser")]
    public int laserCount = 4;
    public float sweepSpeed = 0.5f;
    public float damage = 10f;
    public float hitRadius = 0.08f;
    [Tooltip("Mức độ đầu tia tự do bay phủ hết vùng của nó (1 = sát biên vùng)")]
    [Range(0.2f, 1f)] public float zoneFill = 0.9f;
    [Tooltip("Đầu tự do của tia được bay sâu vào phòng bao nhiêu so với độ sâu phòng (tính từ tường gắn laser)")]
    [Range(0.2f, 1f)] public float depthRange = 0.7f;

    [Header("2. Giao Diện")]
    public Color laserColor = new Color(1f, 0.05f, 0.05f, 1f);
    [Tooltip("Độ dày tia, 0 = tự tính theo chiều cao phòng")]
    public float beamWidth = 0f;

    [Header("3. Kích Thước Phòng (0 = tự tính)")]
    [Tooltip("Chỉ đặt laser trong phần phòng mà Main Camera nhìn thấy khi Play")]
    public bool fitToCamera = true;
    [Tooltip("Chừa lề khung hình (0..0.3) để tia không sát mép màn hình")]
    [Range(0f, 0.3f)] public float viewMargin = 0.08f;
    public bool autoFitRoom = true;
    public Vector3 manualCenter = Vector3.zero;
    public Vector3 manualSize = new Vector3(4f, 1.5f, 4f);

    private class Laser
    {
        public Transform root;
        public LineRenderer core, glow;
        public Vector3 zoneMin, zoneMax;   // hộp 3D của vùng mà đầu tự do được phép bay trong đó
        public Vector3 anchorPos;          // điểm gắn cố định trên tường
        public Transform anchorNode, endNode;
        public float height, phase, speedMul;
        public Vector3 a, b;
    }

    private Laser[] lasers;
    private Vector3 min, max;
    private PlayerHealth player;
    private Material mat;

    void Start()
    {
        ComputeRoomBounds();
        if (fitToCamera) FitBoundsToCamera();
        BuildLasers();
    }

    /// <summary>
    /// Thu nhỏ vùng đặt laser về phần phòng mà Main Camera thật sự nhìn thấy,
    /// để cả 4 tia (mỗi vùng 1 tia) đều nằm trong khung hình khi Play.
    /// </summary>
    void FitBoundsToCamera()
    {
        Camera cam = Camera.main;
        if (cam == null) cam = FindAnyObjectByType<Camera>();
        if (cam == null) return;

        const int nx = 16, ny = 6, nz = 16;
        bool any = false;
        Bounds vis = new Bounds();
        for (int ix = 0; ix < nx; ix++)
        for (int iy = 0; iy < ny; iy++)
        for (int iz = 0; iz < nz; iz++)
        {
            Vector3 p = new Vector3(
                Mathf.Lerp(min.x, max.x, ix / (float)(nx - 1)),
                Mathf.Lerp(min.y, max.y, iy / (float)(ny - 1)),
                Mathf.Lerp(min.z, max.z, iz / (float)(nz - 1)));
            Vector3 v = cam.WorldToViewportPoint(p);
            if (v.z <= 0f || v.x < viewMargin || v.x > 1f - viewMargin || v.y < viewMargin || v.y > 1f - viewMargin) continue;
            if (!any) { vis = new Bounds(p, Vector3.zero); any = true; } else vis.Encapsulate(p);
        }

        if (!any)
        {
            Debug.LogWarning("[LaserTrapRoom] Camera không nhìn thấy phòng, giữ nguyên vùng laser theo kích thước phòng.");
            return;
        }

        min = Vector3.Max(min, vis.min);
        max = Vector3.Min(max, vis.max);
    }

    void ComputeRoomBounds()
    {
        if (!autoFitRoom)
        {
            min = manualCenter - manualSize * 0.5f;
            max = manualCenter + manualSize * 0.5f;
            return;
        }

        bool hasFloor = false, hasCeil = false, hasAll = false;
        Bounds floor = new Bounds(), ceil = new Bounds(), all = new Bounds();

        foreach (Renderer r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (r is LineRenderer || r is ParticleSystemRenderer) continue;
            string n = r.transform.root.name.ToLowerInvariant();
            if (n.StartsWith("sannha")) { Enc(ref floor, ref hasFloor, r.bounds); }
            else if (n.StartsWith("trannha")) { Enc(ref ceil, ref hasCeil, r.bounds); }
            if (n.StartsWith("sannha") || n.StartsWith("trannha") || n.StartsWith("tuong") || n.StartsWith("tannhar"))
                Enc(ref all, ref hasAll, r.bounds);
        }

        if (!hasAll)
        {
            min = transform.position - new Vector3(2, 0, 2);
            max = transform.position + new Vector3(2, 1.5f, 2);
            return;
        }

        min = all.min; max = all.max;
        if (hasFloor) { min.x = floor.min.x; max.x = floor.max.x; min.z = floor.min.z; max.z = floor.max.z; min.y = floor.max.y; }
        if (hasCeil) max.y = Mathf.Max(ceil.min.y, min.y + 0.5f);
        if (max.y - min.y < 0.3f) max.y = min.y + 1.5f;
    }

    static void Enc(ref Bounds b, ref bool has, Bounds o)
    {
        if (!has) { b = o; has = true; } else b.Encapsulate(o);
    }

    void BuildLasers()
    {
        Shader sh = Shader.Find("Sprites/Default");
        mat = new Material(sh);

        float h = max.y - min.y;
        float w = beamWidth > 0f ? beamWidth : Mathf.Max(0.004f, h * 0.012f);

        lasers = new Laser[laserCount];
        float[] heights = { 0.30f, 0.65f, 0.40f, 0.75f };

        // Chọn tường dài đối diện camera làm tường gắn laser
        Camera cam = Camera.main;
        if (cam == null) cam = FindAnyObjectByType<Camera>();
        Vector3 fwd = cam != null ? cam.transform.forward : Vector3.forward;
        bool wallOnZ = Mathf.Abs(fwd.z) >= Mathf.Abs(fwd.x);
        float wallSign = (wallOnZ ? fwd.z : fwd.x) >= 0f ? 1f : -1f;
        for (int i = 0; i < laserCount; i++)
        {
            Laser l = new Laser();
            GameObject go = new GameObject("Laser_" + (i + 1));
            go.transform.SetParent(transform, false);
            l.root = go.transform;
            // Chia tường dài thành 4 dải liền kề (mỗi vùng 1 tia). Toàn bộ đầu cố định gắn trên cùng 1 tường (tường đối diện camera).
            float inset = 0.03f;
            Vector3 lo = min + new Vector3(inset, 0, inset);
            Vector3 hi = max - new Vector3(inset, 0, inset);

            float tLo = wallOnZ ? lo.x : lo.z, tHi = wallOnZ ? hi.x : hi.z;     // trục dọc theo tường
            float dLo = wallOnZ ? lo.z : lo.x, dHi = wallOnZ ? hi.z : hi.x;     // trục độ sâu (vuông góc tường)
            float s0 = Mathf.Lerp(tLo, tHi, i / (float)laserCount);
            float s1 = Mathf.Lerp(tLo, tHi, (i + 1) / (float)laserCount);
            float wallD = wallSign > 0 ? dHi : dLo;
            float inD = wallD - wallSign * (dHi - dLo) * depthRange;           // mép trong của vùng (xa tường)
            float d0 = Mathf.Min(wallD, inD), d1 = Mathf.Max(wallD, inD);

            l.zoneMin = wallOnZ ? new Vector3(s0, min.y + h * 0.08f, d0) : new Vector3(d0, min.y + h * 0.08f, s0);
            l.zoneMax = wallOnZ ? new Vector3(s1, max.y - h * 0.08f, d1) : new Vector3(d1, max.y - h * 0.08f, s1);

            // Đầu cố định gắn trên TRẦN NHÀ, phía trên giữa mỗi dải (hơi lệch về phía tường dài cho dễ nhìn)
            float sc = (s0 + s1) * 0.5f;
            float anchorD = wallD - wallSign * (dHi - dLo) * 0.2f;
            l.height = max.y;
            l.anchorPos = wallOnZ ? new Vector3(sc, max.y, anchorD) : new Vector3(anchorD, max.y, sc);

            l.anchorNode = MakeNode(go.transform, "Emitter", w * 6f);
            l.endNode = MakeNode(go.transform, "Tip", w * 4f);
            l.phase = i * 1.7f;
            l.speedMul = 0.8f + 0.25f * i;

            l.glow = MakeLine(go.transform, "Glow", w * 5f, new Color(laserColor.r, laserColor.g, laserColor.b, 0.25f), 0);
            l.core = MakeLine(go.transform, "Core", w, Color.Lerp(laserColor, Color.white, 0.5f), 1);
            lasers[i] = l;
        }
    }

    Transform MakeNode(Transform parent, string name, float size)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = name;
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localScale = Vector3.one * size;
        Renderer r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go.transform;
    }

    LineRenderer MakeLine(Transform parent, string name, float width, Color c, int order)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = mat;
        lr.positionCount = 2;
        lr.useWorldSpace = true;
        lr.startWidth = lr.endWidth = width;
        lr.startColor = lr.endColor = c;
        lr.sortingOrder = order;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.alignment = LineAlignment.View;
        return lr;
    }

    void Update()
    {
        if (lasers == null) return;

        float inset = 0.03f;
        Vector3 lo = min + new Vector3(inset, 0, inset);
        Vector3 hi = max - new Vector3(inset, 0, inset);

        float time = Time.time * sweepSpeed;
        foreach (Laser l in lasers)
        {
            // Đầu A: gắn cố định trên tường (đã tính lúc khởi tạo).
            l.a = l.anchorPos;

            // Đầu B: bay tự do trong không gian 3D của vùng mình (trái/phải, lên/xuống, tới/lui).
            Vector3 c = (l.zoneMin + l.zoneMax) * 0.5f;
            Vector3 half = (l.zoneMax - l.zoneMin) * 0.5f * zoneFill;
            float s = time * l.speedMul + l.phase;
            l.b = new Vector3(
                c.x + half.x * Mathf.Sin(s * 1.00f),
                c.y + half.y * Mathf.Sin(s * 1.37f + 1.3f),
                c.z + half.z * Mathf.Sin(s * 0.83f + 2.1f));

            l.anchorNode.position = l.a;
            l.endNode.position = l.b;

            l.core.SetPosition(0, l.a); l.core.SetPosition(1, l.b);
            l.glow.SetPosition(0, l.a); l.glow.SetPosition(1, l.b);
        }

        CheckHitPlayer();
    }

    void CheckHitPlayer()
    {
        if (player == null) player = FindAnyObjectByType<PlayerHealth>();
        if (player == null || player.IsDead) return;

        Vector3 p = player.transform.position;
        float bodyH = Mathf.Max(0.2f, (max.y - min.y) * 0.5f);

        foreach (Laser l in lasers)
        {
            // Kiểm tra khoảng cách 3D từ tia tới 3 điểm trên thân người chơi (chân, giữa, đầu)
            Vector3 ab = l.b - l.a;
            float len2 = Mathf.Max(ab.sqrMagnitude, 1e-6f);
            for (int k = 0; k < 3; k++)
            {
                Vector3 q = p + Vector3.up * (bodyH * 0.5f * k);
                float s = Mathf.Clamp01(Vector3.Dot(q - l.a, ab) / len2);
                if (Vector3.Distance(q, l.a + ab * s) <= hitRadius)
                {
                    GameAudioManager.PlayLaserZap();
                    player.TakeDamage(damage);
                    return;
                }
            }
        }
    }

    void OnDrawGizmosSelected()
    {
        if (lasers == null) return;
        Gizmos.color = Color.red;
        foreach (Laser l in lasers) Gizmos.DrawLine(l.a, l.b);
    }
}
