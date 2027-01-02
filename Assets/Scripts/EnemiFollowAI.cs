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

    [Header("Attaque (Coque & Joueur)")]
    public float attackRange = 1f;
    public float attackCooldown = 1.8f;
    [Range(0f, 1f)] public float hullDamagePerHit = 0.5f;
    public float playerDamagePerHit = 15f;

    [Header("Attaque de zone (AoE)")]
    public float aoeRadius = 1f;
    public float aoeForwardOffset = 1.0f; // Décale la zone un peu devant l'ennemi (0 = centrée sur lui)
    public LayerMask damageableLayers = ~0; // Coche Player (et autres entités blessables)
    public bool aoeHitsHulls = true; // True si l'onde de choc doit aussi abîmer les coques proches
    [Range(0f, 1f)] public float minFalloffMultiplier = 0.2f; // 20% des dégâts au bord max
    public AnimationCurve damageFalloff = AnimationCurve.Linear(0f, 1f, 1f, 0f);

    [Tooltip("Distance à laquelle l'ennemi s'accroche au repère du sous-marin pour ne pas dériver en virage")]
    public float latchDistance = 5f;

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

    private Vector3 _entryTargetLocalPos; // Position de traversée en espace LOCAL du sous-marin
    private bool _hasEntryTarget;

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
                    MoveAndAttackPlayer(); // <--- Remplace MoveOrBreakToward par ça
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
                    Vector3 throughBreachPos;
                    if (_hasEntryTarget && submarine != null)
                    {
                        throughBreachPos = submarine.TransformPoint(_entryTargetLocalPos);
                    }
                    else
                    {
                        Vector3 wallCenter = GetHullCenter(_entryAnchorHull);
                        Vector3 inwardRef = player != null ? player.position : submarine.position;
                        Vector3 wallNormal = _entryAnchorHull.transform.forward;
                        if (Vector3.Dot(wallNormal, inwardRef - wallCenter) < 0f)
                            wallNormal = -wallNormal;
                        throughBreachPos = wallCenter + wallNormal * 1.5f;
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
                if (_state == EnemyAIState.BreachSubmarine && _targetHull != null && !_targetHull.IsPassable)
                {
                    float distToTargetHull = Vector3.Distance(_rb.position, GetHullCenter(_targetHull));
                    if (distToTargetHull <= sightRange)
                    {
                        // On continue de casser la brèche commencée au lieu de changer pour un côté
                        return;
                    }
                }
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
            // Utilise la distance vers la coque la plus proche OU vers le centre du sous-marin,
            // et garde une marge beaucoup plus large s'il est DÉJÀ accroché.
            Vector3 refPoint = _entryAnchorHull != null
                ? GetHullCenter(_entryAnchorHull)
                : submarine.position;

            float distToRef = Vector3.Distance(_rb.position, refPoint);
            float distToSub = Vector3.Distance(_rb.position, submarine.position);

            // Distance d'accrochage normale vs distance de décrochage (beaucoup plus grande pour éviter le yo-yo)
            float latchThreshold = Mathf.Max(latchDistance, sightRange * 0.6f);
            float unlatchThreshold = Mathf.Max(latchDistance * 2.5f, sightRange * 1.5f);

            if (!_passenger.IsBoarded)
            {
                if (distToRef <= latchThreshold || distToSub <= latchThreshold)
                {
                    _passenger.SetBoardedSubmarine(_subNav);
                    _lastCheckPos = submarine.InverseTransformPoint(_rb.position);
                    _stuckTimer = 0f;
                }
            }
            else
            {
                // S'il est DÉJÀ accroché, on ne le décroche que s'il s'est vraiment beaucoup éloigné
                // (comme ça il peut faire le tour du sous-marin pour chercher une autre brèche sans jamais dériver)
                if (distToRef > unlatchThreshold && distToSub > unlatchThreshold)
                {
                    _passenger.SetBoardedSubmarine(null);
                    _lastCheckPos = _rb.position;
                    _stuckTimer = 0f;
                }
            }
        }
        else if (_passenger.IsBoarded)
        {
            // Sécurité supplémentaire : s'il repasse en Patrol alors qu'il est encore collé au sous-marin,
            // on ne le décroche que s'il s'éloigne vraiment du sous-marin.
            float distToSub = Vector3.Distance(_rb.position, submarine.position);
            if (distToSub > latchDistance * 2f)
            {
                _passenger.SetBoardedSubmarine(null);
                _lastCheckPos = _rb.position;
                _stuckTimer = 0f;
            }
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

    private void MoveAndAttackPlayer()
    {
        if (player == null) return;

        // 1. S'il y a une cloison à casser devant pour atteindre le joueur,
        // on ne la casse QUE si on ne voit pas le joueur directement
        if (!CanSeeTarget(player, isSubmarineTarget: false))
        {
            SubmarineHull wallAhead = GetBlockingBreakableHull(player.position);
            if (wallAhead != null && (_currentRoom == null || IsTargetBehindWall(player.position, wallAhead)))
            {
                MoveAndAttackHull(wallAhead);
                return; // Ici, return; est valide car MoveAndAttackPlayer est void
            }
        }

        // 2. Calcul de la distance vers le joueur
        float dist = Vector3.Distance(_rb.position, player.position);

        if (dist > attackRange)
        {
            // On lui demande de s'approcher jusqu'à attackRange (pas stoppingDistance !)
            MoveToward(player.position, player, attackRange * 0.8f, moveSpeed);
        }
        else
        {
            // Assez proche : on s'arrête, on se tourne vers lui et on attaque
            ApplyStop();
            RotateToward(player.position - _rb.position);

            if (Time.time >= _nextAttackTime)
            {
                _nextAttackTime = Time.time + attackCooldown;
                PerformAoEAttack();
            }
        }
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
            MoveToward(hitPos, hull.transform, attackRange * 0.8f, moveSpeed);
            
        }
        else
        {
            ApplyStop();
            RotateToward(hitPos - _rb.position);

            if (Time.time >= _nextAttackTime)
            {
                _nextAttackTime = Time.time + attackCooldown;
                PerformAoEAttack();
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

        Vector3 steerDir = (_state == EnemyAIState.EnterSubmarine)
            ? toTarget.normalized
            : GetAvoidanceDirection(toTarget.normalized, targetRef);
        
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
        
        if (_entryAnchorHull != null && _entryAnchorHull.isExterior)
        {
            float currentAnchorDistSqr = (GetHullCenter(_entryAnchorHull) - _rb.position).sqrMagnitude;
            if (currentAnchorDistSqr <= (sightRange * 1.25f) * (sightRange * 1.25f))
            {
                if (!IsEntryBlockedByUnbreakable(_entryAnchorHull))
                    return _entryAnchorHull;
            }
        }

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
                    if (FindBlockingHullNearEntry(hull) == null && !IsEntryBlockedByUnbreakable(hull))
                    {
                        bestPassableDistSqr = distSqr;
                        bestPassable = hull;
                    }
                }
            }
            else if (distSqr < bestClosedDistSqr)
            {
                // Évite aussi de choisir un panneau fermé dont l'intérieur est déjà bouché par un meuble/pilier
                if (!IsEntryBlockedByUnbreakable(hull))
                {
                    bestClosedDistSqr = distSqr;
                    bestClosed = hull;
                }
            }
        }

        return bestPassable != null ? bestPassable : bestClosed;
    }

    private SubmarineHull FindBlockingHullNearEntry(SubmarineHull entryHull)
    {
        if (entryHull == null) return null;
        if (!entryHull.IsPassable)
        {
            _hasEntryTarget = false;
            return entryHull;
        }

        Vector3 entryCenter = GetHullCenter(entryHull);
        Vector3 inwardRef = player != null
            ? player.position
            : (submarine != null ? submarine.position : transform.position);

        Vector3 wallNormal = entryHull.transform.forward;
        if (Vector3.Dot(wallNormal, inwardRef - entryCenter) < 0f)
            wallNormal = -wallNormal;

        Quaternion projectedRot = Quaternion.LookRotation(wallNormal);
        float currentY = _enemyCollider != null ? _enemyCollider.bounds.center.y : _rb.position.y;
        float hullCenterY = entryCenter.y;

        float[] candidateYs =
        {
            currentY,
            hullCenterY,
            hullCenterY + 0.5f,
            hullCenterY + 1.0f,
            hullCenterY - 0.5f
        };

        float[] offsets = { -0.35f, 0f, 0.35f };
        SubmarineHull firstBlocking = null;

        foreach (float testY in candidateYs)
        {
            SubmarineHull blockingAtThisY = null;

            foreach (float offset in offsets)
            {
                Vector3 samplePos = entryCenter + wallNormal * offset;
                samplePos.y = testY;

                blockingAtThisY = GetHullOverlappingEnemyCollider(samplePos, projectedRot, exteriorOnly: true);
                if (blockingAtThisY != null)
                    break;

                // Si un objet incassable bloque à cette hauteur, on essaie la hauteur suivante
                if (offset >= 0f && IsBlockedByUnbreakableAt(samplePos, projectedRot))
                {
                    blockingAtThisY = entryHull; // Marque cette hauteur comme impraticable
                    break;
                }
            }

            if (blockingAtThisY == null)
            {
                // On sauvegarde le point d'entrée à l'intérieur en repère LOCAL du sous-marin
                Vector3 worldEntryTarget = entryCenter + wallNormal * 2.2f;
                worldEntryTarget.y = testY;

                if (submarine != null)
                    _entryTargetLocalPos = submarine.InverseTransformPoint(worldEntryTarget);
                else
                    _entryTargetLocalPos = worldEntryTarget;

                _hasEntryTarget = true;
                return null;
            }

            if (firstBlocking == null)
                firstBlocking = blockingAtThisY;
        }

        _hasEntryTarget = false;
        return firstBlocking;
    }

    private SubmarineHull GetBlockingBreakableHull(Vector3 goalPos)
    {
        if (_currentRoom == null && _entryAnchorHull != null && _entryAnchorHull.IsPassable)
        {
            if (FindBlockingHullNearEntry(_entryAnchorHull) == null)
                return null;
        }

        Vector3 toGoal = goalPos - _rb.position;
        float dist = Mathf.Min(toGoal.magnitude, attackRange + 0.5f);
        if (dist < 0.01f) return null;

        Vector3 dir = toGoal.normalized;
        Quaternion projectedRot = Quaternion.LookRotation(dir);

        const int steps = 4;
        for (int i = 1; i <= steps; i++)
        {
            float t = (float)i / steps;
            Vector3 samplePos = _rb.position + dir * (dist * t);

            SubmarineHull blocking = GetHullOverlappingEnemyCollider(samplePos, projectedRot, exteriorOnly: false);
            if (blocking != null)
            {
                // 1. Ignore strictement les sols et plafonds (normale quasi verticale)
                // sauf si le joueur est réellement à un autre étage au-dessus/en-dessous
                bool isFloorOrCeiling = Mathf.Abs(blocking.transform.forward.y) > 0.7f;
                if (isFloorOrCeiling)
                {
                    float verticalDiff = Mathf.Abs(goalPos.y - _rb.position.y);
                    // Si la différence de hauteur est faible, il ne fait que frôler le sol -> on ignore !
                    if (verticalDiff < 1.5f)
                        continue;
                }

                // 2. Ignore aussi les panneaux qui sont sous ses pieds alors qu'il est déjà dans le sous-marin
                if (_currentRoom != null && blocking.transform.position.y < _rb.position.y - 0.5f)
                    continue;

                // 3. Ignore les murs qu'on ne fait que frôler parallèlement
                float headOn = Mathf.Abs(Vector3.Dot(dir, blocking.transform.forward));
                if (headOn >= 0.4f)
                    return blocking;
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

    // <summary>
    /// Projette le vrai collider de l'ennemi à une position/rotation donnée
    /// et vérifie s'il chevauche réellement un panneau de coque bloquant.
    /// </summary>
    private SubmarineHull GetHullOverlappingEnemyCollider(Vector3 testPosition, Quaternion testRotation,
        bool exteriorOnly, float margin = 0.06f)
    {
        if (_enemyCollider == null) return null;

        // Zone de pré-filtrage large basée sur la taille réelle du collider
        Bounds b = _enemyCollider.bounds;
        float broadRadius = b.extents.magnitude + margin;
        Collider[] candidates =
            Physics.OverlapSphere(testPosition, broadRadius, obstacleMask, QueryTriggerInteraction.Ignore);

        SubmarineHull closestBlocking = null;
        float maxPenetration = 0f;

        foreach (var col in candidates)
        {
            if (col == _enemyCollider) continue;
            if (!col.TryGetComponent<SubmarineHull>(out var hull) || hull.IsPassable) continue;
            if (exteriorOnly && !hull.isExterior) continue;

            // Test géométrique EXACT entre le collider de l'ennemi projeté et le collider de la coque
            if (Physics.ComputePenetration(
                    _enemyCollider, testPosition, testRotation,
                    col, col.transform.position, col.transform.rotation,
                    out _, out float distance))
            {
                if (distance > margin && distance > maxPenetration)
                {
                    maxPenetration = distance;
                    closestBlocking = hull;
                }
            }
        }

        return closestBlocking;
    }
    
    // <summary>
    /// Retourne true si le vrai collider de l'ennemi projeté touche un obstacle incassable
    /// (ni un SubmarineHull, ni le joueur, ni l'ennemi lui-même).
    /// </summary>
    private bool IsBlockedByUnbreakableAt(Vector3 testPosition, Quaternion testRotation, float margin = 0.02f)
    {
        if (_enemyCollider == null) return false;

        Bounds b = _enemyCollider.bounds;
        float broadRadius = b.extents.magnitude + margin;
        Collider[] candidates = Physics.OverlapSphere(testPosition, broadRadius, obstacleMask, QueryTriggerInteraction.Ignore);

        foreach (var col in candidates)
        {
            if (col == _enemyCollider) continue;
            if (player != null && (col.transform == player || col.transform.IsChildOf(player))) continue;
            if (col.TryGetComponent<SubmarineHull>(out _)) continue; // Les coques sont gérées séparément

            if (Physics.ComputePenetration(
                    _enemyCollider, testPosition, testRotation,
                    col, col.transform.position, col.transform.rotation,
                    out _, out float distance))
            {
                if (distance > margin)
                    return true;
            }
        }

        return false;
    }
    
    private bool IsEntryBlockedByUnbreakable(SubmarineHull entryHull)
    {
        if (entryHull == null || !entryHull.IsPassable) return false;

        Vector3 entryCenter = GetHullCenter(entryHull);
        Vector3 inwardRef = player != null ? player.position : (submarine != null ? submarine.position : transform.position);

        Vector3 wallNormal = entryHull.transform.forward;
        if (Vector3.Dot(wallNormal, inwardRef - entryCenter) < 0f)
            wallNormal = -wallNormal;

        Quaternion projectedRot = Quaternion.LookRotation(wallNormal);
        float[] offsets = { 0.35f, 0.9f, 1.4f }; // Vérifie juste derrière la brèche

        foreach (float offset in offsets)
        {
            Vector3 samplePos = entryCenter + wallNormal * offset;
            if (IsBlockedByUnbreakableAt(samplePos, projectedRot))
                return true;
        }

        return false;
    }
    
    private void PerformAoEAttack()
    {
        Vector3 hitCenter = transform.position + transform.forward * aoeForwardOffset;
        Collider[] hits = Physics.OverlapSphere(hitCenter, aoeRadius, damageableLayers, QueryTriggerInteraction.Ignore);

        HashSet<IDamageable> alreadyDamaged = new HashSet<IDamageable>();
        HashSet<SubmarineHull> alreadyDamagedHulls = new HashSet<SubmarineHull>();

        foreach (Collider hit in hits)
        {
            if (hit == _enemyCollider || hit.transform.IsChildOf(transform))
                continue;

            Vector3 hitPoint = hit.ClosestPoint(hitCenter);
            float distance = Vector3.Distance(hitCenter, hitPoint);
            float normalizedDist = Mathf.Clamp01(distance / Mathf.Max(aoeRadius, 0.001f));

            // Calcule le multiplicateur entre minFalloffMultiplier (au bord) et 1 (au centre)
            float curveValue = Mathf.Clamp01(damageFalloff.Evaluate(normalizedDist));
            float damageMultiplier = Mathf.Lerp(minFalloffMultiplier, 1f, curveValue);

            // 1. Dégâts aux entités (Joueur, autres créatures...)
            IDamageable damageable = hit.GetComponentInParent<IDamageable>();
            if (damageable != null && alreadyDamaged.Add(damageable))
            {
                float finalDamage = playerDamagePerHit * damageMultiplier;
                damageable.TakeDamage(finalDamage, hitPoint);
            }

            // 2. Optionnel : dégâts progressifs aux coques prises dans la zone
            if (aoeHitsHulls)
            {
                SubmarineHull hull = hit.GetComponentInParent<SubmarineHull>();
                if (hull != null && !hull.IsPassable && alreadyDamagedHulls.Add(hull))
                {
                    hull.ApplyDamage(hullDamagePerHit * damageMultiplier);
                }
            }
        }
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

        // Visualisation des 3 projections du vrai collider dans la brèche
        Collider col = _enemyCollider != null ? _enemyCollider : GetComponent<Collider>();
        if (_entryAnchorHull != null && col != null)
        {
            Vector3 entryCenter = GetHullCenter(_entryAnchorHull);
            Vector3 inwardRef = player != null
                ? player.position
                : (submarine != null ? submarine.position : transform.position);

            Vector3 wallNormal = _entryAnchorHull.transform.forward;
            if (Vector3.Dot(wallNormal, inwardRef - entryCenter) < 0f)
                wallNormal = -wallNormal;

            Quaternion projectedRot = Quaternion.LookRotation(wallNormal);

            // On récupère la hauteur à partir de _entryTargetLocalPos (en repère monde) si disponible
            if (Application.isPlaying && _hasEntryTarget && submarine != null)
            {
                Vector3 worldTarget = submarine.TransformPoint(_entryTargetLocalPos);
                entryCenter.y = worldTarget.y;

                // Bonus : une petite sphère verte montre le point d'arrivée visé à l'intérieur
                Gizmos.color = Color.green;
                Gizmos.DrawSphere(worldTarget, 0.25f);
                Gizmos.DrawLine(transform.position, worldTarget);
            }

            float[] offsets = { -0.35f, 0f, 0.35f };
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector3 samplePos = entryCenter + wallNormal * offsets[i];

                // Rouge si le collider projeté touche une coque bloquante, Cyan si la voie est libre
                bool isBlocked = Application.isPlaying &&
                                 GetHullOverlappingEnemyCollider(samplePos, projectedRot, exteriorOnly: true) != null;

                Gizmos.color = isBlocked ? Color.red : Color.cyan;
                DrawColliderGizmo(col, samplePos, projectedRot);
            }
        }
        
        Gizmos.color = new Color(1f, 0f, 0f, 0.35f);
        Vector3 aoeCenter = transform.position + transform.forward * aoeForwardOffset;
        Gizmos.DrawWireSphere(aoeCenter, aoeRadius);
    }

    private void DrawColliderGizmo(Collider col, Vector3 position, Quaternion rotation)
    {
        Matrix4x4 oldMatrix = Gizmos.matrix;
        Gizmos.matrix = Matrix4x4.TRS(position, rotation, transform.lossyScale);

        if (col is BoxCollider box)
        {
            Gizmos.DrawWireCube(box.center, box.size);
        }
        else if (col is SphereCollider sphere)
        {
            Gizmos.DrawWireSphere(sphere.center, sphere.radius);
        }
        else if (col is CapsuleCollider capsule)
        {
            Vector3 halfExtents = new Vector3(capsule.radius, capsule.height * 0.5f, capsule.radius);
            if (capsule.direction == 0)
                halfExtents = new Vector3(capsule.height * 0.5f, capsule.radius, capsule.radius);
            else if (capsule.direction == 2)
                halfExtents = new Vector3(capsule.radius, capsule.radius, capsule.height * 0.5f);

            Gizmos.DrawWireCube(capsule.center, halfExtents * 2f);
        }
        else
        {
            // Fallback pour MeshCollider ou autre
            Gizmos.matrix = oldMatrix;
            Gizmos.DrawWireCube(position, col.bounds.size);
            return;
        }

        Gizmos.matrix = oldMatrix;
    }
}