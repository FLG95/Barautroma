using UnityEngine;

public class SubmarineNavigation : MonoBehaviour
{
    [Header("Movement Settings")] [SerializeField]
    private float horizontalSpeed = 10f;

    [SerializeField] private float verticalSpeed = 5f;
    [SerializeField] private float turnSpeed = 1f;
    [SerializeField] private float deadzoneRadius = 0.05f;

    [Header("Visual Feedback (Sur l'écran)")] [SerializeField]
    private LineRenderer trajectoryLine;

    [SerializeField] private Transform arrowHead;
    [SerializeField] private float surfaceOffset = 0.02f;
    [SerializeField] private Transform playerPos;
    [SerializeField] private Transform screenTransform;
    [SerializeField] private Transform playerCameraPos;
    [SerializeField] private Transform subOrientation;

    [Header("Stabilisation")]
    [SerializeField] private float stabilizedForce = 5f;
    [SerializeField] private float uprightDamping = 2f;
    [SerializeField] private float idleVelocityDeadzone = 0.1f;
    
    [Header("Throttle (Manette des gaz)")] [SerializeField]
    private Transform thrustLever;
    
    [Header("Flottabilité / Naufrage")]
    [SerializeField, Range(0f, 1f)] private float sinkThreshold = 0.5f;
    [SerializeField] private float sinkAcceleration = 4f;

    [Header("Surface de l'océan")]
    public float seaSurfaceY = 0f;

    public float CurrentDepth => Mathf.Max(0f, seaSurfaceY - transform.position.y);
    
    private SubmarineRoom[] _rooms;

    [SerializeField]
    private float throttleRate = 0.5f; // Vitesse de remplissage de la jauge (0.5 = 2s pour aller à 100%)

    [SerializeField]
    private float throttleZeroSnapZone = 0.1f; // Zone morte autour de 0 où le levier revient à 0 au relâchement

    [SerializeField] private float maxLeverTravel = 0.2f;
    private float _currentThrottle; // Jauge mémorisée entre -1 (marche arrière max) et +1 (marche avant max)


    private float _forwardInput; // Entrée brute du joueur (-1, 0, +1)
    private bool _hasCachedCenter;
    private bool _hasCommand;
    private Vector3 _initialLeverLocalPos;

    private Vector3 _localCenterFront;
    private Vector3 _localFaceNormal;
    private Vector3 _localTargetFront;

    private SubmarineRoomWater[] _waterRooms;

    private Rigidbody _rb;

    private Vector2 _thrustInput;
    private Vector3 _tickAngularAccel;

    private Vector3 _tickLinearAccel;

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
        _waterRooms = GetComponentsInChildren<SubmarineRoomWater>();
    }

    private void FixedUpdate()
    {
        _tickLinearAccel = Vector3.zero;
        _tickAngularAccel = Vector3.zero;
        MoveSubmarine();
        MoveForwardSubmarine();
        
        ApplyFloodingGravity();
        if (_rb.linearVelocity.magnitude > horizontalSpeed)
        {
            _rb.linearVelocity = _rb.linearVelocity.normalized * horizontalSpeed;
            _tickLinearAccel = Vector3.zero;
        }

        StabilizeSubmarine();
    }

    private void LateUpdate()
    {
        UpdateThrottle();
        if (!_hasCachedCenter) return;

        var worldStart = screenTransform.TransformPoint(_localCenterFront);
        var worldEnd = _hasCommand ? screenTransform.TransformPoint(_localTargetFront) : worldStart;
        var worldNormal = screenTransform.TransformDirection(_localFaceNormal).normalized;


        //corp de la flèche
        trajectoryLine.SetPosition(0, worldStart);
        trajectoryLine.SetPosition(1, worldEnd);
        trajectoryLine.transform.rotation = Quaternion.LookRotation(-worldNormal, screenTransform.up);
        trajectoryLine.SetPosition(0, worldStart);
        trajectoryLine.SetPosition(1, worldEnd);


        //Postion flèche
        arrowHead.position = worldEnd;
        var dir = (worldEnd - worldStart).normalized;
        var upDir = dir.sqrMagnitude > 0.0001f ? dir : screenTransform.up;
        arrowHead.rotation = Quaternion.LookRotation(-worldNormal, upDir) * Quaternion.Euler(0f, 0f, -90f);

        var arrowRadius = 0.015f; // Ajuste selon la taille de ton arrowHead
        var lineEnd = dir.magnitude > arrowRadius ? worldEnd - dir.normalized * arrowRadius : worldStart;

        trajectoryLine.SetPosition(0, worldStart);
        trajectoryLine.SetPosition(1, lineEnd);
    }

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

    public void MoveSubmarine()
    {
        if (!_hasCommand) return;

        // 1. Lacet (Yaw) : tourne à gauche / droite autour de la verticale monde
        var yawTorque = Vector3.up * (-_thrustInput.x * turnSpeed);
        _rb.AddTorque(yawTorque, ForceMode.Acceleration);
        _tickAngularAccel += yawTorque;

        // 2. Déplacement vertical pur (monte / descend à plat)
        var verticalAccel = new Vector3(0f, _thrustInput.y, 0f) * verticalSpeed;
        _rb.AddForce(verticalAccel, ForceMode.Acceleration);
        _tickLinearAccel += verticalAccel;
    }

    public void StabilizeSubmarine()
    {
        // Redressement avec amortissement (évite l'effet ressort/pendule)
        var uprightTorque = Vector3.Cross(transform.up, Vector3.up) * stabilizedForce;
        var dampingTorque = new Vector3(-_rb.angularVelocity.x, 0f, -_rb.angularVelocity.z) * uprightDamping;
        var totalTorque = uprightTorque + dampingTorque;

        _rb.AddTorque(totalTorque, ForceMode.Acceleration);
        _tickAngularAccel += totalTorque;

        // Coupe les micro-dérives quand aucune commande n'est active
        bool isIdle = !_hasCommand && Mathf.Abs(_currentThrottle) < 0.01f;
        if (isIdle && GetTotalFloodRatio() < sinkThreshold)
        {
            if (_rb.linearVelocity.magnitude < idleVelocityDeadzone)
                _rb.linearVelocity = Vector3.zero;

            if (_rb.angularVelocity.magnitude < idleVelocityDeadzone)
                _rb.angularVelocity = Vector3.zero;
        }
    }


    public void SetForwardInput(float forwardInput)
    {
        _forwardInput = forwardInput;
    }

    public void MoveForwardSubmarine()
    {
        var forwardForce = subOrientation.forward * (_currentThrottle * horizontalSpeed);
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
                _currentThrottle = Mathf.MoveTowards(_currentThrottle, 0f, throttleRate * Time.deltaTime);
            // Sinon, _currentThrottle garde sa valeur actuelle (effet manette des gaz !)
        }

        // Met à jour la position du levier 3D (change l'axe X/Z selon l'orientation de ton modèle)
        thrustLever.localPosition = _initialLeverLocalPos + new Vector3(-_currentThrottle * maxLeverTravel, 0f, 0f);
    }

    public void CacheAndResetCenter()
    {
        // 1. Centre réel du collider en espace monde (prend en compte BoxCollider.center)
        var worldBoxCenter = screenTransform.position;
        var scaledSize = screenTransform.lossyScale;

        if (screenTransform.TryGetComponent(out BoxCollider box))
        {
            worldBoxCenter = screenTransform.TransformPoint(box.center);
            scaledSize = Vector3.Scale(box.size, screenTransform.lossyScale);
        }

        // 2. Trouve la face tournée vers le joueur
        var referencePos = playerPos != null ? playerPos.position : worldBoxCenter - screenTransform.forward;
        var toPlayer = (referencePos - worldBoxCenter).normalized;

        Vector3[] localAxes =
        {
            screenTransform.forward, -screenTransform.forward, screenTransform.right, -screenTransform.right,
            screenTransform.up, -screenTransform.up
        };
        var faceNormal = screenTransform.forward;
        var bestDot = -1f;
        foreach (var axis in localAxes)
        {
            var d = Vector3.Dot(axis, toPlayer);
            if (d > bestDot)
            {
                bestDot = d;
                faceNormal = axis;
            }
        }

        // 3. Calcule le point exact devant la face avant (+ surfaceOffset)
        var localNorm = screenTransform.InverseTransformDirection(faceNormal);
        var halfThickness = Mathf.Abs(Vector3.Dot(scaledSize * 0.5f, localNorm));
        var worldCenterFront = worldBoxCenter + faceNormal * (halfThickness + surfaceOffset);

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
        var screenCenterWorld = screenTransform.TransformPoint(_localCenterFront);
        var worldNormal = screenTransform.TransformDirection(_localFaceNormal).normalized;

        // 2. Intersection mathématique exacte Rayon <-> Plan de l'écran
        var screenPlane = new Plane(worldNormal, screenCenterWorld);
        if (!screenPlane.Raycast(ray, out var enterDistance) || enterDistance > maxDistance)
            return;

        var frontHitWorld = ray.GetPoint(enterDistance);

        // 3. Vérifie que le curseur reste dans les limites rectangulaires de l'écran (optionnel : clamp sur les bords)
        var localHit = screenTransform.InverseTransformPoint(frontHitWorld);
        var deltaFromCenter = localHit - _localCenterFront;
        var projectedLocalDelta = Vector3.ProjectOnPlane(deltaFromCenter, _localFaceNormal);
        var exactLocalTarget = _localCenterFront + projectedLocalDelta;

        var worldDirection = screenTransform.TransformPoint(exactLocalTarget) - screenCenterWorld;

        var screenUp = Vector3.ProjectOnPlane(Vector3.up, worldNormal).normalized;
        var screenRight = Vector3.Cross(screenUp, worldNormal).normalized;

        // Récupère la taille réelle de l'écran depuis son BoxCollider
        var localRight = screenTransform.InverseTransformDirection(screenRight).normalized;
        var localUp = screenTransform.InverseTransformDirection(screenUp).normalized;

        var halfWidth = 0.5f;
        var halfHeight = 0.5f;
        if (screenTransform.TryGetComponent(out BoxCollider box))
        {
            var scaledSize = Vector3.Scale(box.size, screenTransform.lossyScale);
            halfWidth = Mathf.Max(0.01f,
                Vector3.Dot(scaledSize * 0.5f,
                    new Vector3(Mathf.Abs(localRight.x), Mathf.Abs(localRight.y), Mathf.Abs(localRight.z))));
            halfHeight = Mathf.Max(0.01f,
                Vector3.Dot(scaledSize * 0.5f,
                    new Vector3(Mathf.Abs(localUp.x), Mathf.Abs(localUp.y), Mathf.Abs(localUp.z))));
        }

        var horizontalInput = Vector3.Dot(worldDirection, screenRight) / halfWidth;
        var verticalInput = Vector3.Dot(worldDirection, screenUp) / halfHeight;

        // Si on clique complètement en dehors du cadre de l'écran, on ignore
        if (Mathf.Abs(horizontalInput) > 1.2f || Mathf.Abs(verticalInput) > 1.2f)
            return;

        var normalizedDir = Vector2.ClampMagnitude(new Vector2(horizontalInput, verticalInput), 1f);

        if (normalizedDir.magnitude < deadzoneRadius)
        {
            CancelArrow();
            return;
        }

        _thrustInput = normalizedDir;
        _hasCommand = true;

        // 4. Recalcule le point exact clampé dans le cercle de commande, strictement sur le plan de l'écran
        var clampedWorldDir = screenRight * (normalizedDir.x * halfWidth) + screenUp * (normalizedDir.y * halfHeight);
        _localTargetFront = screenTransform.InverseTransformPoint(screenCenterWorld + clampedWorldDir);
    }

    public void CancelThrottle()
    {
        _thrustInput = Vector2.zero;
        _currentThrottle = 0f;
    }

    public void CancelArrow()
    {
        _localTargetFront = _localCenterFront;
    }


    public void CancelNavigation()
    {
        _hasCommand = false;
        CancelArrow();
        CancelThrottle();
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
        Vector3 vel = _rb.linearVelocity + _tickLinearAccel * dt;
        vel *= Mathf.Clamp01(1f - _rb.linearDamping * dt);

        // Reproduit le plafond de vitesse exact de FixedUpdate()
        if (vel.magnitude > horizontalSpeed)
        {
            vel = vel.normalized * horizontalSpeed;
        }

        return vel;
    }

    public Vector3 GetPredictedAngularVelocity(float dt)
    {
        var angVel = _rb.angularVelocity + _tickAngularAccel * dt;
        angVel *= Mathf.Clamp01(1f - _rb.angularDamping * dt);
        return angVel;
    }
    
    void OnCollisionEnter(Collision collision)
    {
        ContactPoint contact = collision.GetContact(0);

        if (collision.gameObject.layer == LayerMask.NameToLayer("Player"))
        {
            
        }
        else if (contact.thisCollider.TryGetComponent<SubmarineHull>(out var hull))
        {
            CarriableCrate crate = collision.gameObject.GetComponentInParent<CarriableCrate>();
            if (crate != null)
                return; // Pas de dégâts quand la caisse est portée
            
            hull.HandleImpact(collision.relativeVelocity.magnitude, contact.point, contact.normal);
        }
    }
    
    public float GetTotalFloodRatio()
    {
        if (_waterRooms == null || _waterRooms.Length == 0) return 0f;

        float totalWater = 0f;
        float totalCapacity = 0f;

        foreach (var rw in _waterRooms)
        {
            if (rw == null) continue;
            totalCapacity += rw.MaxVolume;
            totalWater += rw.FloodRatio * rw.MaxVolume;
        }

        return totalCapacity > 0f ? Mathf.Clamp01(totalWater / totalCapacity) : 0f;
    }

    private void ApplyFloodingGravity()
    {
        float floodRatio = GetTotalFloodRatio();
        if (floodRatio < sinkThreshold) return;

        float sinkFactor = Mathf.InverseLerp(sinkThreshold, 1f, floodRatio);
        Vector3 sinkAccel = Vector3.down * (sinkAcceleration * Mathf.Max(0.25f, sinkFactor));

        _rb.AddForce(sinkAccel, ForceMode.Acceleration);
        _tickLinearAccel += sinkAccel;
    }
    
}