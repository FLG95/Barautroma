using UnityEngine;

public class SubmarineNavigation : MonoBehaviour
{
    [Header("Movement Settings")]
    [SerializeField] private float speed = 10f;
    [SerializeField] private float turnSpeed = 1f;
    [SerializeField] private float stabilizedForce = 1f;
    [SerializeField] private float deadzoneRadius = 0.05f;

    [Header("Visual Feedback (Sur l'écran)")]
    [SerializeField] private LineRenderer trajectoryLine;
    [SerializeField] private Transform arrowHead;
    [SerializeField] private float surfaceOffset = 0.02f;
    [SerializeField] private Transform playerPos;
    [SerializeField] private Transform screenTransform;
    [SerializeField] private Transform playerCameraPos;
    [SerializeField] private Transform subOrientation;
    
    
    [Header("Throttle (Manette des gaz)")]
    [SerializeField] private Transform thrustLever;
    [SerializeField] private float throttleRate = 0.5f;         // Vitesse de remplissage de la jauge (0.5 = 2s pour aller à 100%)
    [SerializeField] private float throttleZeroSnapZone = 0.1f; // Zone morte autour de 0 où le levier revient à 0 au relâchement
    [SerializeField] private float maxLeverTravel = 0.2f;
    
    private float _forwardInput;     // Entrée brute du joueur (-1, 0, +1)
    private float _currentThrottle;  // Jauge mémorisée entre -1 (marche arrière max) et +1 (marche avant max)
    private Vector3 _initialLeverLocalPos;
    
    
    private Rigidbody _rb;

    private Vector2 _thrustInput;
    private bool _hasCommand;

    private Vector3 _localCenterFront;
    private Vector3 _localTargetFront;
    private Vector3 _localFaceNormal;
    private bool _hasCachedCenter;
    
    private Vector3 _tickLinearAccel;
    private Vector3 _tickAngularAccel;

    public Vector3 GetCurrentVelocity()
    {
        return _rb.linearVelocity;
    }

    public float GetCurrentTurnVelocity()
    {
        return _rb.angularVelocity.y * Mathf.Rad2Deg;
    }
    
    public Transform GetSubTransform()
    {
        return transform;
    }

    public Rigidbody GetSubRigidbody()
    {
        return _rb;
    }

    private void Awake()
    {
        _rb = transform.GetComponent<Rigidbody>();
        _rb.isKinematic = false;
        _rb.useGravity = false;
        _rb.interpolation = RigidbodyInterpolation.Interpolate;
        _rb.angularDamping = 2f;
        _rb.linearDamping = 0.5f;

        if (trajectoryLine != null)
        {
            trajectoryLine.useWorldSpace = true;
            trajectoryLine.positionCount = 2;
            trajectoryLine.enabled = true;
        }

        if (arrowHead != null)
            arrowHead.gameObject.SetActive(true);

        _initialLeverLocalPos = thrustLever.localPosition;
    }

    private void Start()
    {
        CacheAndResetCenter();
    }

    private void LateUpdate()
    {
        UpdateThrottle();
        if (!_hasCachedCenter) return;

        Vector3 worldStart = screenTransform.TransformPoint(_localCenterFront);
        Vector3 worldEnd = _hasCommand ? screenTransform.TransformPoint(_localTargetFront) : worldStart;
        Vector3 worldNormal = screenTransform.TransformDirection(_localFaceNormal).normalized;
        

        //corp de la flèche
        trajectoryLine.SetPosition(0, worldStart);
        trajectoryLine.SetPosition(1, worldEnd);
        trajectoryLine.transform.rotation = Quaternion.LookRotation(-worldNormal, screenTransform.up);
        trajectoryLine.SetPosition(0, worldStart);
        trajectoryLine.SetPosition(1, worldEnd);
        
        
        //Postion flèche
        arrowHead.position = worldEnd;
        Vector3 dir = (worldEnd - worldStart).normalized;
        Vector3 upDir = dir.sqrMagnitude > 0.0001f ? dir : screenTransform.up;
        arrowHead.rotation = Quaternion.LookRotation(-worldNormal, upDir) * Quaternion.Euler(0f, 0f, -90f);
        
        float arrowRadius = 0.015f; // Ajuste selon la taille de ton arrowHead
        Vector3 lineEnd = dir.magnitude > arrowRadius ? worldEnd - dir.normalized * arrowRadius : worldStart;

        trajectoryLine.SetPosition(0, worldStart);
        trajectoryLine.SetPosition(1, lineEnd);
        
    }

    private void FixedUpdate()
    {
        _tickLinearAccel = Vector3.zero;
        _tickAngularAccel = Vector3.zero;
        MoveSubmarine();
        MoveForwardSubmarine();
        StabilizeSubmarine();
        
        if (_rb.linearVelocity.magnitude > speed)
        {
            _rb.linearVelocity = _rb.linearVelocity.normalized * speed;
            _tickLinearAccel = Vector3.zero;
        }
    }

    public void MoveSubmarine()
    {
        if (!_hasCommand) return;

        // 1. Lacet (Yaw) : tourne à gauche / droite autour de la verticale monde
        Vector3 yawTorque = Vector3.up * (-_thrustInput.x * turnSpeed);
        _rb.AddTorque(yawTorque, ForceMode.Acceleration);
        _tickAngularAccel += yawTorque;

        // 2. Tangage (Pitch) : pique du nez / cabre autour de l'axe latéral LOCAL du sous-marin
        // (Remplace -subOrientation.right par -subOrientation.forward si l'avant de ton mesh est sur +X)
        Vector3 pitchAxis = -subOrientation.right;
        Vector3 pitchTorque = pitchAxis * (_thrustInput.y * turnSpeed);
        _rb.AddTorque(pitchTorque, ForceMode.Acceleration);
        _tickAngularAccel += pitchTorque;
    }

    public void StabilizeSubmarine()
    {
        Vector3 uprightTorque = Vector3.Cross(transform.up, Vector3.up) * stabilizedForce;
        _rb.AddTorque(uprightTorque, ForceMode.Acceleration);
        _tickAngularAccel += uprightTorque;
        
    }

    public void SetForwardInput(float forwardInput)
    {
        _forwardInput = forwardInput;
    }

    public void MoveForwardSubmarine()
    {
        Vector3 forwardForce = subOrientation.forward * (_currentThrottle * speed);
        _rb.AddForce(forwardForce, ForceMode.Acceleration);
        _tickLinearAccel += forwardForce;
    }
    
    private void UpdateThrottle()
    {
        if (Mathf.Abs(_forwardInput) > 0.01f)
        {
            // On appuie : la jauge monte ou descend progressivement et reste dans [-1, 1]
            _currentThrottle = Mathf.Clamp(_currentThrottle + _forwardInput * throttleRate * Time.deltaTime, -1f, 1f);
        }
        else
        {
            // On n'appuie pas : si la jauge est dans la zone proche de zéro, elle revient doucement à 0
            if (Mathf.Abs(_currentThrottle) <= throttleZeroSnapZone)
            {
                _currentThrottle = Mathf.MoveTowards(_currentThrottle, 0f, throttleRate * Time.deltaTime);
            }
            // Sinon, _currentThrottle garde sa valeur actuelle (effet manette des gaz !)
        }

        // Met à jour la position du levier 3D (change l'axe X/Z selon l'orientation de ton modèle)
        thrustLever.localPosition = _initialLeverLocalPos + new Vector3(-_currentThrottle * maxLeverTravel, 0f, 0f);
    }

    public void CacheAndResetCenter()
    {

        // 1. Centre réel du collider en espace monde (prend en compte BoxCollider.center)
        Vector3 worldBoxCenter = screenTransform.position;
        Vector3 scaledSize = screenTransform.lossyScale;

        if (screenTransform.TryGetComponent(out BoxCollider box))
        {
            worldBoxCenter = screenTransform.TransformPoint(box.center);
            scaledSize = Vector3.Scale(box.size, screenTransform.lossyScale);
        }

        // 2. Trouve la face tournée vers le joueur
        Vector3 referencePos = playerPos != null ? playerPos.position : (worldBoxCenter - screenTransform.forward);
        Vector3 toPlayer = (referencePos - worldBoxCenter).normalized;

        Vector3[] localAxes = { screenTransform.forward, -screenTransform.forward, screenTransform.right, -screenTransform.right, screenTransform.up, -screenTransform.up };
        Vector3 faceNormal = screenTransform.forward;
        float bestDot = -1f;
        foreach (Vector3 axis in localAxes)
        {
            float d = Vector3.Dot(axis, toPlayer);
            if (d > bestDot)
            {
                bestDot = d;
                faceNormal = axis;
            }
        }

        // 3. Calcule le point exact devant la face avant (+ surfaceOffset)
        Vector3 localNorm = screenTransform.InverseTransformDirection(faceNormal);
        float halfThickness = Mathf.Abs(Vector3.Dot(scaledSize * 0.5f, localNorm));
        Vector3 worldCenterFront = worldBoxCenter + faceNormal * (halfThickness + surfaceOffset);

        // 4. Stocke en repère local
        _localCenterFront = screenTransform.InverseTransformPoint(worldCenterFront);
        _localTargetFront = _localCenterFront;
        _localFaceNormal = localNorm.normalized;
        _hasCachedCenter = true;
    }
    
    public void UpdateScreenInputFromRay(Ray ray, float maxDistance)
{
    if (!_hasCachedCenter) CacheAndResetCenter();
    if (screenTransform == null) return;

    // 1. Position et normale VISUELLES actuelles de la face de l'écran (interpolées)
    Vector3 screenCenterWorld = screenTransform.TransformPoint(_localCenterFront);
    Vector3 worldNormal = screenTransform.TransformDirection(_localFaceNormal).normalized;

    // 2. Intersection mathématique exacte Rayon <-> Plan de l'écran
    Plane screenPlane = new Plane(worldNormal, screenCenterWorld);
    if (!screenPlane.Raycast(ray, out float enterDistance) || enterDistance > maxDistance)
        return;

    Vector3 frontHitWorld = ray.GetPoint(enterDistance);

    // 3. Vérifie que le curseur reste dans les limites rectangulaires de l'écran (optionnel : clamp sur les bords)
    Vector3 localHit = screenTransform.InverseTransformPoint(frontHitWorld);
    Vector3 deltaFromCenter = localHit - _localCenterFront;
    Vector3 projectedLocalDelta = Vector3.ProjectOnPlane(deltaFromCenter, _localFaceNormal);
    Vector3 exactLocalTarget = _localCenterFront + projectedLocalDelta;

    Vector3 worldDirection = screenTransform.TransformPoint(exactLocalTarget) - screenCenterWorld;

    Vector3 screenUp = Vector3.ProjectOnPlane(Vector3.up, worldNormal).normalized;
    Vector3 screenRight = Vector3.Cross(screenUp, worldNormal).normalized;

    // Récupère la taille réelle de l'écran depuis son BoxCollider
    Vector3 localRight = screenTransform.InverseTransformDirection(screenRight).normalized;
    Vector3 localUp = screenTransform.InverseTransformDirection(screenUp).normalized;

    float halfWidth = 0.5f;
    float halfHeight = 0.5f;
    if (screenTransform.TryGetComponent(out BoxCollider box))
    {
        Vector3 scaledSize = Vector3.Scale(box.size, screenTransform.lossyScale);
        halfWidth = Mathf.Max(0.01f, Vector3.Dot(scaledSize * 0.5f, new Vector3(Mathf.Abs(localRight.x), Mathf.Abs(localRight.y), Mathf.Abs(localRight.z))));
        halfHeight = Mathf.Max(0.01f, Vector3.Dot(scaledSize * 0.5f, new Vector3(Mathf.Abs(localUp.x), Mathf.Abs(localUp.y), Mathf.Abs(localUp.z))));
    }

    float horizontalInput = Vector3.Dot(worldDirection, screenRight) / halfWidth;
    float verticalInput = Vector3.Dot(worldDirection, screenUp) / halfHeight;

    // Si on clique complètement en dehors du cadre de l'écran, on ignore
    if (Mathf.Abs(horizontalInput) > 1.2f || Mathf.Abs(verticalInput) > 1.2f)
        return;

    Vector2 normalizedDir = Vector2.ClampMagnitude(new Vector2(horizontalInput, verticalInput), 1f);

    if (normalizedDir.magnitude < deadzoneRadius)
    {
        CancelNavigation();
        return;
    }

    _thrustInput = normalizedDir;
    _hasCommand = true;

    // 4. Recalcule le point exact clampé dans le cercle de commande, strictement sur le plan de l'écran
    Vector3 clampedWorldDir = (screenRight * (normalizedDir.x * halfWidth)) + (screenUp * (normalizedDir.y * halfHeight));
    _localTargetFront = screenTransform.InverseTransformPoint(screenCenterWorld + clampedWorldDir);
}
    
    
    public void CancelNavigation()
    {
        _hasCommand = false;
        _thrustInput = Vector2.zero;
        _currentThrottle = 0f;
        _localTargetFront = _localCenterFront;
    }

    public Transform GetPlayerPos()
    {
        return playerPos;
    }

    public Transform GetScreenTransform()
    {
        return screenTransform;
    }
    
    public Vector3 GetPredictedLinearVelocity(float dt)
    {
        // Reproduction exacte de l'intégration PhysX (accélération + damping)
        Vector3 vel = _rb.linearVelocity + _tickLinearAccel * dt;
        vel *= Mathf.Clamp01(1f - _rb.linearDamping * dt);
        return vel;
    }
    
    public Vector3 GetPredictedAngularVelocity(float dt)
    {
        Vector3 angVel = _rb.angularVelocity + _tickAngularAccel * dt;
        angVel *= Mathf.Clamp01(1f - _rb.angularDamping * dt);
        return angVel;
    }
    
    
}