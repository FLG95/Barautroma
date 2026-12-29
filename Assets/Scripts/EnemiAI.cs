using UnityEngine;

[RequireComponent(typeof(Rigidbody), typeof(SubmarinePassenger))]
public class EnemyFollowAI : MonoBehaviour
{
    [Header("Cibles")] public Transform player;
    public Transform submarine;

    [Header("Paramètres de détection")] public float sightRange = 15f;
    [Range(0f, 360f)] public float fieldOfView = 120f;
    public LayerMask obstacleMask;

    [Header("Paramètres de mouvement (Rigidbody)")]
    public float moveSpeed = 4f;

    public float rotationSpeed = 5f;
    public float stoppingDistance = 2.5f;
    public bool allow3DMovement = true;

    private Rigidbody rb;
    private Transform currentTarget;
    private SubmarinePassenger _passenger;

    private readonly System.Collections.Generic.List<SubmarineRoom> _activeRooms = new();
    private SubmarineRoom _currentRoom;
    private bool _isSwimming;

    void Start()
    {
        rb = GetComponent<Rigidbody>();

        // Force l'interpolation pour supprimer les saccades visuelles
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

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

        _passenger = GetComponent<SubmarinePassenger>();
    }

    void Update()
    {
        FindVisibleTarget();
    }

    void FixedUpdate()
    {
        _isSwimming = IsInWater();

        if (_passenger != null && _passenger.IsBoarded)
        {
            Vector3 localDesiredVel = Vector3.zero;
            float currentLocalY = _passenger.LocalVelocity.y;

            if (currentTarget != null)
            {
                Vector3 toTarget = currentTarget.position - rb.position;
                float distance = toTarget.magnitude;

                // Rotation : en 3D uniquement s'il nage
                Vector3 lookDir = toTarget;
                if (!_isSwimming || !allow3DMovement) lookDir.y = 0;

                if (lookDir.sqrMagnitude > 0.001f)
                {
                    Quaternion targetRotation = Quaternion.LookRotation(lookDir.normalized);
                    rb.MoveRotation(Quaternion.Slerp(rb.rotation, targetRotation, rotationSpeed * Time.fixedDeltaTime));
                }

                if (distance > stoppingDistance)
                {
                    Vector3 localDir = _passenger.InverseTransformDirection(toTarget.normalized);

                    if (_isSwimming && allow3DMovement)
                    {
                        localDesiredVel = localDir.normalized * moveSpeed;
                    }
                    else
                    {
                        // Hors de l'eau : déplacement horizontal uniquement (ou très ralenti si tu veux qu'il se débatte)
                        localDir.y = 0;
                        localDesiredVel = localDir.normalized * moveSpeed;
                    }
                }
            }

            Vector3 newLocalVel = Vector3.Lerp(_passenger.LocalVelocity, localDesiredVel, Time.fixedDeltaTime * 5f);

            // Si l'ennemi est hors de l'eau, on applique la gravité locale pour qu'il retombe au sol / dans l'eau
            if (!_isSwimming)
            {
                newLocalVel.y = currentLocalY + Physics.gravity.y * Time.fixedDeltaTime;
            }
            // S'il est dans l'eau mais essaie de monter au-dessus de la surface
            else if (_currentRoom != null)
            {
                float waterY = _currentRoom.GetWaterWorldY(rb.position);
                if (rb.position.y >= waterY - 0.1f && newLocalVel.y > 0f)
                {
                    newLocalVel.y = 0f;
                }
            }

            _passenger.LocalVelocity = newLocalVel;
            _passenger.ApplySubmarinePhysics(allowFreeYResync: !_isSwimming || !allow3DMovement);
        }
        else if (currentTarget != null)
        {
            FollowTarget(currentTarget);
        }
        else
        {
            rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, Vector3.zero, Time.fixedDeltaTime * 3f);
        }
    }

    void FindVisibleTarget()
    {
        // Si l'IA est dans le sous-marin, elle cible directement le joueur
        if (_passenger != null && _passenger.IsBoarded)
        {
            currentTarget = player;
            return;
        }

        bool canSeePlayer = CanSeeTarget(player);
        bool canSeeSub = CanSeeTarget(submarine);

        if (canSeePlayer && canSeeSub)
        {
            float distToPlayer = Vector3.Distance(rb.position, player.position);
            float distToSub = Vector3.Distance(rb.position, submarine.position);
            currentTarget = (distToPlayer <= distToSub) ? player : submarine;
        }
        else if (canSeePlayer)
        {
            currentTarget = player;
        }
        else if (canSeeSub)
        {
            currentTarget = submarine;
        }
        else
        {
            currentTarget = null;
        }
    }

    bool CanSeeTarget(Transform target)
    {
        if (target == null) return false;

        Vector3 directionToTarget = (target.position - rb.position).normalized;
        float distanceToTarget = Vector3.Distance(rb.position, target.position);

        if (distanceToTarget > sightRange)
            return false;

        float angleToTarget = Vector3.Angle(transform.forward, directionToTarget);
        if (angleToTarget > fieldOfView * 0.5f)
            return false;

        if (Physics.Raycast(rb.position, directionToTarget, distanceToTarget, obstacleMask))
            return false;

        return true;
    }

    void FollowTarget(Transform target)
    {
        Vector3 direction = target.position - rb.position;
        float distance = direction.magnitude;

        if (!allow3DMovement)
        {
            direction.y = 0;
        }

        if (direction.sqrMagnitude > 0.001f)
        {
            direction.Normalize();

            // 1. Rotation fluide
            Quaternion targetRotation = Quaternion.LookRotation(direction);
            Quaternion nextRotation =
                Quaternion.Slerp(rb.rotation, targetRotation, rotationSpeed * Time.fixedDeltaTime);
            rb.MoveRotation(nextRotation);
        }

        // 2. Déplacement par vélocité (beaucoup plus fluide que MovePosition)
        if (distance > stoppingDistance)
        {
            Vector3 desiredVelocity = direction * moveSpeed;

            // Si l'ennemi est au sol avec gravité, on préserve la gravité (Y)
            if (!allow3DMovement && rb.useGravity)
            {
                desiredVelocity.y = rb.linearVelocity.y;
                // Sur Unity 6 : desiredVelocity.y = rb.linearVelocity.y;
            }

            rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, desiredVelocity, Time.fixedDeltaTime * 5f);
            // Sur Unity 6 : rb.linearVelocity = ...
        }
        else
        {
            // Arrêt en douceur une fois arrivé à distance d'arrêt
            Vector3 stopVel = (!allow3DMovement && rb.useGravity)
                ? new Vector3(0, rb.linearVelocity.y, 0)
                : Vector3.zero;
            rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, stopVel, Time.fixedDeltaTime * 5f);
        }
    }

    public void SetSubmarineRoom(SubmarineRoom subRoom)
    {
        if (subRoom == null) return;
        if (!_activeRooms.Contains(subRoom))
            _activeRooms.Add(subRoom);
        _currentRoom = subRoom;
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
            if (_passenger != null)
                _passenger.SetBoardedSubmarine(null);
        }
    }

    private bool IsInWater()
    {
        // Hors du sous-marin = toujours dans l'eau
        if (_passenger == null || !_passenger.IsBoarded)
            return true;

        if (_currentRoom == null)
            return false;

        if (_currentRoom.floodLevel > 0.001f)
        {
            float waterY = _currentRoom.GetWaterWorldY(rb.position);
            return waterY >= rb.position.y;
        }

        return false;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, sightRange);

        Vector3 leftBoundary = Quaternion.Euler(0, -fieldOfView * 0.5f, 0) * transform.forward * sightRange;
        Vector3 rightBoundary = Quaternion.Euler(0, fieldOfView * 0.5f, 0) * transform.forward * sightRange;

        Gizmos.color = Color.red;
        Gizmos.DrawLine(transform.position, transform.position + leftBoundary);
        Gizmos.DrawLine(transform.position, transform.position + rightBoundary);

        if (currentTarget != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawLine(transform.position, currentTarget.position);
        }
    }
}