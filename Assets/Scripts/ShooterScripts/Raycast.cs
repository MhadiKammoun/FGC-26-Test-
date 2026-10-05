using System;
using System.Collections.Generic;
using UnityEngine;

public class RaycastBundle : MonoBehaviour
{
    [Header("Boundary Constraint (Optional)")]
    [Tooltip("If assigned, hits outside this trigger collider are ignored. Leave empty for unrestricted raycasting.")]
    [SerializeField] private Collider boundaryTrigger;

    [Header("Bundle Geometry")]
    [Tooltip("Radius of the raycast cylinder.")]
    public float radius = 0.5f;

    [Tooltip("Maximum distance to check.")]
    public float maxDistance = 10f;

    [Tooltip("Distance between parallel rays.")]
    [Range(0.05f, 0.5f)]
    public float raySpacing = 0.15f;

    public LayerMask hitLayers = ~0;

    [Header("Targeting State")]
    public float distanceFromTarget;
    public bool isInteractable;
    public GameObject currentTarget;

    // Events to decouple outline/interaction logic
    public event Action<GameObject> OnTargetDetected;
    public event Action OnTargetLost;

    private readonly List<Vector2> diskSampleOffsets = new List<Vector2>();
    private MaterialPropertyBlock propBlock;
    private static readonly int OutlinePropId = Shader.PropertyToID("_Outline");

    private void Awake()
    {
        propBlock = new MaterialPropertyBlock();
        RebuildSampleGrid();
    }

    private void OnValidate()
    {
        RebuildSampleGrid();
    }

    private void Update()
    {
        GameObject bestTarget = null;
        float closestHitDistance = maxDistance;

        Vector3 right = transform.right;
        Vector3 up = transform.up;
        Vector3 forward = transform.forward;
        Vector3 origin = transform.position;

        int sampleCount = diskSampleOffsets.Count;

        for (int i = 0; i < sampleCount; i++)
        {
            Vector2 offset = diskSampleOffsets[i];
            Vector3 rayStart = origin + (right * offset.x) + (up * offset.y);

            if (Physics.Raycast(rayStart, forward, out RaycastHit hit, maxDistance, hitLayers, QueryTriggerInteraction.Ignore))
            {
                // If a boundary trigger is provided, enforce that the hit point lies within it
                if (boundaryTrigger != null && !IsInsideBoundary(hit.point))
                {
                    continue;
                }

                if (hit.collider.CompareTag("WildFire") && hit.distance < closestHitDistance)
                {
                    closestHitDistance = hit.distance;
                    bestTarget = hit.collider.gameObject;
                }
            }
        }

        EvaluateTargetChange(bestTarget, closestHitDistance);
    }

    private bool IsInsideBoundary(Vector3 worldPoint)
    {
        // 1. Fast AABB rejection test
        if (!boundaryTrigger.bounds.Contains(worldPoint))
        {
            return false;
        }

        // 2. Exact test for arbitrary collider shapes (Sphere, Box, Capsule, Convex Mesh)
        // If the point is inside or directly on the surface, ClosestPoint returns the exact point.
        Vector3 closest = boundaryTrigger.ClosestPoint(worldPoint);
        return (closest - worldPoint).sqrMagnitude < 0.0001f;
    }

    private void EvaluateTargetChange(GameObject newTarget, float distance)
    {
        if (newTarget == currentTarget)
        {
            if (currentTarget != null) distanceFromTarget = distance;
            return;
        }

        // Target changed or lost
        if (currentTarget != null)
        {
            SetOutline(currentTarget, 0f);
            OnTargetLost?.Invoke();
        }

        currentTarget = newTarget;

        if (currentTarget != null)
        {
            distanceFromTarget = distance;
            isInteractable = true;
            SetOutline(currentTarget, 1f);
            OnTargetDetected?.Invoke(currentTarget);
        }
        else
        {
            isInteractable = false;
            distanceFromTarget = 0f;
        }
    }

    private void SetOutline(GameObject obj, float state)
    {
        if (obj.TryGetComponent<Renderer>(out var rend))
        {
            rend.GetPropertyBlock(propBlock);
            propBlock.SetFloat(OutlinePropId, state);
            rend.SetPropertyBlock(propBlock);
        }
    }

    public void RebuildSampleGrid()
    {
        diskSampleOffsets.Clear();
        diskSampleOffsets.Add(Vector2.zero);

        int rings = Mathf.CeilToInt(radius / Mathf.Max(0.01f, raySpacing));
        for (int r = 1; r <= rings; r++)
        {
            float currentRadius = (radius / rings) * r;
            float circumference = 2f * Mathf.PI * currentRadius;
            int countOnRing = Mathf.Max(6, Mathf.RoundToInt(circumference / raySpacing));

            for (int i = 0; i < countOnRing; i++)
            {
                float angle = i * (2f * Mathf.PI / countOnRing);
                diskSampleOffsets.Add(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * currentRadius);
            }
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (diskSampleOffsets.Count == 0) RebuildSampleGrid();

        Gizmos.color = Color.cyan;
        for (int i = 0; i < diskSampleOffsets.Count; i++)
        {
            Vector3 originOffset = (transform.right * diskSampleOffsets[i].x) + (transform.up * diskSampleOffsets[i].y);
            Vector3 rayStart = transform.position + originOffset;
            Gizmos.DrawLine(rayStart, rayStart + transform.forward * maxDistance);
        }

        // Visualize assigned boundary in the Scene view
        if (boundaryTrigger != null)
        {
            Gizmos.color = new Color(1f, 0.92f, 0.016f, 0.35f);
            Gizmos.DrawWireCube(boundaryTrigger.bounds.center, boundaryTrigger.bounds.size);
        }
    }
}