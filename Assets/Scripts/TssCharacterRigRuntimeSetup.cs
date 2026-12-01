using System.Collections.Generic;
using TMPro;
using UnityEngine;

[DefaultExecutionOrder(10000)]
public sealed class TssCharacterRigRuntimeSetup : MonoBehaviour
{
    private const int MaxTagNameLength = 14;
    private TextMeshPro shirtName;
    private TextMeshPro packName;
    private TssTrainingSession session;
    private SurfaceAttachment shirtAttachment;
    private SurfaceAttachment packAttachment;

    private void Awake()
    {
        var model = transform.Find("Survivalist_02Edited_Rigged");
        if (!model)
            return;

        var playerAnimator = GetComponent<Animator>();
        var modelAnimator = model.GetComponent<Animator>();
        if (playerAnimator && modelAnimator && modelAnimator.avatar)
        {
            playerAnimator.avatar = modelAnimator.avatar;
            playerAnimator.applyRootMotion = false;
            modelAnimator.enabled = false;
            playerAnimator.Rebind();
        }

        foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            renderer.updateWhenOffscreen = true;

        var shirt = FindChild(model, "SK_Military_Shirt3");
        var pack = FindChild(model, "SK_Military_Backpack1");
        var shirtTag = shirt?.Find("Nametag");
        var packTag = pack?.Find("NameTag_1");
        shirtName = shirtTag?.Find("Player Name")?.GetComponent<TextMeshPro>();
        packName = packTag?.Find("Player Name")?.GetComponent<TextMeshPro>();
        shirtAttachment = SurfaceAttachment.Create(shirt?.GetComponent<SkinnedMeshRenderer>(), shirtTag);
        packAttachment = SurfaceAttachment.Create(pack?.GetComponent<SkinnedMeshRenderer>(), packTag);
    }

    private void LateUpdate()
    {
        shirtAttachment?.Follow();
        packAttachment?.Follow();
    }

    private void Start()
    {
        session = TssTrainingSession.Instance;
        if (session)
        {
            session.StateChanged += RefreshName;
            RefreshName();
        }
    }

    private void OnDestroy()
    {
        if (session)
            session.StateChanged -= RefreshName;
        shirtAttachment?.Dispose();
        packAttachment?.Dispose();
    }

    private void RefreshName()
    {
        var studentId = session.StudentId ?? string.Empty;
        var separator = studentId.LastIndexOf('-');
        var name = (separator > 0 ? studentId.Substring(0, separator) : studentId).Trim();
        if (name.Length > MaxTagNameLength)
            name = name.Substring(0, MaxTagNameLength - 1) + "…";

        if (shirtName)
            shirtName.text = name;
        if (packName)
            packName.text = name;
    }

    private static Transform FindChild(Transform parent, string childName)
    {
        foreach (Transform child in parent)
        {
            if (child.name == childName)
                return child;

            var match = FindChild(child, childName);
            if (match)
                return match;
        }

        return null;
    }

    private sealed class SurfaceAttachment
    {
        private readonly SkinnedMeshRenderer skin;
        private readonly Transform tag;
        private readonly Mesh bakedMesh = new Mesh();
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly int a, b, c;
        private readonly Vector3 weights;
        private readonly Vector3 localOffset;
        private readonly Quaternion localRotation;

        private SurfaceAttachment(SkinnedMeshRenderer skin, Transform tag)
        {
            this.skin = skin;
            this.tag = tag;
            skin.BakeMesh(bakedMesh);
            bakedMesh.GetVertices(vertices);

            var triangles = bakedMesh.triangles;
            var point = skin.transform.InverseTransformPoint(tag.position);
            var bestDistance = float.MaxValue;
            var bestWeights = Vector3.zero;
            var bestIndex = -1;
            for (var i = 0; i < triangles.Length; i += 3)
            {
                var v0 = vertices[triangles[i]];
                var v1 = vertices[triangles[i + 1]];
                var v2 = vertices[triangles[i + 2]];
                if (Vector3.Cross(v1 - v0, v2 - v0).sqrMagnitude < 1e-12f)
                    continue;

                var barycentric = ClosestWeights(point, v0, v1, v2);
                var surface = v0 * barycentric.x + v1 * barycentric.y + v2 * barycentric.z;
                var distance = (surface - point).sqrMagnitude;
                if (distance >= bestDistance)
                    continue;

                bestDistance = distance;
                bestIndex = i;
                bestWeights = barycentric;
            }

            if (bestIndex < 0)
                return;

            a = triangles[bestIndex];
            b = triangles[bestIndex + 1];
            c = triangles[bestIndex + 2];
            weights = bestWeights;
            var frame = Frame(out var position);
            localOffset = Quaternion.Inverse(frame) * (tag.position - position);
            localRotation = Quaternion.Inverse(frame) * tag.rotation;
        }

        public static SurfaceAttachment Create(SkinnedMeshRenderer skin, Transform tag)
        {
            return skin && tag && skin.sharedMesh
                ? new SurfaceAttachment(skin, tag)
                : null;
        }

        public void Follow()
        {
            if (weights == Vector3.zero)
                return;

            skin.BakeMesh(bakedMesh);
            bakedMesh.GetVertices(vertices);
            var frame = Frame(out var position);
            tag.SetPositionAndRotation(position + frame * localOffset, frame * localRotation);
        }

        public void Dispose() => Object.Destroy(bakedMesh);

        private Quaternion Frame(out Vector3 position)
        {
            var v0 = skin.transform.TransformPoint(vertices[a]);
            var v1 = skin.transform.TransformPoint(vertices[b]);
            var v2 = skin.transform.TransformPoint(vertices[c]);
            position = v0 * weights.x + v1 * weights.y + v2 * weights.z;
            var right = (v1 - v0).normalized;
            var normal = Vector3.Cross(right, v2 - v0).normalized;
            return Quaternion.LookRotation(normal, Vector3.Cross(normal, right));
        }

        private static Vector3 ClosestWeights(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            var ab = b - a;
            var ac = c - a;
            var ap = p - a;
            var d1 = Vector3.Dot(ab, ap);
            var d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return new Vector3(1, 0, 0);

            var bp = p - b;
            var d3 = Vector3.Dot(ab, bp);
            var d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return new Vector3(0, 1, 0);
            var edgeAB = d1 * d4 - d3 * d2;
            if (edgeAB <= 0 && d1 >= 0 && d3 <= 0)
                return new Vector3(1 - d1 / (d1 - d3), d1 / (d1 - d3), 0);

            var cp = p - c;
            var d5 = Vector3.Dot(ab, cp);
            var d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return new Vector3(0, 0, 1);
            var edgeAC = d5 * d2 - d1 * d6;
            if (edgeAC <= 0 && d2 >= 0 && d6 <= 0)
                return new Vector3(1 - d2 / (d2 - d6), 0, d2 / (d2 - d6));

            var edgeBC = d3 * d6 - d5 * d4;
            if (edgeBC <= 0 && d4 >= d3 && d5 >= d6)
                return new Vector3(0, 1 - (d4 - d3) / (d4 - d3 + d5 - d6), (d4 - d3) / (d4 - d3 + d5 - d6));

            var denominator = 1 / (edgeBC + edgeAC + edgeAB);
            return new Vector3(edgeBC * denominator, edgeAC * denominator, edgeAB * denominator);
        }
    }
}
