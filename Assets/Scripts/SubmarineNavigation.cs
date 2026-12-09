using System;
using UnityEngine;

public class SubmarineNavigation : MonoBehaviour
{
    [Header("Movement Settings")]
    [SerializeField] private float acceleration = 15f;
    [SerializeField] private float maxSpeed = 10f;
    [SerializeField] private float turnSpeed = 5f;
    [SerializeField] private float waterDamping = 1.5f;
    [SerializeField] private float deadzoneRadius = 0.05f; // Zone morte au centre de l'écran

    [Header("Visual Feedback (Sur l'écran)")]
    [SerializeField] private LineRenderer trajectoryLine;
    [SerializeField] private Transform arrowHead;
    [SerializeField] private float surfaceOffset = 0.02f; // Légèrement devant la surface pour éviter le Z-fighting

    [SerializeField] private Transform playerPos;
    private Transform _subRoot;
    private Rigidbody _rb;
    private Vector3 _currentVelocity;

    // Direction normalisée (-1 à +1 sur X et Y) calculée depuis l'écran
    private Vector2 _thrustInput;
    private bool _hasCommand;

    [SerializeField] private Transform screenTransform;

    private void Awake()
    {
        _subRoot = transform.parent;
        _rb = _subRoot.GetComponent<Rigidbody>();
        _rb.isKinematic = true;
        _rb.interpolation = RigidbodyInterpolation.Interpolate;

        if (trajectoryLine != null)
        {
            trajectoryLine.useWorldSpace = false; // Reste collé à l'écran !
            trajectoryLine.positionCount = 2;
        }

        SetVisualsActive(false);
    }



    private void FixedUpdate()
    {
        if (_hasCommand)
        {
            // 1. Rotate left/right based on horizontal arrow position
            float turnAmount = _thrustInput.x * turnSpeed * Time.fixedDeltaTime;
            _rb.MoveRotation(_rb.rotation * Quaternion.Euler(0f, turnAmount, 0f));

            // 2. Move forward (proportional to total arrow pull) and up/down (vertical arrow position)
            float forwardPower = Mathf.Abs(_thrustInput.x) + Mathf.Max(0f, _thrustInput.y);
            Vector3 thrustDir = (_subRoot.forward * Mathf.Clamp01(forwardPower)) + (Vector3.up * _thrustInput.y);
            _currentVelocity += thrustDir * acceleration * Time.fixedDeltaTime;
        }

        _currentVelocity = Vector3.Lerp(_currentVelocity, Vector3.zero, waterDamping * Time.fixedDeltaTime);
        _currentVelocity = Vector3.ClampMagnitude(_currentVelocity, maxSpeed);

        if (_currentVelocity.sqrMagnitude > 0.0001f)
        {
            _rb.MovePosition(_rb.position + _currentVelocity * Time.fixedDeltaTime);
        }
    }

    // Calcule la direction par rapport au centre du cube écran et met à jour la flèche sur l'écran.

    public void UpdateScreenInput(RaycastHit hit)
{
    Transform screenTransform = hit.transform;

    // 1. Offset hit point slightly in front of the clicked face
    Vector3 frontHitWorld = hit.point + hit.normal * surfaceOffset;

    // 2. Find exact center of the clicked face in world space
    Plane facePlane = new Plane(hit.normal, frontHitWorld);
    Vector3 screenCenterWorld = facePlane.ClosestPointOnPlane(screenTransform.position);

    // 3. World vector from screen center to cursor hit
    Vector3 worldDirection = frontHitWorld - screenCenterWorld;

    // 4. Define the screen's 2D axes as seen by the player:
    // Up on screen = world up (projected onto the screen face)
    Vector3 screenUp = Vector3.ProjectOnPlane(Vector3.up, hit.normal).normalized;
    // Right on screen = perpendicular to normal and up (pointing to the player's right)
    Vector3 screenRight = Vector3.Cross(hit.normal, screenUp).normalized;

    // 5. Measure how far right/left (-1..1) and up/down (-1..1) the arrow is pointing
    // Divide by half the screen's world width/height (using collider bounds extents)
    Bounds bounds = hit.collider.bounds;
    float halfWidth = Mathf.Max(0.01f, Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(screenRight.x), Mathf.Abs(screenRight.y), Mathf.Abs(screenRight.z))));
    float halfHeight = Mathf.Max(0.01f, Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(screenUp.x), Mathf.Abs(screenUp.y), Mathf.Abs(screenUp.z))));

    float horizontalInput = Vector3.Dot(worldDirection, screenRight) / halfWidth; // -1 = Left, +1 = Right
    float verticalInput = Vector3.Dot(worldDirection, screenUp) / halfHeight;      // -1 = Down, +1 = Up

    Vector2 normalizedDir = Vector2.ClampMagnitude(new Vector2(horizontalInput, verticalInput), 1f);

    if (normalizedDir.magnitude < deadzoneRadius)
    {
        CancelNavigation();
        return;
    }

    _thrustInput = normalizedDir;
    _hasCommand = true;

    UpdateScreenVisuals(screenCenterWorld, frontHitWorld, hit.normal);
}

    public void CancelNavigation()
    {
        _hasCommand = false;
        _thrustInput = Vector2.zero;
        SetVisualsActive(false);
    }

    private void UpdateScreenVisuals(Vector3 startWorld, Vector3 endWorld, Vector3 faceNormal)
    {
        SetVisualsActive(true);

        if (trajectoryLine != null)
        {
            trajectoryLine.SetPosition(0, startWorld);
            trajectoryLine.SetPosition(1, endWorld);
        }

        if (arrowHead != null)
        {
            arrowHead.position = endWorld;

            // Align arrowHead flat against the screen face and point its right (+X) axis toward endWorld
            Vector3 dir = (endWorld - startWorld).normalized;
            if (dir.sqrMagnitude > 0.0001f)
            {
                // LookRotation points +Z along faceNormal and +Y along dir; rotate -90 on Z if your sprite points +X
                arrowHead.rotation = Quaternion.LookRotation(-faceNormal, dir) * Quaternion.Euler(0f, 0f, -90f);
            }
        }
    }

    private void SetVisualsActive(bool isActive)
    {
        if (trajectoryLine != null && trajectoryLine.enabled != isActive)
            trajectoryLine.enabled = isActive;

        if (arrowHead != null && arrowHead.gameObject.activeSelf != isActive)
            arrowHead.gameObject.SetActive(isActive);
    }

    public Transform GetPlayerPos()
    {
        return playerPos;
    }
    
    public Transform GetScreenTransform()
    {
        return screenTransform;
    }
}