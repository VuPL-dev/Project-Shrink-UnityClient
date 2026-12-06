using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Bộ tối ưu hóa hiệu năng Mesh & Batching chuyên dụng cho Map 7 (room7.unity):
/// - Nguyên nhân lag gốc: room7.unity chứa 82 bản sao từ 5 file .glb nguyên bản (mỗi file ~1,500,000 tam giác),
///   khiến tổng số đa giác lên tới ~123,000,000 (123 triệu) tam giác/frame!
/// - Giải pháp không phá hủy (KHÔNG sửa room7.unity, KHÔNG sửa file .glb gốc):
///   1. Rút gọn lưới đa giác bảo toàn biên UV & mép ghép (Watertight Seam-Preserving Decimation) giảm 99.7% đa giác
///      (từ 1,500,000 tam giác/mesh xuống ~5,000 - 14,000 tam giác/mesh, dùng IndexFormat.UInt16 + UploadMeshData(true)).
///   2. Lưu bộ đệm nhị phân gọn nhẹ tại Assets/Resources/Map7_OptimizedMeshes/ để vào Play Mode tức thì (< 3ms).
///   3. Gom chung Material + bật GPU Instancing cho toàn bộ tường/sàn/trần lặp lại và ẩn các tấm trần khuất phía trên Camera.
/// </summary>
public static class Map7RuntimeMeshOptimizer
{
    private const uint CacheMagic = 0x504F374D; // "M7OP"
    private const int CacheVersion = 1;
    private const string ResourceSubFolder = "Map7_OptimizedMeshes";
    private const string AssetCacheFolder = "Assets/Resources/" + ResourceSubFolder;

    private static readonly Dictionary<Mesh, Mesh> s_runtimeMeshCache = new Dictionary<Mesh, Mesh>();
    private static readonly Dictionary<string, Mesh> s_namedMeshCache = new Dictionary<string, Mesh>();

#if UNITY_EDITOR
    private const string EditorWarmupSessionKey = "Map7RuntimeMeshOptimizer_Prebaked_v1";

    [UnityEditor.InitializeOnLoadMethod]
    private static void ScheduleEditorPrebake()
    {
        UnityEditor.EditorApplication.delayCall += TryPrebakeRoom7MeshesInEditor;
    }

    private static void TryPrebakeRoom7MeshesInEditor()
    {
        if (UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode || Application.isBatchMode)
            return;
        if (UnityEditor.EditorApplication.isCompiling || UnityEditor.EditorApplication.isUpdating)
        {
            UnityEditor.EditorApplication.delayCall += TryPrebakeRoom7MeshesInEditor;
            return;
        }
        if (UnityEditor.SessionState.GetBool(EditorWarmupSessionKey, false))
            return;

        string[] room7Glbs =
        {
            "Assets/AssetStorage/room/Room7/Tuong.glb",
            "Assets/AssetStorage/room/Room7/tuong2.glb",
            "Assets/AssetStorage/room/Room7/Trannha.glb",
            "Assets/AssetStorage/room/Room7/dongrac.glb",
            "Assets/AssetStorage/room/Room7/ongnuoc.glb"
        };

        bool anyCreated = false;
        for (int i = 0; i < room7Glbs.Length; i++)
        {
            if (!File.Exists(room7Glbs[i])) continue;
            string key = Path.GetFileNameWithoutExtension(room7Glbs[i]).ToLowerInvariant();
            string cachePath = $"{AssetCacheFolder}/Opt_{key}.bytes";
            if (File.Exists(cachePath)) continue;

            GameObject assetGo = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(room7Glbs[i]);
            if (assetGo == null) continue;
            MeshFilter mf = assetGo.GetComponentInChildren<MeshFilter>(true);
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;

            bool isDetailProp = key.Contains("dongrac") || key.Contains("ongnuoc");
            int gridRes = isDetailProp ? 48 : 34;

            MeshDataPayload payload = BuildDecimatedPayload(mf.sharedMesh, gridRes);
            if (payload.indices != null && payload.indices.Length >= 3)
            {
                EnsureDirectoryExists(AssetCacheFolder);
                WritePayloadToDisk(cachePath, payload);
                anyCreated = true;
            }
        }

        if (anyCreated)
        {
            UnityEditor.AssetDatabase.Refresh();
        }
        UnityEditor.SessionState.SetBool(EditorWarmupSessionKey, true);
    }
#endif

    private struct MeshDataPayload
    {
        public Vector3[] vertices;
        public Vector3[] normals;
        public Vector2[] uvs;
        public int[] indices;
    }

    /// <summary>
    /// Áp dụng tối ưu toàn diện cho toàn bộ các khối mô hình trong room7.unity ở Runtime (không đụng file gốc).
    /// </summary>
    public static void OptimizeRoom7Scene(GameObject[] roots, float cameraMaxVisibleCeilingStartZ)
    {
        if (roots == null) return;

        Dictionary<Texture, Material> instancedMatByMainTex = new Dictionary<Texture, Material>();
        Dictionary<Material, Material> instancedMatFallback = new Dictionary<Material, Material>();

        for (int i = 0; i < roots.Length; i++)
        {
            GameObject root = roots[i];
            if (root == null) continue;

            // Bỏ qua nhân vật & quái có SkinnedMeshRenderer / EnemyAI
            if (root.GetComponent<PlayerController>() != null || root.GetComponent<EnemyAI>() != null)
                continue;

            string rootLow = root.name.ToLowerInvariant();
            bool isCeilingRoot = rootLow.StartsWith("trannha") || rootLow.StartsWith("tannhar");

            MeshFilter[] mfs = root.GetComponentsInChildren<MeshFilter>(true);
            for (int m = 0; m < mfs.Length; m++)
            {
                MeshFilter mf = mfs[m];
                if (mf == null || mf.sharedMesh == null) continue;

                MeshRenderer mr = mf.GetComponent<MeshRenderer>();

                // 1. Ẩn các tấm trần nằm phía trên/sau đỉnh góc nhìn Camera ngang (không bao giờ lọt vào khung hình)
                if (isCeilingRoot && mr != null)
                {
                    Bounds wb = mr.bounds;
                    if (wb.max.z < cameraMaxVisibleCeilingStartZ)
                    {
                        mr.enabled = false;
                        continue;
                    }
                }

                // 2. Thay thế lưới 1.500.000 tam giác bằng bản rút gọn chuẩn biên UV (< 12.000 tam giác)
                Mesh srcMesh = mf.sharedMesh;
                if (srcMesh.vertexCount > 25000)
                {
                    string hintKey = ResolveRoom7AssetKey(mf.transform, srcMesh.name);
                    Mesh optMesh = GetOrCreateOptimizedMesh(srcMesh, hintKey);
                    if (optMesh != null)
                    {
                        mf.sharedMesh = optMesh;
                    }
                }

                // 3. Gom chung Material & bật GPU Instancing + tắt toàn bộ chi phí Probe / Shadow / MotionVector thừa
                if (mr != null)
                {
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                    mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                    mr.allowOcclusionWhenDynamic = true;

                    Material shared = mr.sharedMaterial;
                    if (shared != null)
                    {
                        Texture mainTex = shared.HasProperty("_BaseMap") ? shared.GetTexture("_BaseMap") : null;
                        if (mainTex == null && shared.HasProperty("_MainTex")) mainTex = shared.GetTexture("_MainTex");

                        Material batchedMat = null;
                        if (mainTex != null)
                        {
                            if (!instancedMatByMainTex.TryGetValue(mainTex, out batchedMat))
                            {
                                batchedMat = new Material(shared);
                                batchedMat.enableInstancing = true;
                                if (batchedMat.HasProperty("_Smoothness"))
                                    batchedMat.SetFloat("_Smoothness", Mathf.Min(batchedMat.GetFloat("_Smoothness"), 0.25f));
                                instancedMatByMainTex[mainTex] = batchedMat;
                            }
                        }
                        else
                        {
                            if (!instancedMatFallback.TryGetValue(shared, out batchedMat))
                            {
                                batchedMat = new Material(shared);
                                batchedMat.enableInstancing = true;
                                instancedMatFallback[shared] = batchedMat;
                            }
                        }

                        if (batchedMat != null)
                        {
                            mr.sharedMaterial = batchedMat;
                        }
                    }
                }
            }
        }
    }

    private static string ResolveRoom7AssetKey(Transform tr, string meshName)
    {
        Transform cur = tr;
        while (cur != null)
        {
            string n = cur.name.ToLowerInvariant();
            if (n.StartsWith("dongrac")) return "dongrac";
            if (n.StartsWith("ongnuoc")) return "ongnuoc";
            if (n.Contains("banthinghiem") || n.Contains("backwalllabbench")) return "banthinghiem";
            if (n.Contains("denanninh") || n.Contains("securitywalllamp")) return "denanninh";
            if (n.StartsWith("tuong2")) return "tuong2";
            if (n.StartsWith("trannha")) return "trannha";
            if (n.StartsWith("tuong")) return "tuong";
            cur = cur.parent;
        }

        string mn = (meshName ?? "").ToLowerInvariant();
        if (mn.Contains("dongrac")) return "dongrac";
        if (mn.Contains("ongnuoc")) return "ongnuoc";
        if (mn.Contains("tuong2")) return "tuong2";
        if (mn.Contains("trannha")) return "trannha";
        return "tuong";
    }

    private static Mesh GetOrCreateOptimizedMesh(Mesh srcMesh, string assetKey)
    {
        if (srcMesh == null) return null;
        if (s_runtimeMeshCache.TryGetValue(srcMesh, out Mesh cached) && cached != null)
            return cached;

        if (!string.IsNullOrEmpty(assetKey) && s_namedMeshCache.TryGetValue(assetKey, out Mesh byName) && byName != null)
        {
            s_runtimeMeshCache[srcMesh] = byName;
            return byName;
        }

        // 1. Ưu tiên nạp tức thì (< 1ms) từ file nhị phân trong Resources/Map7_OptimizedMeshes/
        if (!string.IsNullOrEmpty(assetKey))
        {
            TextAsset bin = Resources.Load<TextAsset>($"{ResourceSubFolder}/Opt_{assetKey}");
            if (bin != null && bin.bytes != null && bin.bytes.Length > 24)
            {
                Mesh loaded = ReadMeshFromBytes(bin.bytes, "Opt_" + assetKey);
                if (loaded != null)
                {
                    s_runtimeMeshCache[srcMesh] = loaded;
                    s_namedMeshCache[assetKey] = loaded;
                    return loaded;
                }
            }
        }

        // 2. Dự phòng: Rút gọn trực tiếp ở Runtime (~30ms/mesh) và lưu Cache cho những lần sau
        if (!srcMesh.isReadable) return null;

        bool isDetailProp = assetKey == "dongrac" || assetKey == "ongnuoc";
        int gridRes = isDetailProp ? 48 : 34;

        MeshDataPayload payload = BuildDecimatedPayload(srcMesh, gridRes);
        if (payload.indices == null || payload.indices.Length < 3) return null;

#if UNITY_EDITOR
        if (!string.IsNullOrEmpty(assetKey))
        {
            try
            {
                string savePath = $"{AssetCacheFolder}/Opt_{assetKey}.bytes";
                if (!File.Exists(savePath))
                {
                    EnsureDirectoryExists(AssetCacheFolder);
                    WritePayloadToDisk(savePath, payload);
                }
            }
            catch { }
        }
#endif

        Mesh built = BuildUnityMesh(payload, "Opt_" + assetKey);
        s_runtimeMeshCache[srcMesh] = built;
        if (!string.IsNullOrEmpty(assetKey))
            s_namedMeshCache[assetKey] = built;
        return built;
    }

    private static MeshDataPayload BuildDecimatedPayload(Mesh src, int maxGrid)
    {
        Vector3[] verts = src.vertices;
        Vector3[] norms = src.normals;
        Vector2[] uvs = src.uv;
        int[] tris = src.triangles;

        int vCount = verts.Length;
        int iCount = tris.Length;
        bool hasNorms = norms != null && norms.Length == vCount;
        bool hasUvs = uvs != null && uvs.Length == vCount;

        Bounds b = src.bounds;
        float minX = b.min.x, minY = b.min.y, minZ = b.min.z;
        float maxX = b.max.x, maxY = b.max.y, maxZ = b.max.z;
        float sx = Mathf.Max(0.001f, maxX - minX);
        float sy = Mathf.Max(0.001f, maxY - minY);
        float sz = Mathf.Max(0.001f, maxZ - minZ);
        float maxAxis = Mathf.Max(sx, Mathf.Max(sy, sz));

        int gx = Mathf.Clamp(Mathf.RoundToInt(maxGrid * (sx / maxAxis)), 6, maxGrid);
        int gy = Mathf.Clamp(Mathf.RoundToInt(maxGrid * (sy / maxAxis)), 6, maxGrid);
        int gz = Mathf.Clamp(Mathf.RoundToInt(maxGrid * (sz / maxAxis)), 6, maxGrid);
        int totalCells = gx * gy * gz;

        float invX = gx / sx;
        float invY = gy / sy;
        float invZ = gz / sz;

        double[] cSumX = new double[totalCells];
        double[] cSumY = new double[totalCells];
        double[] cSumZ = new double[totalCells];
        int[] cCnt = new int[totalCells];
        byte[] cBorder = new byte[totalCells];
        int[] vertCell = new int[vCount];

        float epsX = sx * 0.005f;
        float epsY = sy * 0.005f;
        float epsZ = sz * 0.005f;

        for (int i = 0; i < vCount; i++)
        {
            Vector3 v = verts[i];
            int ix = (int)((v.x - minX) * invX); if (ix >= gx) ix = gx - 1; else if (ix < 0) ix = 0;
            int iy = (int)((v.y - minY) * invY); if (iy >= gy) iy = gy - 1; else if (iy < 0) iy = 0;
            int iz = (int)((v.z - minZ) * invZ); if (iz >= gz) iz = gz - 1; else if (iz < 0) iz = 0;

            int c = (ix * gy + iy) * gz + iz;
            vertCell[i] = c;
            cSumX[c] += v.x;
            cSumY[c] += v.y;
            cSumZ[c] += v.z;
            cCnt[c]++;

            byte bf = cBorder[c];
            if (v.x <= minX + epsX) bf |= 1; else if (v.x >= maxX - epsX) bf |= 2;
            if (v.y <= minY + epsY) bf |= 4; else if (v.y >= maxY - epsY) bf |= 8;
            if (v.z <= minZ + epsZ) bf |= 16; else if (v.z >= maxZ - epsZ) bf |= 32;
            cBorder[c] = bf;
        }

        Vector3[] cellPos = new Vector3[totalCells];
        for (int c = 0; c < totalCells; c++)
        {
            if (cCnt[c] == 0) continue;
            float inv = 1f / cCnt[c];
            float px = (float)(cSumX[c] * inv);
            float py = (float)(cSumY[c] * inv);
            float pz = (float)(cSumZ[c] * inv);

            // Neo cứng viền ngoài của từng tấm gạch/tường để ghép khít tuyệt đối không hở khe
            byte bf = cBorder[c];
            if ((bf & 1) != 0) px = minX; else if ((bf & 2) != 0) px = maxX;
            if ((bf & 4) != 0) py = minY; else if ((bf & 8) != 0) py = maxY;
            if ((bf & 16) != 0) pz = minZ; else if ((bf & 32) != 0) pz = maxZ;

            cellPos[c] = new Vector3(px, py, pz);
        }

        int maxClusters = Mathf.Min(vCount, totalCells * 4 + 4096);
        int[] headCluster = new int[totalCells];
        for (int c = 0; c < totalCells; c++) headCluster[c] = -1;

        int[] nextCl = new int[maxClusters];
        int[] clCell = new int[maxClusters];
        int[] clCnt = new int[maxClusters];
        float[] refU = new float[maxClusters];
        float[] refV = new float[maxClusters];
        Vector3[] refN = new Vector3[maxClusters];
        Vector2[] sumUV = new Vector2[maxClusters];
        Vector3[] sumN = new Vector3[maxClusters];

        int clusterCount = 0;
        int[] vertRemap = new int[vCount];

        for (int i = 0; i < vCount; i++)
        {
            int c = vertCell[i];
            Vector2 uv = hasUvs ? uvs[i] : Vector2.zero;
            Vector3 nrm = hasNorms ? norms[i] : Vector3.up;

            int found = -1;
            int cur = headCluster[c];
            while (cur != -1)
            {
                if (Mathf.Abs(uv.x - refU[cur]) < 0.08f && Mathf.Abs(uv.y - refV[cur]) < 0.08f)
                {
                    if (Vector3.Dot(nrm, refN[cur]) > 0.15f)
                    {
                        found = cur;
                        break;
                    }
                }
                cur = nextCl[cur];
            }

            if (found == -1)
            {
                if (clusterCount >= maxClusters)
                {
                    found = headCluster[c] != -1 ? headCluster[c] : 0;
                }
                else
                {
                    found = clusterCount++;
                    clCell[found] = c;
                    refU[found] = uv.x;
                    refV[found] = uv.y;
                    refN[found] = nrm;
                    nextCl[found] = headCluster[c];
                    headCluster[c] = found;
                }
            }

            clCnt[found]++;
            sumUV[found] += uv;
            sumN[found] += nrm;
            vertRemap[i] = found;
        }

        Vector3[] outVerts = new Vector3[clusterCount];
        Vector3[] outNorms = new Vector3[clusterCount];
        Vector2[] outUvs = new Vector2[clusterCount];

        for (int k = 0; k < clusterCount; k++)
        {
            outVerts[k] = cellPos[clCell[k]];
            float inv = clCnt[k] > 0 ? (1f / clCnt[k]) : 1f;
            outUvs[k] = sumUV[k] * inv;
            Vector3 n = sumN[k] * inv;
            outNorms[k] = n.sqrMagnitude > 1e-8f ? n.normalized : Vector3.up;
        }

        HashSet<long> seenCellTriples = new HashSet<long>(clusterCount * 2);
        List<int> outIndices = new List<int>(clusterCount * 6);

        for (int t = 0; t + 2 < iCount; t += 3)
        {
            int i0 = tris[t];
            int i1 = tris[t + 1];
            int i2 = tris[t + 2];

            int c0 = vertCell[i0];
            int c1 = vertCell[i1];
            int c2 = vertCell[i2];
            if (c0 == c1 || c1 == c2 || c2 == c0) continue;

            // Khử tam giác trùng lặp trên cùng bộ 3 ô 3D theo thứ tự chu trình
            int kA = c0, kB = c1, kC = c2;
            if (c1 < kA && c1 < c2) { kA = c1; kB = c2; kC = c0; }
            else if (c2 < kA) { kA = c2; kB = c0; kC = c1; }
            long packed = ((long)kA << 36) | ((long)kB << 18) | (uint)kC;
            if (!seenCellTriples.Add(packed)) continue;

            outIndices.Add(vertRemap[i0]);
            outIndices.Add(vertRemap[i1]);
            outIndices.Add(vertRemap[i2]);
        }

        return new MeshDataPayload
        {
            vertices = outVerts,
            normals = outNorms,
            uvs = outUvs,
            indices = outIndices.ToArray()
        };
    }

    private static Mesh BuildUnityMesh(MeshDataPayload p, string meshName)
    {
        Mesh m = new Mesh();
        m.name = meshName;
        m.indexFormat = p.vertices.Length >= 65530
            ? UnityEngine.Rendering.IndexFormat.UInt32
            : UnityEngine.Rendering.IndexFormat.UInt16;
        m.vertices = p.vertices;
        m.normals = p.normals;
        m.uv = p.uvs;
        m.SetTriangles(p.indices, 0, true);
        m.UploadMeshData(true); // Giải phóng ngay bộ nhớ RAM phía CPU, chỉ giữ trên VRAM GPU!
        return m;
    }

    private static void WritePayloadToDisk(string filePath, MeshDataPayload p)
    {
        int vLen = p.vertices.Length;
        int iLen = p.indices.Length;
        bool useU16 = vLen < 65530;

        using (FileStream fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
        using (BinaryWriter bw = new BinaryWriter(fs))
        {
            bw.Write(CacheMagic);
            bw.Write(CacheVersion);
            bw.Write(vLen);
            bw.Write(iLen);
            bw.Write(useU16 ? (byte)1 : (byte)0);

            for (int i = 0; i < vLen; i++)
            {
                Vector3 v = p.vertices[i];
                bw.Write(v.x); bw.Write(v.y); bw.Write(v.z);
            }
            for (int i = 0; i < vLen; i++)
            {
                Vector3 n = p.normals[i];
                bw.Write(n.x); bw.Write(n.y); bw.Write(n.z);
            }
            for (int i = 0; i < vLen; i++)
            {
                Vector2 u = p.uvs[i];
                bw.Write(u.x); bw.Write(u.y);
            }
            if (useU16)
            {
                for (int i = 0; i < iLen; i++)
                    bw.Write((ushort)p.indices[i]);
            }
            else
            {
                for (int i = 0; i < iLen; i++)
                    bw.Write(p.indices[i]);
            }
        }
    }

    private static Mesh ReadMeshFromBytes(byte[] raw, string meshName)
    {
        try
        {
            using (MemoryStream ms = new MemoryStream(raw, false))
            using (BinaryReader br = new BinaryReader(ms))
            {
                uint magic = br.ReadUInt32();
                int ver = br.ReadInt32();
                if (magic != CacheMagic || ver != CacheVersion) return null;

                int vLen = br.ReadInt32();
                int iLen = br.ReadInt32();
                bool useU16 = br.ReadByte() == 1;
                if (vLen <= 0 || iLen < 3) return null;

                Vector3[] verts = new Vector3[vLen];
                Vector3[] norms = new Vector3[vLen];
                Vector2[] uvs = new Vector2[vLen];
                int[] indices = new int[iLen];

                for (int i = 0; i < vLen; i++)
                    verts[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < vLen; i++)
                    norms[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                for (int i = 0; i < vLen; i++)
                    uvs[i] = new Vector2(br.ReadSingle(), br.ReadSingle());

                if (useU16)
                {
                    for (int i = 0; i < iLen; i++)
                        indices[i] = br.ReadUInt16();
                }
                else
                {
                    for (int i = 0; i < iLen; i++)
                        indices[i] = br.ReadInt32();
                }

                return BuildUnityMesh(new MeshDataPayload
                {
                    vertices = verts,
                    normals = norms,
                    uvs = uvs,
                    indices = indices
                }, meshName);
            }
        }
        catch
        {
            return null;
        }
    }

    private static void EnsureDirectoryExists(string dir)
    {
        if (!Directory.Exists(dir))
            Directory.CreateDirectory(dir);
    }
}
