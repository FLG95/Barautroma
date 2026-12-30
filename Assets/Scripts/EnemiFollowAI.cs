using System.Collections.Generic;
using UnityEngine;

public enum EnemyAIState
{
    Idle,
    Patrol,
    ChasePlayer,
    InvestigateLastPos,
    BreachSubmarine,
    EnterSubmarine
}

[RequireComponent(typeof(Rigidbody), typeof(SubmarinePassenger))]
public class EnemyFollowAI : MonoBehaviour
{
    [Header("État actuel (Debug)")] [SerializeField]
    private EnemyAIState _state = EnemyAIState.Idle;

    [Header("Cibles")] public Transform player;
    public Transform submarine;

    [Header("Détection (Vision & Ouïe)")] public float sightRange = 20f;
    [Range(0f, 360f)] public float fieldOfView = 130f;

    [Tooltip("Rayon dans lequel l'ennemi 'entend' le sous-marin ou le joueur même de dos")]
    public float hearingRange = 10f;

    public LayerMask obstacleMask;

    [Header("Patrouille (Barotrauma roaming)")]
    public float patrolRadius = 15f;

    public float patrolSpeed = 2.2f;
    public float patrolWaitTime = 2.5f;

    [Header("Mémoire de poursuite")] public float memoryDuration = 7f;
    public float reachLastKnownDistance = 1.5f;

    [Header("Mouvement (Rigidbody)")] public float moveSpeed = 4.5f;
    public float rotationSpeed = 6f;
    public float stoppingDistance = 1.8f;
    public bool allow3DMovement = true;

    [Header("Attaque (Coque & Joueur)")] public float attackRange = 3.2f;
    public float attackCooldown = 1.8f;
    [Range(0f, 1f)] public float hullDamagePerHit = 0.5f;

    [Tooltip("Distance à laquelle l'ennemi s'accroche au repère du sous-marin pour ne pas dériver en virage")]
    public float latchDistance = 6f;

    [Header("Évitement d'obstacles incassables")]
    public float avoidDistance = 2.5f;

    public float avoidRadius = 0.5f;
    public float[] avoidAngles = { 30f, -30f, 60f, -60f, 90f, -90f };

    private Rigidbody _rb;
    private Collider _enemyCollider;
    private SubmarinePassenger _passenger;
    private SubmarineNavigation _subNav;
    private SubmarineHull[] _subHulls;

    private readonly List<SubmarineRoom> _activeRooms = new();
    private SubmarineRoom _currentRoom;
    private bool _isSwimming;

    private SubmarineHull _entryAnchorHull;
    private SubmarineHull _targetHull;
    private Vector3 _lastKnownPlayerPos;
    private float _memoryTimer;
    private float _nextAttackTime;

    private Vector3 _patrolOrigin;
    private Vector3 _patrolPoint;
    private float _patrolWaitTimer;

    private Vector3 _lastCheckPos;
    private float _stuckTimer;
    private float _unstuckSideTimer;
    private float _unstuckSide = 1f;
    
    private Vector3 _localPatrolPoint;
    private bool _patrolInSubmarine;

    private void Start()
    {
        _rb = GetComponent<Rigidbody>();
        _rb.interpolation = RigidbodyInterpolation.Interpolate;
        _rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

        _enemyCollider = GetComponent<Collider>();
        _passenger = GetComponent<SubmarinePassenger>();
        _patrolOrigin = transform.position;
        PickNewPatrolPoint();

        if (player == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }

        if (submarine == null)
        {
            GameObject s = GameObject.FindGameObjectWithTag("Submarine");
            if (s != null) submarine = s.transform;
        }

        if (submarine != null)
        {
            _subHulls = submarine.GetComponentsInChildren<SubmarineHull>();
            _subNav = submarine.GetComponent<SubmarineNavigation>();
        }
    }

    private void Update()
    {
        UpdateTransitions();
    }

    private void FixedUpdate()
    {
        _isSwimming = IsInWater();
        UpdateSubmarineLatching();

        bool physicsApplied = false;

        switch (_state)
        {
            case EnemyAIState.Idle:
                ApplyStop();
                physicsApplied = true;
                break;

            case EnemyAIState.Patrol:
                RunPatrol();
                physicsApplied = true;
                break;

            case EnemyAIState.ChasePlayer:
                if (player != null)
                {
                    MoveOrBreakToward(player.position, player, moveSpeed);
                    physicsApplied = true;
                }
                break;

            case EnemyAIState.InvestigateLastPos:
                MoveOrBreakToward(_lastKnownPlayerPos, null, moveSpeed * 0.9f);
                physicsApplied = true;
                break;

            case EnemyAIState.BreachSubmarine:
                if (_targetHull != null)
                {
                    MoveAndAttackHull(_targetHull);
                    physicsApplied = true;
                }
                break;

            case EnemyAIState.EnterSubmarine:
                if (_entryAnchorHull != null)
                {
                    Vector3 wallCenter = GetHullCenter(_entryAnchorHull);
                    Vector3 inwardRef = player != null ? player.position : submarine.position;
                    Vector3 wallNormal = _entryAnchorHull.transform.forward;
                    if (Vector3.Dot(wallNormal, inwardRef - wallCenter) < 0f)
                        wallNormal = -wallNormal;

                    // Point cible à l'intérieur, mais limité à la distance vers le joueur/centre du sub
                    Vector3 throughBreachPos = wallCenter + wallNormal * 1.5f;

                    // Si ce point est bloqué par un mur d'angle, on vise légèrement vers l'axe libre (joueur / centre du sub)
                    if (Physics.CheckSphere(throughBreachPos, GetEnemyRadius() * 0.6f, obstacleMask, QueryTriggerInteraction.Ignore))
                    {
                        throughBreachPos = Vector3.Lerp(wallCenter, inwardRef, 0.35f);
                    }

                    MoveToward(throughBreachPos, _entryAnchorHull.transform, stopDist: 0f, speed: moveSpeed);
                    physicsApplied = true;
                }
                break;
        }

        // Sécurité : si accroché au sous-marin mais rien n'a été exécuté, on applique quand même la physique du sous-marin
        if (!physicsApplied && _passenger.IsBoarded)
        {
            ApplyStop();
        }
    }

    // ------------------------------------------------------------------
    // 1. TRANSITIONS (Logique Barotrauma)
    // ------------------------------------------------------------------
    private void UpdateTransitions()
    {
        bool canSeePlayer = CanSeeTarget(player, isSubmarineTarget: false);
        bool canHearPlayer = CanHearTarget(player);
        bool detectsPlayer = canSeePlayer || canHearPlayer;

        // 1. Joueur vu ou entendu
        if (detectsPlayer)
        {
            _lastKnownPlayerPos = player.position;
            _memoryTimer = memoryDuration;

            // Si l'ennemi est DEHORS et n'a pas de ligne de vue directe (ex: joueur entendu à travers la coque),
            // on passe par la logique de brèche/entrée au lieu de foncer tout droit dans le mur
            if (_currentRoom == null && !canSeePlayer)
            {
                SubmarineHull bestHull = FindBestEntryHull();
                if (bestHull != null)
                {
                    _entryAnchorHull = bestHull;
                    SubmarineHull blockingHull = FindBlockingHullNearEntry(_entryAnchorHull);

                    if (blockingHull != null)
                    {
                        _targetHull = blockingHull;
                        _state = EnemyAIState.BreachSubmarine;
                    }
                    else
                    {
                        _targetHull = null;
                        _state = EnemyAIState.EnterSubmarine;
                    }
                    return;
                }
            }

            // Sinon (déjà à l'intérieur OU joueur en vue directe) -> poursuite normale
            _targetHull = null;
            _state = EnemyAIState.ChasePlayer;
            return;
        }

        // 2. Joueur perdu de vue -> Enquête sur la dernière position connue
        if (_state == EnemyAIState.ChasePlayer || _state == EnemyAIState.InvestigateLastPos)
        {
            _memoryTimer -= Time.deltaTime;
            float distToLast = Vector3.Distance(_rb.position, _lastKnownPlayerPos);

            if (_memoryTimer > 0f && distToLast > reachLastKnownDistance)
            {
                _state = EnemyAIState.InvestigateLastPos;
                return;
            }
        }

        // 3. À l'extérieur du sous-marin : repère une brèche ouverte ou perce la coque
        if (_currentRoom == null)
        {
            SubmarineHull bestHull = FindBestEntryHull();
            bool detectsSub = (bestHull != null && CanSeeTarget(bestHull.transform, isSubmarineTarget: true))
                              || CanSeeTarget(submarine, isSubmarineTarget: true)
                              || CanHearTarget(submarine);

            if (detectsSub && bestHull != null)
            {
                _entryAnchorHull = bestHull;
                SubmarineHull blockingHull = FindBlockingHullNearEntry(_entryAnchorHull);

                if (blockingHull != null)
                {
                    _targetHull = blockingHull;
                    _state = EnemyAIState.BreachSubmarine;
                }
                else
                {
                    _targetHull = null;
                    _state = EnemyAIState.EnterSubmarine;
                }

                return;
            }
        }

        // 4. Rien de détecté -> Patrouille calme
        _entryAnchorHull = null;
        _targetHull = null;
        _state = EnemyAIState.Patrol;
    }

    private void UpdateSubmarineLatching()
    {
        if (_subNav == null || _currentRoom != null) return;

        bool wantsLatch = _state == EnemyAIState.BreachSubmarine
                          || _state == EnemyAIState.EnterSubmarine
                          || _state == EnemyAIState.ChasePlayer
                          || _state == EnemyAIState.InvestigateLastPos;

        if (wantsLatch)
        {
            Vector3 refPoint = _entryAnchorHull != null
                ? GetHullCenter(_entryAnchorHull)
                : submarine.position;

            float dist = Vector3.Distance(_rb.position, refPoint);
            float maxDist = _entryAnchorHull != null ? latchDistance : sightRange;

            if (dist <= maxDist && !_passenger.IsBoarded)
            {
                _passenger.SetBoardedSubmarine(_subNav);
                _lastCheckPos = submarine.InverseTransformPoint(_rb.position);
                _stuckTimer = 0f;
            }
            else if (dist > maxDist + 2f && _passenger.IsBoarded)
            {
                _passenger.SetBoardedSubmarine(null);
                _lastCheckPos = _rb.position;
                _stuckTimer = 0f;
            }
        }
        else if (_passenger.IsBoarded)
        {
            _passenger.SetBoardedSubmarine(null);
            _lastCheckPos = _rb.position;
            _stuckTimer = 0f;
        }
    }

    // ------------------------------------------------------------------
    // 2. EXÉCUTION DES ÉTATS
    // ------------------------------------------------------------------
    private void RunPatrol()
    {
        bool insideSub = _currentRoom != null && submarine != null;

        if (insideSub != _patrolInSubmarine)
        {
            _patrolInSubmarine = insideSub;
            PickNewPatrolPoint();
        }

        // 👉 Ici : si l'ennemi bloque contre un mur ou un obstacle pendant la patrouille, il change de point
        if (_stuckTimer > 0.35f || Time.time < _unstuckSideTimer)
        {
            _stuckTimer = 0f;
            _unstuckSideTimer = 0f;
            PickNewPatrolPoint();
        }

        Vector3 targetPos = insideSub
            ? submarine.TransformPoint(_localPatrolPoint)
            : _patrolPoint;

        Vector3 diff = targetPos - _rb.position;
        if (!_isSwimming || !allow3DMovement) diff.y = 0f;

        if (diff.magnitude <= 1.2f)
        {
            ApplyStop();
            _patrolWaitTimer -= Time.fixedDeltaTime;
            if (_patrolWaitTimer <= 0f)
                PickNewPatrolPoint();
        }
        else
        {
            MoveToward(targetPos, null, stopDist: 0.5f, speed: patrolSpeed);
        }
    }

    private void PickNewPatrolPoint()
    {
        _patrolWaitTimer = patrolWaitTime;

        if (_currentRoom != null && submarine != null)
        {
            float margin = GetEnemyRadius() + 0.5f;
            float currentLocalY = _currentRoom.transform.InverseTransformPoint(_rb.position).y;

            // Si la salle est inondée (nage 3D), il patrouille sur toute la hauteur. Sinon, il reste au sol.
            bool swimInRoom = _isSwimming && allow3DMovement;
            Vector3 worldPoint = _currentRoom.GetRandomPointInRoom(margin, swimInRoom, currentLocalY);

            _localPatrolPoint = submarine.InverseTransformPoint(worldPoint);
        }
        else
        {
            Vector3 randomOffset = Random.insideUnitSphere * patrolRadius;
            if (!allow3DMovement) randomOffset.y = 0f;
            _patrolPoint = _patrolOrigin + randomOffset;
        }
    }

    private void MoveOrBreakToward(Vector3 goalPos, Transform targetRef, float speed)
    {
        SubmarineHull wallAhead = GetBlockingBreakableHull(goalPos);
        if (wallAhead != null)
        {
            // Dans le sous-marin, ne casse une cloison que si le joueur est réellement derrière
            if (_currentRoom == null || IsTargetBehindWall(goalPos, wallAhead))
            {
                MoveAndAttackHull(wallAhead);
                return;
            }
        }

        MoveToward(goalPos, targetRef, stoppingDistance, speed);
    }

    private bool IsTargetBehindWall(Vector3 goalPos, SubmarineHull wall)
    {
        Vector3 wallPos = GetHullCenter(wall);
        return Vector3.Distance(_rb.position, goalPos) > Vector3.Distance(_rb.position, wallPos);
    }

    private void MoveAndAttackHull(SubmarineHull hull)
    {
        if (hull == null) return;

        Collider col = hull.GetComponent<Collider>();
        Vector3 hitPos = col != null ? col.ClosestPoint(_rb.position) : hull.transform.position;
        float dist = Vector3.Distance(_rb.position, hitPos);

        if (dist > attackRange)
        {
            MoveToward(hitPos, hull.transform, stoppingDistance, moveSpeed);
        }
        else
        {
            ApplyStop();
            RotateToward(hitPos - _rb.position);

            if (Time.time >= _nextAttackTime)
            {
                _nextAttackTime = Time.time + attackCooldown;
                if (!hull.IsPassable)
                    hull.ApplyDamage(hullDamagePerHit);
            }
        }
    }

    private void MoveToward(Vector3 targetPos, Transform targetRef, float stopDist, float speed)
    {
        Vector3 toTarget = targetPos - _rb.position;
        float distance = toTarget.magnitude;

        if (!_isSwimming || !allow3DMovement)
            toTarget.y = 0f;

        if (distance <= stopDist)
        {
            ApplyStop();
            RotateToward(toTarget);
            return;
        }

        Vector3 steerDir = GetAvoidanceDirection(toTarget.normalized, targetRef);

        // Détection de blocage en repère relatif au sous-marin si accroché, sinon en repère monde
        Vector3 currentRefPos = (_passenger.IsBoarded && submarine != null)
            ? submarine.InverseTransformPoint(_rb.position)
            : _rb.position;

        if (Time.time >= _unstuckSideTimer)
        {
            float movedDist = Vector3.Distance(currentRefPos, _lastCheckPos);
            _lastCheckPos = currentRefPos;

            if (movedDist < 0.05f * Time.fixedDeltaTime * 50f && distance > stopDist)
            {
                _stuckTimer += Time.fixedDeltaTime;
                if (_stuckTimer > 0.35f)
                {
                    _unstuckSide = -_unstuckSide;
                    _unstuckSideTimer = Time.time + 0.6f;
                    _stuckTimer = 0f;
                }
            }
            else
            {
                _stuckTimer = 0f;
            }
        }
        else
        {
            Vector3 strafeDir = Vector3.Cross(Vector3.up, toTarget.normalized) * _unstuckSide;
            steerDir = (steerDir * 0.3f + strafeDir * 0.7f).normalized;
        }

        RotateToward(steerDir);

        if (_passenger.IsBoarded)
        {
            Vector3 localDir = _passenger.InverseTransformDirection(steerDir);
            if (!_isSwimming || !allow3DMovement) localDir.y = 0f;

            float accel = (_state == EnemyAIState.EnterSubmarine) ? 12f : 5f;
            Vector3 targetLocalVel = localDir.sqrMagnitude > 0.001f ? localDir.normalized * speed : Vector3.zero;
            Vector3 newLocalVel = Vector3.Lerp(_passenger.LocalVelocity, targetLocalVel, Time.fixedDeltaTime * accel);

            ApplySubmarineWaterConstraints(ref newLocalVel);

            _passenger.LocalVelocity = newLocalVel;
            _passenger.ApplySubmarinePhysics(allowFreeYResync: !_isSwimming || !allow3DMovement);
        }
        else
        {
            Vector3 desiredVel = steerDir * speed;
            if (!allow3DMovement && _rb.useGravity)
                desiredVel.y = _rb.linearVelocity.y;

            _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, desiredVel, Time.fixedDeltaTime * 5f);
        }
    }

    private void ApplyStop()
    {
        if (_passenger.IsBoarded)
        {
            Vector3 newLocalVel = Vector3.Lerp(_passenger.LocalVelocity, Vector3.zero, Time.fixedDeltaTime * 5f);
            ApplySubmarineWaterConstraints(ref newLocalVel);

            _passenger.LocalVelocity = newLocalVel;
            _passenger.ApplySubmarinePhysics(allowFreeYResync: !_isSwimming || !allow3DMovement);
        }
        else
        {
            Vector3 stopVel = (!allow3DMovement && _rb.useGravity)
                ? new Vector3(0f, _rb.linearVelocity.y, 0f)
                : Vector3.zero;
            _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, stopVel, Time.fixedDeltaTime * 4f);
        }
    }

    private void ApplySubmarineWaterConstraints(ref Vector3 localVel)
    {
        if (!_isSwimming)
        {
            // Limite la vitesse de chute pour éviter qu'il s'écrase trop vite
            localVel.y = Mathf.Max(_passenger.LocalVelocity.y + Physics.gravity.y * Time.fixedDeltaTime, -6f);
        }
        else if (_currentRoom != null)
        {
            float waterY = _currentRoom.GetWaterWorldY(_rb.position);
            if (_rb.position.y >= waterY - 0.1f && localVel.y > 0f)
                localVel.y = 0f;
        }
    }

    private void RotateToward(Vector3 dir)
    {
        if (!_isSwimming || !allow3DMovement) dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) return;

        Quaternion targetRot = Quaternion.LookRotation(dir.normalized);
        _rb.MoveRotation(Quaternion.Slerp(_rb.rotation, targetRot, rotationSpeed * Time.fixedDeltaTime));
    }

    // ------------------------------------------------------------------
    // 3. CAPTEURS (VUE, OUÏE, BRÈCHES 3D, OBSTACLES)
    // ------------------------------------------------------------------
    private bool CanSeeTarget(Transform target, bool isSubmarineTarget)
    {
        if (target == null) return false;

        Vector3 dir = (target.position - _rb.position).normalized;
        float dist = Vector3.Distance(_rb.position, target.position);

        if (dist > sightRange) return false;
        if (Vector3.Angle(transform.forward, dir) > fieldOfView * 0.5f) return false;

        if (Physics.Raycast(_rb.position, dir, out RaycastHit hit, dist, obstacleMask, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform == target || hit.transform.IsChildOf(target)) return true;
            if (isSubmarineTarget && submarine != null && hit.transform.IsChildOf(submarine)) return true;
            return false;
        }

        return true;
    }

    private bool CanHearTarget(Transform target)
    {
        if (target == null) return false;
        return Vector3.Distance(_rb.position, target.position) <= hearingRange;
    }

    private SubmarineHull FindBestEntryHull()
    {
        if (_subHulls == null) return null;

        SubmarineHull bestPassable = null;
        float bestPassableDistSqr = float.MaxValue;

        SubmarineHull bestClosed = null;
        float bestClosedDistSqr = float.MaxValue;

        float maxPassableSearchDistSqr = (sightRange * 1.25f) * (sightRange * 1.25f);

        foreach (var hull in _subHulls)
        {
            if (hull == null || !hull.isExterior) continue;

            float distSqr = (GetHullCenter(hull) - _rb.position).sqrMagnitude;

            if (hull.IsPassable)
            {
                if (distSqr <= maxPassableSearchDistSqr && distSqr < bestPassableDistSqr)
                {
                    if (FindBlockingHullNearEntry(hull) == null)
                    {
                        bestPassableDistSqr = distSqr;
                        bestPassable = hull;
                    }
                }
            }
            else if (distSqr < bestClosedDistSqr)
            {
                bestClosedDistSqr = distSqr;
                bestClosed = hull;
            }
        }

        return bestPassable != null ? bestPassable : bestClosed;
    }

    private SubmarineHull FindBlockingHullNearEntry(SubmarineHull entryHull)
    {
        if (entryHull == null) return null;
        if (!entryHull.IsPassable) return entryHull;

        Vector3 entryPos = GetHullCenter(entryHull);
        entryPos.y = _enemyCollider != null ? _enemyCollider.bounds.center.y : _rb.position.y;

        float radius = GetEnemyRadius();
        float halfHeight = _enemyCollider != null ? _enemyCollider.bounds.extents.y * 0.85f : 0.85f;

        // Épaisseur Z fine (0.15f) et largeur ajustée (0.9f) pour ne pas toucher les murs du coin
        Vector3 halfExtents = new Vector3(radius * 0.9f, halfHeight, 0.15f);
        Collider[] hits = Physics.OverlapBox(entryPos, halfExtents, entryHull.transform.rotation, obstacleMask,
            QueryTriggerInteraction.Ignore);

        SubmarineHull closest = null;
        float bestDistSqr = float.MaxValue;

        foreach (var hit in hits)
        {
            if (hit == _enemyCollider) continue;
            if (!hit.TryGetComponent<SubmarineHull>(out var hull) || !hull.isExterior || hull.IsPassable) continue;

            // Ignore strictement les murs perpendiculaires (coins, sol, plafond)
            float alignment = Mathf.Abs(Vector3.Dot(entryHull.transform.forward, hull.transform.forward));
            if (alignment < 0.85f) continue;

            // Ignore aussi les panneaux trop décalés latéralement du centre de la brèche
            Vector3 localOffset = entryHull.transform.InverseTransformPoint(GetHullCenter(hull));
            if (Mathf.Abs(localOffset.x) > radius * 1.4f) continue;

            float distSqr = (GetHullCenter(hull) - _rb.position).sqrMagnitude;
            if (distSqr < bestDistSqr)
            {
                bestDistSqr = distSqr;
                closest = hull;
            }
        }

        return closest;
    }

    private SubmarineHull GetBlockingBreakableHull(Vector3 goalPos)
    {
        // Si une brèche est déjà ouverte devant nous, on essaie d'abord de la traverser au lieu de casser le coin
        if (_currentRoom == null && _entryAnchorHull != null && _entryAnchorHull.IsPassable)
        {
            if (FindBlockingHullNearEntry(_entryAnchorHull) == null)
                return null;
        }

        Vector3 toGoal = goalPos - _rb.position;
        float dist = Mathf.Min(toGoal.magnitude, attackRange + 0.5f);
        if (dist < 0.01f) return null;

        Vector3 dir = toGoal.normalized;
        float targetY = _enemyCollider != null ? _enemyCollider.bounds.center.y : _rb.position.y;

        Vector3 origin = _rb.position - dir * 0.15f;
        origin.y = targetY;

        float radius = GetEnemyRadius();
        float halfHeight = _enemyCollider != null ? _enemyCollider.bounds.extents.y * 0.8f : 0.8f;

        // Boîte un peu plus fine pour ne pas accrocher les bords des coins
        Vector3 halfExtents = new Vector3(radius * 0.75f, halfHeight, 0.15f);
        Quaternion rot = Quaternion.LookRotation(dir);

        if (Physics.BoxCast(origin, halfExtents, dir, out RaycastHit hit, rot, dist + 0.15f, obstacleMask,
                QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.TryGetComponent<SubmarineHull>(out var hull) && !hull.IsPassable)
            {
                // Ignore les murs quasi-parallèles à notre trajectoire (les murs du coin qu'on longe)
                float headOn = Mathf.Abs(Vector3.Dot(dir, hull.transform.forward));
                if (headOn < 0.5f)
                    return null;

                return hull;
            }
        }

        return null;
    }

    private Vector3 GetAvoidanceDirection(Vector3 desiredDir, Transform target)
    {
        if (desiredDir.sqrMagnitude < 0.001f) return desiredDir;
        desiredDir.Normalize();

        if (!IsBlockedByUnbreakable(desiredDir, target))
            return desiredDir;

        if (!_isSwimming || !allow3DMovement)
        {
            foreach (float angle in avoidAngles)
            {
                Vector3 testDir = Quaternion.AngleAxis(angle, Vector3.up) * desiredDir;
                if (!IsBlockedByUnbreakable(testDir, target))
                    return testDir.normalized;
            }

            return desiredDir;
        }

        Vector3 rightAxis = Vector3.Cross(Vector3.up, desiredDir);
        if (rightAxis.sqrMagnitude < 0.001f) rightAxis = transform.right;
        rightAxis.Normalize();

        Vector3 bestDir = desiredDir;
        float bestScore = -1f;
        float[] cones = { 30f, 60f, 85f };
        const int samplesPerCone = 8;

        foreach (float coneAngle in cones)
        {
            for (int i = 0; i < samplesPerCone; i++)
            {
                float roll = (360f / samplesPerCone) * i;
                Vector3 tiltAxis = Quaternion.AngleAxis(roll, desiredDir) * rightAxis;
                Vector3 testDir = Quaternion.AngleAxis(coneAngle, tiltAxis) * desiredDir;

                if (!IsBlockedByUnbreakable(testDir, target))
                {
                    float score = Vector3.Dot(testDir, desiredDir);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestDir = testDir;
                    }
                }
            }

            if (bestScore > -1f)
                return bestDir.normalized;
        }

        return desiredDir;
    }

    private bool IsBlockedByUnbreakable(Vector3 dir, Transform target)
    {
        if (Physics.SphereCast(_rb.position, avoidRadius, dir, out RaycastHit hit, avoidDistance, obstacleMask,
                QueryTriggerInteraction.Ignore))
        {
            if (hit.collider == _enemyCollider) return false;
            if (target != null && (hit.transform == target || hit.transform.IsChildOf(target))) return false;
            if (hit.collider.TryGetComponent<SubmarineHull>(out _)) return false;
            return true;
        }

        return false;
    }

    private Vector3 GetHullCenter(SubmarineHull hull)
    {
        Collider col = hull.GetComponent<Collider>();
        return col != null ? col.bounds.center : hull.transform.position;
    }

    private float GetEnemyRadius()
    {
        if (_enemyCollider is CapsuleCollider cap)
            return cap.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z);
        if (_enemyCollider is SphereCollider sph)
            return sph.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.y, transform.lossyScale.z);
        if (_enemyCollider != null)
            return Mathf.Min(_enemyCollider.bounds.extents.x, _enemyCollider.bounds.extents.z);
        return avoidRadius;
    }

    // ------------------------------------------------------------------
    // 4. SALLES / EAU
    // ------------------------------------------------------------------
    public void SetSubmarineRoom(SubmarineRoom subRoom)
    {
        if (subRoom == null) return;
        if (!_activeRooms.Contains(subRoom)) _activeRooms.Add(subRoom);

        bool roomChanged = _currentRoom != subRoom;
        _currentRoom = subRoom;

        if (_subNav != null && !_passenger.IsBoarded)
            _passenger.SetBoardedSubmarine(_subNav);

        if (roomChanged && _state == EnemyAIState.Patrol)
            PickNewPatrolPoint();
    }

    public void ClearCurrentRoom(SubmarineRoom room)
    {
        _activeRooms.Remove(room);
        if (_activeRooms.Count > 0)
        {
            _currentRoom = _activeRooms[_activeRooms.Count - 1];
            return;
        }

        if (_currentRoom == room)
        {
            _currentRoom = null;
            _passenger.SetBoardedSubmarine(null);
        }
    }

    private bool IsInWater()
    {
        // Tant qu'il n'est pas dans une salle (donc dehors), il est toujours dans l'océan
        if (_currentRoom == null) return true;

        if (_currentRoom.floodLevel > 0.001f)
            return _currentRoom.GetWaterWorldY(_rb.position) >= _rb.position.y;

        return false;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, sightRange);

        Gizmos.color = new Color(1f, 0.5f, 0f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, hearingRange);

        Vector3 left = Quaternion.Euler(0, -fieldOfView * 0.5f, 0) * transform.forward * sightRange;
        Vector3 right = Quaternion.Euler(0, fieldOfView * 0.5f, 0) * transform.forward * sightRange;
        Gizmos.color = Color.red;
        Gizmos.DrawLine(transform.position, transform.position + left);
        Gizmos.DrawLine(transform.position, transform.position + right);

        if (_state == EnemyAIState.InvestigateLastPos)
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawSphere(_lastKnownPlayerPos, 0.35f);
        }

        if (_entryAnchorHull != null && _enemyCollider != null)
        {
            Gizmos.color = Color.cyan;
            Vector3 entryPos = GetHullCenter(_entryAnchorHull);
            entryPos.y = _enemyCollider.bounds.center.y;

            float radius = GetEnemyRadius();
            float halfHeight = _enemyCollider.bounds.extents.y * 0.85f;
            Vector3 boxSize = new Vector3(radius * 1.8f, halfHeight * 2f, 0.3f);

            Matrix4x4 old = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(entryPos, _entryAnchorHull.transform.rotation, Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, boxSize);
            Gizmos.matrix = old;
        }
    }
}