using UnityEngine;

public class SubmarineWaypointMover : MonoBehaviour
{
    [Header("Waypoint Movement")]
    [Tooltip("Drag and drop your preset anchor/waypoint transforms here.")]
    [SerializeField] private Transform[] anchors;
    [SerializeField] private float speed = 5f;
    [SerializeField] private float reachThreshold = 0.2f;
    [SerializeField] private bool loopWaypoints = true;

    private int currentIndex = 0;
    private Transform subRoot;

    private void Start()
    {
        subRoot = transform.parent != null ? transform.parent : transform;
        // Snap to the first anchor on start
        if (anchors != null && anchors.Length > 0)
        {
            subRoot.position = anchors[0].position;
        }
    }
    
    private void FixedUpdate()
    {
        if (anchors == null || anchors.Length == 0) return;

        Transform targetAnchor = anchors[currentIndex];
        if (targetAnchor == null) return;

        Vector3 targetPos = targetAnchor.position;

        // Move towards the target anchor (rotation is untouched)
        subRoot.position = Vector3.MoveTowards(subRoot.position, targetPos, speed * Time.fixedDeltaTime);

        // Check if the submarine has reached the current anchor
        if (Vector3.Distance(subRoot.position, targetPos) <= reachThreshold)
        {
            if (currentIndex < anchors.Length - 1)
            {
                currentIndex++;
            }
            else if (loopWaypoints)
            {
                currentIndex = 0; // Loop back to the start
            }
        }
    }
}