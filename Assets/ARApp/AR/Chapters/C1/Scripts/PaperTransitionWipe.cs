using System;
using System.Collections.Generic;
using UnityEngine;

namespace RungChuongVang
{
    /// <summary>
    /// Extracts the big purple 3D paper sheet from Chapter 1's Props (or uses a fallback paper),
    /// flies it OUT off the LEFT edge of the screen, turns around closer to the lens,
    /// and sweeps it back ACROSS the screen from LEFT to RIGHT (swapping Milo -> Toll Booth behind it)
    /// before gliding off the RIGHT edge.
    /// </summary>
    internal sealed class PaperTransitionWipe
    {
        private const float TotalDuration = 1.45f;
        private const float ExitLeftEnd = 0.30f;
        private const float TurnAroundEnd = 0.36f;
        private const float SwapTime = 0.58f;
        private const float CrossScreenEnd = 0.82f;

        private GameObject flyer;
        private Material flyerMaterial;
        private Mesh extractedPaperMesh;
        private Mesh remainingBooksMesh;
        private Camera activeCamera;
        private Vector3 startWorldPos;
        private Quaternion startWorldRot;
        private Vector3 startWorldScale;
        private Vector2 meshPlaneSize;
        private float elapsed;
        private bool swapped;
        private Action onMidpointSwap;
        private Action onComplete;

        /// <summary>
        /// Splits the big purple paper island (center.x > 0.02 in Books local space) off the Books mesh
        /// so the exact purple sheet detaches and flies away while the books stay in place until the swap.
        /// Falls back to fallbackPaper if extraction is not available.
        /// </summary>
        internal void Begin(Transform booksProp, Transform fallbackPaper, Camera camera, Action midpointSwap, Action complete)
        {
            Cancel();
            if (!camera)
            {
                midpointSwap?.Invoke();
                complete?.Invoke();
                return;
            }

            activeCamera = camera;
            onMidpointSwap = midpointSwap;
            onComplete = complete;
            elapsed = 0f;
            swapped = false;

            Mesh flyerMesh = null;
            Material sourceMaterial = null;

            if (booksProp && TryExtractPurplePaperFromBooks(booksProp, out extractedPaperMesh, out remainingBooksMesh,
                    out Vector3 localCentroid, out sourceMaterial))
            {
                var booksFilter = booksProp.GetComponent<MeshFilter>();
                if (booksFilter && remainingBooksMesh)
                    booksFilter.sharedMesh = remainingBooksMesh;

                flyerMesh = extractedPaperMesh;
                startWorldPos = booksProp.TransformPoint(localCentroid);
                startWorldRot = booksProp.rotation;
                startWorldScale = booksProp.lossyScale;
            }
            else if (fallbackPaper)
            {
                var mf = fallbackPaper.GetComponent<MeshFilter>();
                var mr = fallbackPaper.GetComponent<MeshRenderer>();
                if (mf && mf.sharedMesh && mr)
                {
                    flyerMesh = mf.sharedMesh;
                    sourceMaterial = mr.sharedMaterial;
                    startWorldPos = fallbackPaper.position;
                    startWorldRot = fallbackPaper.rotation;
                    startWorldScale = fallbackPaper.lossyScale;
                    mr.enabled = false;
                }
            }

            if (!flyerMesh)
            {
                midpointSwap?.Invoke();
                complete?.Invoke();
                return;
            }

            Bounds meshBounds = flyerMesh.bounds;
            meshPlaneSize = new Vector2(
                Mathf.Max(0.05f, meshBounds.size.x),
                Mathf.Max(0.05f, meshBounds.size.y));

            flyer = new GameObject("Chuyển cảnh giấy tím 3D");
            flyer.transform.SetPositionAndRotation(startWorldPos, startWorldRot);
            flyer.transform.localScale = startWorldScale;

            var copyFilter = flyer.AddComponent<MeshFilter>();
            copyFilter.sharedMesh = flyerMesh;
            var copyRenderer = flyer.AddComponent<MeshRenderer>();
            copyRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            copyRenderer.receiveShadows = false;

            if (sourceMaterial)
            {
                flyerMaterial = new Material(sourceMaterial);
                // Keep the purple paper richly lit while sweeping very close to the camera lens.
                if (flyerMaterial.HasProperty("_EmissionColor"))
                {
                    flyerMaterial.EnableKeyword("_EMISSION");
                    flyerMaterial.SetColor("_EmissionColor", new Color(0.24f, 0.14f, 0.24f, 1f));
                }
                copyRenderer.sharedMaterial = flyerMaterial;
            }
        }

        internal void Tick(float deltaTime)
        {
            if (!flyer) return;

            if (!activeCamera)
            {
                Finish();
                return;
            }

            elapsed = Mathf.Min(TotalDuration, elapsed + Mathf.Min(deltaTime, 0.05f));
            float t = elapsed / TotalDuration;

            // Perform the scene/camera swap BEFORE reading camera transform,
            // so the flying 3D paper is positioned in the post-swap camera frame with zero 1-frame jump.
            if (t >= SwapTime && !swapped)
            {
                swapped = true;
                onMidpointSwap?.Invoke();
                if (!activeCamera)
                {
                    Finish();
                    return;
                }
            }

            Transform camTf = activeCamera.transform;
            float depth = Mathf.Max(activeCamera.nearClipPlane * 6f, 0.095f);
            float frustumH = 2f * depth * Mathf.Tan(activeCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float frustumW = frustumH * Mathf.Max(0.35f, activeCamera.aspect);

            // Distance of starting sheet from camera so Phase 1 exits naturally at its real AR depth.
            Vector3 startCamLocal = camTf.InverseTransformPoint(startWorldPos);
            float startDepth = Mathf.Max(depth * 1.4f, startCamLocal.z);
            float startFrustumH = 2f * startDepth * Mathf.Tan(activeCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float startFrustumW = startFrustumH * Mathf.Max(0.35f, activeCamera.aspect);

            // Large enough to cover 100% of all corners (even tilted in tall portrait or 16:9) at center sweep.
            float coverW = frustumW * 3.10f;
            float coverH = frustumH * 3.10f;
            float planeScale = Mathf.Max(coverW / meshPlaneSize.x, coverH / meshPlaneSize.y);
            Vector3 sweepScale = new Vector3(
                planeScale,
                planeScale,
                Mathf.Min(planeScale * 0.10f, startWorldScale.z * 1.4f));
            Vector3 edgeScale = Vector3.Lerp(startWorldScale, sweepScale, 0.70f);

            // Waypoints in camera space:
            // 1. Lift & fly OUT off-screen to the LEFT
            Vector3 liftLeftCtrl = camTf.TransformPoint(new Vector3(
                Mathf.Min(startCamLocal.x - startFrustumW * 0.28f, -startFrustumW * 0.35f),
                startCamLocal.y + startFrustumH * 0.14f,
                startDepth * 0.92f));
            Vector3 offLeftFar = camTf.TransformPoint(new Vector3(
                -startFrustumW * 1.25f,
                startCamLocal.y + startFrustumH * 0.08f,
                startDepth * 0.85f));

            // 2. Turn around outside left edge at closer wipe depth
            Vector3 leftEntry = camTf.TransformPoint(new Vector3(-frustumW * 1.85f, -frustumH * 0.02f, depth * 1.12f));
            // 3. Sweep LEFT -> CENTER -> RIGHT across the screen
            Vector3 screenCenter = camTf.TransformPoint(new Vector3(0f, 0f, depth));
            Vector3 rightEdge = camTf.TransformPoint(new Vector3(frustumW * 1.85f, frustumH * 0.03f, depth * 1.12f));
            // 4. Exit smoothly off the RIGHT edge
            Vector3 exitRightCtrl = camTf.TransformPoint(new Vector3(frustumW * 2.55f, frustumH * 0.10f, depth * 1.40f));
            Vector3 exitRightFar = camTf.TransformPoint(new Vector3(frustumW * 3.45f, frustumH * 0.20f, depth * 1.80f));

            // Extracted paper lies on local XY plane with normal along local +Z -> align +Z toward camera.
            Quaternion faceCam = Quaternion.LookRotation(-camTf.forward, camTf.up);

            if (t <= ExitLeftEnd)
            {
                // Phase 1: Lift off from Milo's side and fly OUT past the LEFT edge of the screen.
                float u = Mathf.Clamp01(t / ExitLeftEnd);
                float ease = SmoothInOutQuad(u);
                Vector3 pos = QuadraticBezier(startWorldPos, liftLeftCtrl, offLeftFar, ease);
                Quaternion flyLeftRot = faceCam * Quaternion.Euler(14f, 36f, -22f);
                Quaternion rot = Quaternion.Slerp(startWorldRot, flyLeftRot, SmoothOutCubic(u));
                Vector3 scale = Vector3.Lerp(startWorldScale, startWorldScale * 1.18f, ease);

                flyer.transform.SetPositionAndRotation(pos, rot);
                flyer.transform.localScale = scale;
            }
            else if (t <= TurnAroundEnd)
            {
                // Phase 2: Loop smoothly just outside the left edge, banking forward to sweep back right.
                float u = Mathf.Clamp01((t - ExitLeftEnd) / (TurnAroundEnd - ExitLeftEnd));
                float ease = SmoothInOutSine(u);
                Vector3 turnCtrl = camTf.TransformPoint(new Vector3(-Mathf.Max(startFrustumW, frustumW) * 1.45f, 0f, Mathf.Lerp(startDepth, depth, 0.5f)));
                Vector3 pos = QuadraticBezier(offLeftFar, turnCtrl, leftEntry, ease);
                Quaternion fromRot = faceCam * Quaternion.Euler(14f, 36f, -22f);
                Quaternion toRot = faceCam * Quaternion.Euler(6f, 24f, -12f);
                Quaternion rot = Quaternion.Slerp(fromRot, toRot, ease);
                Vector3 scale = Vector3.Lerp(startWorldScale * 1.18f, edgeScale, ease);

                flyer.transform.SetPositionAndRotation(pos, rot);
                flyer.transform.localScale = scale;
            }
            else if (t <= CrossScreenEnd)
            {
                // Phase 3: Sweep back ACROSS the screen from LEFT -> RIGHT.
                float u = Mathf.Clamp01((t - TurnAroundEnd) / (CrossScreenEnd - TurnAroundEnd));
                float ease = SmoothInOutSine(u);

                Vector3 pos;
                if (ease <= 0.5f)
                {
                    float a = ease * 2f;
                    Vector3 arcIn = camTf.TransformPoint(new Vector3(-frustumW * 0.62f, -frustumH * 0.01f, depth * 0.98f));
                    pos = QuadraticBezier(leftEntry, arcIn, screenCenter, a);
                }
                else
                {
                    float b = (ease - 0.5f) * 2f;
                    Vector3 arcOut = camTf.TransformPoint(new Vector3(frustumW * 0.64f, frustumH * 0.02f, depth * 0.98f));
                    pos = QuadraticBezier(screenCenter, arcOut, rightEdge, b);
                }

                // Bank gracefully into the Left -> Right motion.
                float yaw = Mathf.Lerp(24f, -24f, ease);
                float roll = Mathf.Lerp(-12f, 14f, ease);
                float pitch = Mathf.Sin(ease * Mathf.PI) * 6f;
                Quaternion rot = faceCam * Quaternion.Euler(pitch, yaw, roll);

                float centerBell = Mathf.Sin(ease * Mathf.PI);
                Vector3 scale = Vector3.Lerp(edgeScale, sweepScale, Mathf.Clamp01(centerBell * 1.5f));

                flyer.transform.SetPositionAndRotation(pos, rot);
                flyer.transform.localScale = scale;
            }
            else
            {
                // Phase 4: Continue gliding off the RIGHT edge to reveal the toll booth game.
                float u = Mathf.Clamp01((t - CrossScreenEnd) / (1f - CrossScreenEnd));
                float ease = SmoothOutCubic(u);
                Vector3 pos = QuadraticBezier(rightEdge, exitRightCtrl, exitRightFar, ease);
                Quaternion rot = faceCam * Quaternion.Euler(
                    Mathf.Lerp(0f, -14f, ease),
                    Mathf.Lerp(-24f, -46f, ease),
                    Mathf.Lerp(14f, 28f, ease));
                Vector3 scale = Vector3.Lerp(edgeScale, edgeScale * 0.72f, ease);

                flyer.transform.SetPositionAndRotation(pos, rot);
                flyer.transform.localScale = scale;
            }

            if (t >= 1f) Finish();
        }

        internal void Cancel()
        {
            if (flyer)
            {
                UnityEngine.Object.Destroy(flyer);
                flyer = null;
            }
            if (flyerMaterial)
            {
                UnityEngine.Object.Destroy(flyerMaterial);
                flyerMaterial = null;
            }
            if (extractedPaperMesh)
            {
                UnityEngine.Object.Destroy(extractedPaperMesh);
                extractedPaperMesh = null;
            }
            activeCamera = null;
            onMidpointSwap = null;
            onComplete = null;
            swapped = false;
            elapsed = 0f;
        }

        internal void Dispose()
        {
            Cancel();
            if (remainingBooksMesh)
            {
                UnityEngine.Object.Destroy(remainingBooksMesh);
                remainingBooksMesh = null;
            }
        }

        private void Finish()
        {
            if (!swapped)
            {
                swapped = true;
                onMidpointSwap?.Invoke();
            }
            var done = onComplete;
            Cancel();
            done?.Invoke();
        }

        private static bool TryExtractPurplePaperFromBooks(
            Transform booksProp,
            out Mesh paperMesh,
            out Mesh booksRemainderMesh,
            out Vector3 centroidLocal,
            out Material material)
        {
            paperMesh = null;
            booksRemainderMesh = null;
            centroidLocal = Vector3.zero;
            material = null;

            var mf = booksProp.GetComponent<MeshFilter>();
            var mr = booksProp.GetComponent<MeshRenderer>();
            if (!mf || !mf.sharedMesh || !mr) return false;

            Mesh src = mf.sharedMesh;
            if (!src.isReadable) return false;

            Vector3[] verts = src.vertices;
            Vector3[] norms = src.normals;
            Vector2[] uvs = src.uv;
            int[] tris = src.triangles;
            int n = verts.Length;
            if (n == 0 || tris.Length == 0) return false;

            int[] parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;

            int Find(int x)
            {
                while (parent[x] != x)
                {
                    parent[x] = parent[parent[x]];
                    x = parent[x];
                }
                return x;
            }

            void Unite(int a, int b)
            {
                a = Find(a);
                b = Find(b);
                if (a != b) parent[a] = b;
            }

            for (int i = 0; i < tris.Length; i += 3)
            {
                Unite(tris[i], tris[i + 1]);
                Unite(tris[i + 1], tris[i + 2]);
            }
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                    if ((verts[i] - verts[j]).sqrMagnitude < 0.00001f)
                        Unite(i, j);

            var compBounds = new Dictionary<int, Bounds>();
            for (int i = 0; i < n; i++)
            {
                int r = Find(i);
                if (!compBounds.TryGetValue(r, out Bounds b))
                    compBounds[r] = new Bounds(verts[i], Vector3.zero);
                else
                {
                    b.Encapsulate(verts[i]);
                    compBounds[r] = b;
                }
            }

            // In Books local space, the big purple paper islands sit at center.x > 0.02 while books/yellow sheet sit at x < -0.05.
            var paperRoots = new HashSet<int>();
            Bounds purpleBounds = default;
            bool hasPurple = false;
            foreach (var kv in compBounds)
            {
                if (kv.Value.center.x > 0.02f)
                {
                    paperRoots.Add(kv.Key);
                    if (!hasPurple) { purpleBounds = kv.Value; hasPurple = true; }
                    else purpleBounds.Encapsulate(kv.Value);
                }
            }
            if (!hasPurple) return false;

            centroidLocal = purpleBounds.center;

            var paperTris = new List<int>();
            var keepTris = new List<int>();
            for (int i = 0; i < tris.Length; i += 3)
            {
                int r = Find(tris[i]);
                if (paperRoots.Contains(r))
                {
                    paperTris.Add(tris[i]);
                    paperTris.Add(tris[i + 1]);
                    paperTris.Add(tris[i + 2]);
                }
                else
                {
                    keepTris.Add(tris[i]);
                    keepTris.Add(tris[i + 1]);
                    keepTris.Add(tris[i + 2]);
                }
            }
            if (paperTris.Count == 0) return false;

            paperMesh = BuildSubMesh(verts, norms, uvs, paperTris, centroidLocal, "PurplePaperExtracted");
            booksRemainderMesh = keepTris.Count > 0
                ? BuildSubMesh(verts, norms, uvs, keepTris, Vector3.zero, "BooksWithoutPurplePaper")
                : null;
            material = mr.sharedMaterial;
            return true;
        }

        private static Mesh BuildSubMesh(Vector3[] srcVerts, Vector3[] srcNorms, Vector2[] srcUvs,
            List<int> srcTris, Vector3 offset, string name)
        {
            var remap = new Dictionary<int, int>();
            var outVerts = new List<Vector3>();
            var outNorms = new List<Vector3>();
            var outUvs = new List<Vector2>();
            var outTris = new int[srcTris.Count];

            bool hasNorms = srcNorms != null && srcNorms.Length == srcVerts.Length;
            bool hasUvs = srcUvs != null && srcUvs.Length == srcVerts.Length;

            for (int i = 0; i < srcTris.Count; i++)
            {
                int oldIdx = srcTris[i];
                if (!remap.TryGetValue(oldIdx, out int newIdx))
                {
                    newIdx = outVerts.Count;
                    remap[oldIdx] = newIdx;
                    outVerts.Add(srcVerts[oldIdx] - offset);
                    if (hasNorms) outNorms.Add(srcNorms[oldIdx]);
                    if (hasUvs) outUvs.Add(srcUvs[oldIdx]);
                }
                outTris[i] = newIdx;
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(outVerts);
            if (hasNorms) mesh.SetNormals(outNorms);
            if (hasUvs) mesh.SetUVs(0, outUvs);
            mesh.SetTriangles(outTris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 QuadraticBezier(Vector3 a, Vector3 b, Vector3 c, float t)
        {
            float inv = 1f - t;
            return inv * inv * a + 2f * inv * t * b + t * t * c;
        }

        private static float SmoothOutCubic(float t)
        {
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        private static float SmoothInOutQuad(float t) =>
            t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) * 0.5f;

        private static float SmoothInOutSine(float t) =>
            -(Mathf.Cos(Mathf.PI * t) - 1f) * 0.5f;
    }
}
